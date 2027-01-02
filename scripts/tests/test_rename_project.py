"""Unit tests for scripts/rename_project.py."""
from __future__ import annotations

from pathlib import Path
import sys
import tempfile
import unittest

SCRIPTS_DIR = Path(__file__).resolve().parents[1]
if str(SCRIPTS_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIR))

import rename_project


def _create_fixture(root: Path) -> None:
    files = {
        "TemplateGame.sln": (
            'Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "TemplateGame", '
            '"game\\TemplateGame.csproj", "{11111111-1111-1111-1111-111111111111}"\n'
            'Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "TemplateGame.Core", '
            '"src\\TemplateGame.Core\\TemplateGame.Core.csproj", "{22222222-2222-2222-2222-222222222222}"\n'
        ),
        "src/TemplateGame.Core/TemplateGame.Core.csproj": "<Project><PropertyGroup><RootNamespace>TemplateGame.Core</RootNamespace></PropertyGroup></Project>\n",
        "src/TemplateGame.Core/AGENTS.md": "# AGENTS.md — `src/TemplateGame.Core/`\nUse `TemplateGameJsonContext`.\n",
        "src/TemplateGame.Core/GameState.cs": "namespace TemplateGame.Core;\npublic sealed class GameState { public const string Tag = \"template_game\"; }\n",
        "src/TemplateGame.Core/packages.Release.lock.json": "{}\n",
        "game/TemplateGame.csproj": '<Project><PropertyGroup><GFrameworkPrimaryThemeFile>presentation/template_theme.tres</GFrameworkPrimaryThemeFile></PropertyGroup><ItemGroup><ProjectReference Include="..\\src\\TemplateGame.Core\\TemplateGame.Core.csproj" /><AdditionalFiles Include="presentation\\template_theme.tres" /></ItemGroup></Project>\n',
        "game/presentation/template_theme.tres": "[gd_resource type=\"Theme\" format=3]\n",
        "game/app/main.tscn": '[ext_resource type="Theme" path="res://presentation/template_theme.tres" id="theme"]\n',
        "game/AGENTS.md": "# AGENTS.md — `game/`\nHost project: `game/TemplateGame.csproj`, theme: `game/presentation/template_theme.tres`.\n",
        "AGENTS.md": "# AGENTS.md\nRules for `TemplateGame` (`src/TemplateGame.Core/AGENTS.md`, `docs/README.md`).\n",
        "docs/README.md": "# TemplateGame Documentation Index\nSee [../src/TemplateGame.Core/AGENTS.md](../src/TemplateGame.Core/AGENTS.md).\n",
        "docs/design.md": "# TemplateGame Design Document\nCore rules live in `src/TemplateGame.Core/Content/TemplateGameJsonContext.cs`.\n",
        "docs/development.md": "# Development Guide\nSmoke marker: `TEMPLATE_GAME_EXPORT_OPENING_PASS` for `TemplateGame`.\n",
        "game/packages.lock.json": "{}\n",
        "game/packages.ExportRelease.win-x64.lock.json": "{}\n",
        "game/project.godot": '[application]\nconfig/name="TemplateGame"\n',
        "game/export_presets.cfg": (
            '[preset.0]\nname="Windows Desktop"\nexport_path="../exports/win-x64/TemplateGame.exe"\n'
            '[preset.0.options]\napplication/product_name="TemplateGame"\napplication/file_description="TemplateGame"\n'
            '[preset.1]\nname="Linux"\nexport_path="../exports/linux-x64/TemplateGame.x86_64"\n'
            '# cache slug templategame\n'
        ),
        "game/scripts/Main.cs": (
            "namespace TemplateGame;\n"
            'public class Main { void Ready() { GetWindow().Title = "TemplateGame"; '
            'Console.WriteLine("TEMPLATE_GAME_SMOKE_PASS"); '
            'Console.WriteLine("TEMPLATE_GAME_EXPORT_OPENING_PASS"); } }\n'
        ),
        "tests/TemplateGame.Core.Tests/TemplateGame.Core.Tests.csproj": "<Project />\n",
        "tests/TemplateGame.Core.Tests/GameStateTests.cs": "using TemplateGame.Core;\n",
        "game_tools.toml": (
            "[project]\n"
            'name = "TemplateGame"\n'
            'cache_namespace = "templategame"\n'
            'solution = "TemplateGame.sln"\n'
            'game_csproj = "game/TemplateGame.csproj"\n'
            'core_csproj = "src/TemplateGame.Core/TemplateGame.Core.csproj"\n'
            'smoke_marker = "TEMPLATE_GAME_SMOKE_PASS"\n'
            'export_smoke_marker = "TEMPLATE_GAME_EXPORT_OPENING_PASS"\n'
            'ui_theme_path = "game/presentation/template_theme.tres"\n'
            'theme_files = ["game/presentation/template_theme.tres"]\n'
        ),
        "scripts/dev.py": (
            '"""Thin compatibility wrapper delegating to gft."""\n'
            'CONFIG_PATH = ROOT / "game_tools.toml"\n'
        ),
        "scripts/rename_project.py": "# rename tool stub containing TemplateGame\n",
        "scripts/tests/test_rename_project.py": "# test stub containing TemplateGame\n",
        ".github/workflows/ci.yml": "key: linux-templategame-godot-4.8\npath: ~/.cache/templategame/tools\n",
        ".github/workflows/validate-rename-project.yml": "name: Validate Rename TemplateGame\n",
    }
    for rel, content in files.items():
        target = root / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(content, encoding="utf-8", newline="\n")
    binary = root / "game/icon.png"
    binary.parent.mkdir(parents=True, exist_ok=True)
    binary.write_bytes(b"\x89PNG\r\n\x1a\n\x00\x00\x00TemplateGame")


