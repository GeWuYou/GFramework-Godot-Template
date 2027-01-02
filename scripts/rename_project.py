#!/usr/bin/env python3
"""Instantiate TemplateGame into a new Godot 4.8 + .NET 10 project."""
from __future__ import annotations

import argparse
from dataclasses import dataclass
from pathlib import Path
import re
import sys

NAME_RE = re.compile(r"^[A-Z][A-Za-z0-9]*$")
SLUG_RE = re.compile(r"^[a-z][a-z0-9_-]*$")
SMOKE_MARKER_RE = re.compile(r"^[A-Z][A-Z0-9_]*$")
RUNNER_LABEL_RE = re.compile(r"^[A-Za-z0-9._-]+$")
LOCKFILE_RE = re.compile(r"^packages(?:\.[^/]+)?\.lock\.json$")

SKIP_DIRS = frozenset({
    ".git", ".godot", ".local", ".idea", ".vscode", ".mono",
    "bin", "obj", "artifacts", "exports", "__pycache__",
})
RENAME_TOOL_FILES = (
    "scripts/rename_project.py",
    "scripts/tests/test_rename_project.py",
    ".github/workflows/validate-rename-project.yml",
)
BINARY_EXTENSIONS = frozenset({
    ".png", ".jpg", ".jpeg", ".webp", ".gif", ".ico", ".bmp", ".svgz",
    ".ogg", ".wav", ".mp3", ".mp4", ".webm", ".ttf", ".otf", ".woff", ".woff2",
    ".zip", ".tpz", ".gz", ".tar", ".7z", ".dll", ".exe", ".so", ".dylib", ".pck", ".pdb",
})


class RenameError(ValueError):
    """Raised when rename inputs or target filesystem state are invalid."""


@dataclass(frozen=True)
class RenameConfig:
    """Validated parameters for instantiating a new project from the template."""

    root: Path
    name: str
    display_name: str
    slug: str
    snake_name: str
    smoke_marker: str
    export_opening_marker: str
    dry_run: bool = False
    remove_rename_tools: bool = False
    gitea_ci_runner: str | None = None


def to_snake_case(pascal: str) -> str:
    """Convert PascalCase identifier to lower_snake_case."""
    first = re.sub(r"(.)([A-Z][a-z]+)", r"\1_\2", pascal)
    return re.sub(r"([a-z0-9])([A-Z])", r"\1_\2", first).lower()


def validate_config(args: argparse.Namespace) -> RenameConfig:
    """Validate CLI inputs and construct a normalized RenameConfig."""
    name = args.name.strip()
    if not NAME_RE.fullmatch(name):
        raise RenameError(f"Invalid --name {name!r}: must match ^[A-Z][A-Za-z0-9]*$ (PascalCase C# identifier).")
    if name == "TemplateGame":
        raise RenameError("--name must differ from 'TemplateGame'.")

    display_name = (args.display_name if args.display_name is not None else name).strip()
    if not display_name or any(ord(ch) < 0x20 or ord(ch) == 0x7F for ch in display_name):
        raise RenameError("Invalid --display-name: must be non-empty and contain no control characters.")

    slug = (args.slug if args.slug is not None else name.lower()).strip()
    if not SLUG_RE.fullmatch(slug):
        raise RenameError(f"Invalid --slug {slug!r}: must match ^[a-z][a-z0-9_-]*$.")
    if slug == "templategame":
        raise RenameError("--slug must differ from 'templategame'.")

    default_marker = f"{slug.upper().replace('-', '_')}_SMOKE_PASS"
    smoke_marker = (args.smoke_marker if args.smoke_marker is not None else default_marker).strip()
    if not SMOKE_MARKER_RE.fullmatch(smoke_marker):
        raise RenameError(f"Invalid --smoke-marker {smoke_marker!r}: must match ^[A-Z][A-Z0-9_]*$.")
    if smoke_marker == "TEMPLATE_GAME_SMOKE_PASS":
        raise RenameError("--smoke-marker must differ from 'TEMPLATE_GAME_SMOKE_PASS'.")

    export_opening_marker = (
        f"{smoke_marker.removesuffix('_SMOKE_PASS')}_EXPORT_OPENING_PASS"
        if smoke_marker.endswith("_SMOKE_PASS")
        else f"{slug.upper().replace('-', '_')}_EXPORT_OPENING_PASS"
    )

    gitea_runner: str | None = None
    if args.gitea_ci_runner is not None:
        gitea_runner = args.gitea_ci_runner.strip()
        if not RUNNER_LABEL_RE.fullmatch(gitea_runner):
            raise RenameError(
                f"Invalid --gitea-ci-runner {gitea_runner!r}: must match ^[A-Za-z0-9._-]+$."
            )

    root = args.root.expanduser().resolve()
    if not root.is_dir():
        raise RenameError(f"Target --root directory does not exist: {root}")

    return RenameConfig(
        root=root,
        name=name,
        display_name=display_name,
        slug=slug,
        snake_name=to_snake_case(name),
        smoke_marker=smoke_marker,
        export_opening_marker=export_opening_marker,
        dry_run=bool(args.dry_run),
        remove_rename_tools=bool(args.remove_rename_tools),
        gitea_ci_runner=gitea_runner,
    )


def _is_skipped_rel(rel_posix: str) -> bool:
    parts = Path(rel_posix).parts
    return any(part in SKIP_DIRS for part in parts)


def _is_binary(path: Path, raw: bytes) -> bool:
    if path.suffix.lower() in BINARY_EXTENSIONS:
        return True
    return b"\x00" in raw[:8192]


def _escape_literal(value: str) -> str:
    return value.replace("\\", "\\\\").replace('"', '\\"')


def _replacement_pairs(cfg: RenameConfig) -> tuple[tuple[str, str], ...]:
    escaped_display = _escape_literal(cfg.display_name)
    return (
        ('config/name="TemplateGame"', f'config/name="{escaped_display}"'),
        ('GetWindow().Title = "TemplateGame"', f'GetWindow().Title = "{escaped_display}"'),
        ('application/product_name="TemplateGame"', f'application/product_name="{escaped_display}"'),
        ('application/file_description="TemplateGame"', f'application/file_description="{escaped_display}"'),
        ("TEMPLATE_GAME_EXPORT_OPENING_PASS", cfg.export_opening_marker),
        ("TEMPLATE_GAME_SMOKE_PASS", cfg.smoke_marker),
        ("TemplateGame", cfg.name),
        ("template_game", cfg.snake_name),
        ("template_theme", f"{cfg.snake_name}_theme"),
        ("templategame", cfg.slug),
    )


def _rename_segment(segment: str, cfg: RenameConfig) -> str:
    updated = segment.replace("TemplateGame", cfg.name)
    updated = updated.replace("template_game", cfg.snake_name)
    updated = updated.replace("template_theme", f"{cfg.snake_name}_theme")
    updated = updated.replace("templategame", cfg.slug)
    return updated