class RenameProjectTests(unittest.TestCase):
    def test_dry_run_does_not_modify_disk(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _create_fixture(root)
            rc = rename_project.main([
                "--root", str(root),
                "--name", "StarForge",
                "--display-name", "Star Forge",
                "--slug", "starforge",
                "--remove-rename-tools",
                "--gitea-ci-runner", "self-hosted-linux",
                "--dry-run",
            ])
            self.assertEqual(rc, 0)
            self.assertTrue((root / "TemplateGame.sln").is_file())
            self.assertFalse((root / "StarForge.sln").exists())
            self.assertTrue((root / "game/packages.lock.json").is_file())
            self.assertTrue((root / "scripts/rename_project.py").is_file())
            self.assertFalse((root / ".gitea/workflows/ci.yml").exists())
            self.assertIn('config/name="TemplateGame"', (root / "game/project.godot").read_text(encoding="utf-8"))

    def test_full_rename_removes_tools_lockfiles_and_template_tokens(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _create_fixture(root)
            rc = rename_project.main([
                "--root", str(root),
                "--name", "StarForge",
                "--display-name", "Star Forge: Dawn",
                "--slug", "starforge",
                "--remove-rename-tools",
            ])
            self.assertEqual(rc, 0)

            self.assertTrue((root / "StarForge.sln").is_file())
            self.assertTrue((root / "src/StarForge.Core/StarForge.Core.csproj").is_file())
            self.assertTrue((root / "src/StarForge.Core/AGENTS.md").is_file())
            self.assertTrue((root / "game/StarForge.csproj").is_file())
            self.assertTrue((root / "game/presentation/star_forge_theme.tres").is_file())
            self.assertFalse((root / "game/presentation/template_theme.tres").exists())
            self.assertTrue((root / "game/AGENTS.md").is_file())
            self.assertTrue((root / "tests/StarForge.Core.Tests/StarForge.Core.Tests.csproj").is_file())
            self.assertTrue((root / "docs/README.md").is_file())
            self.assertTrue((root / "docs/design.md").is_file())
            self.assertTrue((root / "docs/development.md").is_file())

            self.assertFalse((root / "TemplateGame.sln").exists())
            self.assertFalse((root / "src/TemplateGame.Core").exists())
            self.assertFalse((root / "game/TemplateGame.csproj").exists())
            self.assertFalse((root / "tests/TemplateGame.Core.Tests").exists())

            self.assertFalse((root / "game/packages.lock.json").exists())
            self.assertFalse((root / "game/packages.ExportRelease.win-x64.lock.json").exists())
            self.assertFalse((root / "src/StarForge.Core/packages.Release.lock.json").exists())

            self.assertFalse((root / "scripts/rename_project.py").exists())
            self.assertFalse((root / "scripts/tests/test_rename_project.py").exists())
            self.assertFalse((root / ".github/workflows/validate-rename-project.yml").exists())

            godot_cfg = (root / "game/project.godot").read_text(encoding="utf-8")
            self.assertIn('config/name="Star Forge: Dawn"', godot_cfg)
            export_cfg = (root / "game/export_presets.cfg").read_text(encoding="utf-8")
            self.assertIn('export_path="../exports/win-x64/StarForge.exe"', export_cfg)
            self.assertIn('export_path="../exports/linux-x64/StarForge.x86_64"', export_cfg)
            self.assertIn('application/product_name="Star Forge: Dawn"', export_cfg)
            self.assertIn('application/file_description="Star Forge: Dawn"', export_cfg)
            self.assertIn("# cache slug starforge", export_cfg)
            main_cs = (root / "game/scripts/Main.cs").read_text(encoding="utf-8")
            self.assertIn('GetWindow().Title = "Star Forge: Dawn"', main_cs)
            self.assertIn("STARFORGE_SMOKE_PASS", main_cs)
            self.assertIn("STARFORGE_EXPORT_OPENING_PASS", main_cs)
            state_cs = (root / "src/StarForge.Core/GameState.cs").read_text(encoding="utf-8")
            self.assertIn("namespace StarForge.Core;", state_cs)
            self.assertIn('"star_forge"', state_cs)
            game_tools_toml = (root / "game_tools.toml").read_text(encoding="utf-8")
            self.assertIn('name = "StarForge"', game_tools_toml)
            self.assertIn('cache_namespace = "starforge"', game_tools_toml)
            self.assertIn('solution = "StarForge.sln"', game_tools_toml)
            self.assertIn('game_csproj = "game/StarForge.csproj"', game_tools_toml)
            self.assertIn('core_csproj = "src/StarForge.Core/StarForge.Core.csproj"', game_tools_toml)
            self.assertIn('smoke_marker = "STARFORGE_SMOKE_PASS"', game_tools_toml)
            self.assertIn('export_smoke_marker = "STARFORGE_EXPORT_OPENING_PASS"', game_tools_toml)
            self.assertIn('ui_theme_path = "game/presentation/star_forge_theme.tres"', game_tools_toml)
            self.assertIn('theme_files = ["game/presentation/star_forge_theme.tres"]', game_tools_toml)
            game_csproj_text = (root / "game/StarForge.csproj").read_text(encoding="utf-8")
            self.assertIn('presentation\\star_forge_theme.tres', game_csproj_text)
            self.assertIn('<GFrameworkPrimaryThemeFile>presentation/star_forge_theme.tres</GFrameworkPrimaryThemeFile>', game_csproj_text)
            self.assertIn('res://presentation/star_forge_theme.tres', (root / "game/app/main.tscn").read_text(encoding="utf-8"))

            agents_md = (root / "AGENTS.md").read_text(encoding="utf-8")
            self.assertIn("src/StarForge.Core/AGENTS.md", agents_md)
            core_agents_md = (root / "src/StarForge.Core/AGENTS.md").read_text(encoding="utf-8")
            self.assertIn("StarForgeJsonContext", core_agents_md)
            game_agents_md = (root / "game/AGENTS.md").read_text(encoding="utf-8")
            self.assertIn("game/StarForge.csproj", game_agents_md)
            docs_readme = (root / "docs/README.md").read_text(encoding="utf-8")
            self.assertIn("# StarForge Documentation Index", docs_readme)
            self.assertIn("../src/StarForge.Core/AGENTS.md", docs_readme)
            docs_design = (root / "docs/design.md").read_text(encoding="utf-8")
            self.assertIn("src/StarForge.Core/Content/StarForgeJsonContext.cs", docs_design)
            docs_dev = (root / "docs/development.md").read_text(encoding="utf-8")
            self.assertIn("STARFORGE_EXPORT_OPENING_PASS", docs_dev)

            # Binary file must remain untouched.
            self.assertEqual((root / "game/icon.png").read_bytes(), b"\x89PNG\r\n\x1a\n\x00\x00\x00TemplateGame")

            # Verify zero residual template tokens across all text files.
            forbidden = (
                "TemplateGame",
                "template_game",
                "template_theme",
                "templategame",
                "TEMPLATE_GAME_SMOKE_PASS",
                "TEMPLATE_GAME_EXPORT_OPENING_PASS",
            )
            for path in sorted(root.rglob("*")):
                if not path.is_file() or path.suffix == ".png":
                    continue
                rel = path.relative_to(root).as_posix()
                content = path.read_text(encoding="utf-8")
                for token in forbidden:
                    self.assertNotIn(token, content, f"Residual token {token!r} found in {rel}")

    def test_gitea_ci_runner_generates_workflow(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _create_fixture(root)
            rc = rename_project.main([
                "--root", str(root),
                "--name", "NovaQuest",
                "--slug", "nova-quest",
                "--gitea-ci-runner", "linux-godot-runner",
            ])
            self.assertEqual(rc, 0)
            workflow = root / ".gitea/workflows/ci.yml"
            self.assertTrue(workflow.is_file())
            text = workflow.read_text(encoding="utf-8")
            self.assertIn("runs-on: linux-godot-runner", text)
            self.assertIn("10.0.403", text)
            self.assertIn("4\\.8\\.stable\\.mono", text)
            self.assertIn("nova-quest-linux-nuget-v1-", text)
            self.assertIn("~/.cache/nova-quest/tools", text)
            self.assertIn("nova-quest-linux-godot-4.8", text)
            self.assertIn("gframework_game_tools-2.5.0-py3-none-any.whl", text)
            self.assertIn("python3 scripts/dev.py check", text)
            # Without --remove-rename-tools, rename tool stays intact.
            self.assertTrue((root / "scripts/rename_project.py").is_file())

    def test_invalid_inputs_are_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _create_fixture(root)
            invalid_cases = [
                ["--root", str(root), "--name", "lowercase"],
                ["--root", str(root), "--name", "Bad-Name"],
                ["--root", str(root), "--name", "123Game"],
                ["--root", str(root), "--name", "TemplateGame"],
                ["--root", str(root), "--name", "ValidName", "--slug", "BadSlug"],
                ["--root", str(root), "--name", "ValidName", "--slug", "templategame"],
                ["--root", str(root), "--name", "ValidName", "--smoke-marker", "bad_marker"],
                ["--root", str(root), "--name", "ValidName", "--gitea-ci-runner", "bad runner!"],
            ]
            for argv in invalid_cases:
                with self.subTest(argv=argv):
                    self.assertEqual(rename_project.main(argv), 1)


if __name__ == "__main__":
    unittest.main()