def render_gitea_ci_workflow(runner_label: str, slug: str) -> str:
    """Render an optional self-hosted Gitea CI workflow with pre-baked toolchain detection."""
    return f"""name: CI

on:
  pull_request:
    branches: [main]
  workflow_dispatch:

concurrency:
  group: ci-${{{{ github.workflow }}}}-${{{{ github.event.pull_request.number || github.ref }}}}
  cancel-in-progress: ${{{{ github.event_name == 'pull_request' }}}}

jobs:
  verify:
    name: Build, rules and native smoke
    runs-on: {runner_label}
    timeout-minutes: 25
    steps:
      - name: Checkout
        uses: https://github.com/actions/checkout@11d5960a326750d5838078e36cf38b85af677262 # v4
      - name: Detect pre-baked toolchain
        id: env
        shell: bash
        run: |
          set -euo pipefail
          need_apt=false
          for pkg in ca-certificates libicu74 libssl3t64 libfontconfig1 libgssapi-krb5-2; do
            dpkg -s "$pkg" >/dev/null 2>&1 || need_apt=true
          done
          need_python=true
          if command -v python3 >/dev/null 2>&1 && python3 -c 'import sys; raise SystemExit(0 if sys.version_info >= (3, 12) else 1)'; then
            need_python=false
          fi
          need_dotnet=true
          if command -v dotnet >/dev/null 2>&1 && [ "$(dotnet --version 2>/dev/null || true)" = "10.0.403" ]; then
            need_dotnet=false
          fi
          need_godot=true
          if [ -n "${{GODOT_BIN:-}}" ] && [ -x "${{GODOT_BIN}}" ] && "${{GODOT_BIN}}" --version 2>/dev/null | grep -q '^4\\.8\\.stable\\.mono'; then
            need_godot=false
          fi
          {{
            echo "need_apt=$need_apt"
            echo "need_python=$need_python"
            echo "need_dotnet=$need_dotnet"
            echo "need_godot=$need_godot"
          }} >> "$GITHUB_OUTPUT"
          echo "Pre-baked probe: apt=$need_apt python=$need_python dotnet=$need_dotnet godot=$need_godot"
      - name: Install native runtime dependencies
        if: steps.env.outputs.need_apt == 'true'
        shell: bash
        env:
          DEBIAN_FRONTEND: noninteractive
        run: |
          set -euo pipefail
          apt-get update
          apt-get install -y --no-install-recommends \\
            ca-certificates libc6 libgcc-s1 libgssapi-krb5-2 libicu74 \\
            libssl3t64 libstdc++6 tzdata zlib1g libfontconfig1
      - name: Set up Python
        if: steps.env.outputs.need_python == 'true'
        uses: https://github.com/actions/setup-python@a26af69be951a213d495a4c3e4e4022e16d87065 # v5
        with:
          python-version: '3.12'
      - name: Set up pinned .NET SDK
        if: steps.env.outputs.need_dotnet == 'true'
        uses: https://github.com/actions/setup-dotnet@67a3573c9a986a3f9c594539f4ab511d57bb3ce9 # v4
        with:
          dotnet-version: |
            10.0.403
      - name: Install gframework-game-tools 2.4.1
        shell: bash
        env:
          GFT_WHEEL_URL: https://github.com/GeWuYou/GFramework/releases/download/v5.5.2/gframework_game_tools-2.4.1-py3-none-any.whl
          GFT_WHEEL_SHA256: 78a438f1476f19052a5eb835f4214a65ace1af089efc4cf032f406fee6c5375e
        run: |
          set -euo pipefail
          venv_dir="$RUNNER_TEMP/gft-venv"
          wheel_path="$RUNNER_TEMP/gframework_game_tools-2.4.1-py3-none-any.whl"
          python3 -m venv "$venv_dir"
          curl -fsSL "$GFT_WHEEL_URL" -o "$wheel_path"
          echo "${{GFT_WHEEL_SHA256}}  ${{wheel_path}}" | sha256sum -c -
          "$venv_dir/bin/python" -m pip install --no-deps "$wheel_path"
          echo "$venv_dir/bin" >> "$GITHUB_PATH"
          "$venv_dir/bin/gft" --version
      - name: Restore NuGet package cache
        uses: https://github.com/actions/cache@0057852bfaa89a56745cba8c7296529d2fc39830 # v4
        with:
          path: ~/.nuget/packages
          key: {slug}-linux-nuget-v1-${{{{ hashFiles('**/packages*.lock.json', '**/*.csproj') }}}}
          restore-keys: |
            {slug}-linux-nuget-v1-
      - name: Restore pinned editor cache
        if: steps.env.outputs.need_godot == 'true'
        uses: https://github.com/actions/cache@0057852bfaa89a56745cba8c7296529d2fc39830 # v4
        with:
          path: ~/.cache/{slug}/tools
          key: {slug}-linux-godot-4.8
      - name: Bootstrap pinned editor
        if: steps.env.outputs.need_godot == 'true'
        run: python3 scripts/dev.py bootstrap-tools
      - name: Run full verification check
        run: python3 scripts/dev.py check
      - name: Preserve tests and diagnostics
        if: always()
        uses: https://github.com/actions/upload-artifact@ff15f0306b3f739f7b6fd43fb5d26cd321bd4de5 # v3
        with:
          name: verification-${{{{ github.run_id }}}}
          path: artifacts/
          if-no-files-found: warn
          retention-days: 14
"""


def _collect_paths(root: Path) -> tuple[list[Path], list[Path]]:
    files: list[Path] = []
    dirs: list[Path] = []
    for path in sorted(root.rglob("*")):
        rel = path.relative_to(root).as_posix()
        if _is_skipped_rel(rel) or path.is_symlink():
            continue
        if path.is_file():
            files.append(path)
        elif path.is_dir():
            dirs.append(path)
    return files, dirs


def execute_rename(cfg: RenameConfig) -> dict[str, object]:
    """Apply or preview project renaming, lockfile cleanup, tool removal, and optional Gitea CI."""
    files, dirs = _collect_paths(cfg.root)
    tool_set = set(RENAME_TOOL_FILES)
    pairs = _replacement_pairs(cfg)

    lockfiles_to_delete: list[str] = []
    edited_files: list[str] = []
    for path in files:
        rel = path.relative_to(cfg.root).as_posix()
        if LOCKFILE_RE.fullmatch(path.name):
            lockfiles_to_delete.append(rel)
            continue
        if rel in tool_set:
            continue
        raw = path.read_bytes()
        if _is_binary(path, raw):
            continue
        try:
            original = raw.decode("utf-8")
        except UnicodeDecodeError:
            continue
        updated = original
        for old, new in pairs:
            updated = updated.replace(old, new)
        if updated != original:
            edited_files.append(rel)
            if not cfg.dry_run:
                path.write_bytes(updated.encode("utf-8"))

    if not cfg.dry_run:
        for rel in lockfiles_to_delete:
            (cfg.root / rel).unlink(missing_ok=True)

    rename_candidates = sorted(
        [*files, *dirs],
        key=lambda p: (-len(p.relative_to(cfg.root).parts), p.relative_to(cfg.root).as_posix()),
    )
    planned_renames: list[tuple[str, str]] = []
    for path in rename_candidates:
        rel = path.relative_to(cfg.root).as_posix()
        if rel in tool_set or rel in lockfiles_to_delete:
            continue
        new_name = _rename_segment(path.name, cfg)
        if new_name == path.name:
            continue
        target = path.with_name(new_name)
        if target.exists():
            raise RenameError(f"Cannot rename {rel!r} -> {target.relative_to(cfg.root).as_posix()!r}: target exists.")
        planned_renames.append((rel, target.relative_to(cfg.root).as_posix()))
        if not cfg.dry_run:
            path.rename(target)

    removed_tools: list[str] = []
    if cfg.remove_rename_tools:
        for rel in RENAME_TOOL_FILES:
            tool_path = cfg.root / rel
            if tool_path.is_file():
                removed_tools.append(rel)
                if not cfg.dry_run:
                    tool_path.unlink()

    generated_files: list[str] = []
    if cfg.gitea_ci_runner is not None:
        workflow_rel = ".gitea/workflows/ci.yml"
        workflow_path = cfg.root / workflow_rel
        generated_files.append(workflow_rel)
        if not cfg.dry_run:
            workflow_path.parent.mkdir(parents=True, exist_ok=True)
            workflow_path.write_text(
                render_gitea_ci_workflow(cfg.gitea_ci_runner, cfg.slug),
                encoding="utf-8",
                newline="\n",
            )

    return {
        "dryRun": cfg.dry_run,
        "name": cfg.name,
        "displayName": cfg.display_name,
        "slug": cfg.slug,
        "snakeName": cfg.snake_name,
        "smokeMarker": cfg.smoke_marker,
        "exportOpeningMarker": cfg.export_opening_marker,
        "editedFiles": sorted(edited_files),
        "renamedPaths": planned_renames,
        "deletedLockfiles": sorted(lockfiles_to_delete),
        "removedTools": removed_tools,
        "generatedFiles": generated_files,
    }


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--name", required=True, help="PascalCase C# project/namespace name (e.g. StarForge).")
    parser.add_argument("--display-name", default=None, help="Human-readable game title (defaults to --name).")
    parser.add_argument("--slug", default=None, help="Lowercase identifier for caches/CI keys (defaults to name.lower()).")
    parser.add_argument("--smoke-marker", default=None, help="Smoke pass log marker (defaults to <SLUG>_SMOKE_PASS).")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1], help="Repository root.")
    parser.add_argument("--dry-run", action="store_true", help="Print planned changes without modifying disk.")
    parser.add_argument(
        "--remove-rename-tools",
        action="store_true",
        help="Delete rename_project.py, its unit tests, and validate-rename-project.yml after renaming.",
    )
    parser.add_argument(
        "--gitea-ci-runner",
        default=None,
        help="Optional Gitea Actions runner label; generates .gitea/workflows/ci.yml.",
    )
    return parser


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        cfg = validate_config(args)
        summary = execute_rename(cfg)
    except RenameError as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1

    mode = "DRY-RUN" if cfg.dry_run else "RENAMED"
    print(f"[{mode}] TemplateGame -> {cfg.name} (display={cfg.display_name!r}, slug={cfg.slug}, marker={cfg.smoke_marker})")
    for old_rel, new_rel in summary["renamedPaths"]:
        print(f"  rename: {old_rel} -> {new_rel}")
    for rel in summary["editedFiles"]:
        print(f"  edit:   {rel}")
    for rel in summary["deletedLockfiles"]:
        print(f"  delete: {rel} (stale lockfile)")
    for rel in summary["removedTools"]:
        print(f"  remove: {rel}")
    for rel in summary["generatedFiles"]:
        print(f"  create: {rel}")
    if not cfg.dry_run and summary["deletedLockfiles"]:
        print("Next: regenerate lockfiles via `python3 scripts/dev.py restore --configuration Release --update-locks`")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
