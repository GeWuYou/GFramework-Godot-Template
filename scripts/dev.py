#!/usr/bin/env python3
"""Development, verification, export, and headless smoke commands for TemplateGame."""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import threading
import time

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

import check_file_size
import check_localization
import dev_export
from gframework_game_tools import (
    development,
    localization_hygiene,
    runtime,
    toolchain,
    ui_chrome_gate,
    ui_theme_gate,
)
from gframework_game_tools.toolchain import ToolError

toolchain.CACHE_NAMESPACE = "templategame"

ROOT = SCRIPT_DIR.parent
SOLUTION = ROOT / "TemplateGame.sln"
GAME = ROOT / "game"
GAME_PROJECT = GAME / "TemplateGame.csproj"
CORE_PROJECT = ROOT / "src/TemplateGame.Core/TemplateGame.Core.csproj"
TEST_PROJECTS = tuple(sorted(ROOT.glob("tests/*/*.csproj")))
SMOKE_MARKER = "TEMPLATE_GAME_SMOKE_PASS"
EXPORT_OPENING_SMOKE_MARKER = "TEMPLATE_GAME_EXPORT_OPENING_PASS"
ERROR_LINE = re.compile(r"^(?:SCRIPT ERROR:|ERROR:|Unhandled exception|FATAL:)", re.MULTILINE)

FAST_CHECK_STEPS: tuple[tuple[str, ...], ...] = (
    ("check-file-size",), ("doctor",), ("restore", "--configuration", "Release"),
    ("build",), ("test",), ("import",), ("smoke",),
)
RELEASE_CHECK_STEPS: tuple[tuple[str, ...], ...] = (
    ("check-file-size",), ("check-localization",),
    ("check-ui-theme",), ("check-ui-chrome",), ("check-l10n-hygiene",),
    ("doctor",),
    ("restore", "--configuration", "ExportRelease", "--runtime", "win-x64"),
    ("restore", "--configuration", "ExportRelease", "--runtime", "linux-x64"),
    ("restore", "--configuration", "Release"),
    ("build",), ("test",), ("import",), ("smoke",),
)
NO_TIMEOUT_STEPS = frozenset({
    "doctor", "check-file-size", "check-localization",
    "check-ui-theme", "check-ui-chrome", "check-l10n-hygiene",
})


def _has_unexpected_native_error(output: str, ignore_error_patterns: tuple[re.Pattern[str], ...] = ()) -> bool:
    for line in output.splitlines():
        if not ERROR_LINE.search(line):
            continue
        if any(pattern.fullmatch(line.strip()) for pattern in ignore_error_patterns):
            continue
        return True
    return False


def execute(
    argv: list[str], env: dict[str, str], label: str, timeout: int,
    *, native: bool = False, require_marker: bool = False, mode: str | None = None,
    ignore_error_patterns: tuple[re.Pattern[str], ...] = (),
) -> str:
    """Run a child command, save its combined log under artifacts/logs, and validate exit/errors."""
    _ = mode
    logs = ROOT / "artifacts" / "logs"
    logs.mkdir(parents=True, exist_ok=True)
    log_path = logs / f"{label}.log"
    proc = subprocess.run(
        argv, cwd=ROOT, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        text=True, encoding="utf-8", errors="replace",
        timeout=timeout if timeout > 0 else None, check=False,
    )
    log_path.write_text(proc.stdout, encoding="utf-8")
    print(proc.stdout, end="", flush=True)
    if proc.returncode != 0:
        msg = f"{label} failed with exit {proc.returncode}. See {log_path}"
        if native:
            raise development.NativeProcessError(msg, proc.returncode, proc.stdout)
        raise ToolError(msg)
    if native and _has_unexpected_native_error(proc.stdout, ignore_error_patterns):
        raise ToolError(f"{label} logged native errors. See {log_path}")
    if require_marker:
        development.check_marker(proc.stdout, SMOKE_MARKER, label)
    return proc.stdout


def execute_owned(
    argv: list[str], env: dict[str, str], label: str, timeout: int, *, kind: str, native: bool = False,
) -> str:
    """Run an interactive native Godot process with task-owned runtime receipt tracking."""
    logs = ROOT / "artifacts" / "logs"
    logs.mkdir(parents=True, exist_ok=True)
    log_path = logs / f"{label}.log"
    chunks: list[str] = []
    with runtime.session_lock(ROOT):
        proc = subprocess.Popen(
            argv, cwd=ROOT, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
            text=True, encoding="utf-8", errors="replace", start_new_session=(os.name != "nt"),
        )
        session_id = proc.pid if sys.platform.startswith("linux") else None
        receipt = runtime.started(ROOT, proc, kind=kind, label=label, session_id=session_id)

        def pump() -> None:
            assert proc.stdout is not None
            for line in proc.stdout:
                chunks.append(line)
                print(line, end="", flush=True)

        reader = threading.Thread(target=pump, daemon=True)
        reader.start()
        deadline = (time.monotonic() + timeout) if timeout > 0 else None
        timed_out = False
        try:
            while proc.poll() is None:
                receipt = runtime.refresh(ROOT, receipt)
                if deadline is not None and time.monotonic() >= deadline:
                    timed_out = True
                    proc.terminate()
                    break
                time.sleep(0.2)
            proc.wait(timeout=10)
        finally:
            reader.join(timeout=5)
            if proc.stdout is not None:
                proc.stdout.close()
            runtime.finished(ROOT, receipt)

    output = "".join(chunks)
    log_path.write_text(output, encoding="utf-8")
    if timed_out:
        raise ToolError(f"{label} timed out after {timeout}s. See {log_path}")
    if proc.returncode != 0:
        raise ToolError(f"{label} failed with exit {proc.returncode}. See {log_path}")
    if native and ERROR_LINE.search(output):
        raise ToolError(f"{label} logged native errors. See {log_path}")
    return output


def restore_profile(
    dotnet: str, env: dict[str, str], configuration: str, update_locks: bool, timeout: int,
    *, runtime_id: str | None = None, game_only: bool = False,
) -> None:
    development.restore_profile(
        dotnet, env, configuration, runtime_id, update_locks, timeout,
        solution=SOLUTION, game_project=GAME_PROJECT, core_project=CORE_PROJECT,
        test_projects=TEST_PROJECTS, runtime_platforms=dev_export.RUNTIME_PLATFORMS,
        execute=execute, game_only=game_only,
    )


def native_preflight(dotnet: str, env: dict[str, str], timeout: int, *, rebuild: bool = False) -> Path:
    """Ensure Godot 4.8 .NET and Debug game assembly are ready before launching Godot."""
    binary = toolchain.godot_binary()
    if runtime.status(ROOT)["status"] == "running":
        raise ToolError("This checkout already has a running preview; stop it before another native command.")
    restore_profile(dotnet, env, "Debug", False, timeout, game_only=True)
    cmd = development.dotnet_command(dotnet, "build", GAME_PROJECT, "Debug")
    if rebuild:
        cmd.append("--no-incremental")
    execute(cmd, env, "native-debug-build", timeout)
    return binary


def _export_native_preflight(env: dict[str, str], dotnet: str, timeout: int, *, rebuild: bool = True) -> Path:
    return native_preflight(dotnet, env, timeout, rebuild=rebuild)


def _export_native_args(binary: Path, headless: bool) -> list[str]:
    return development.native_args(binary, GAME, headless=headless)


def _export_restore_profile(
    dotnet: str, env: dict[str, str], configuration: str, runtime_id: str | None, update_locks: bool, timeout: int,
) -> None:
    restore_profile(dotnet, env, configuration, update_locks, timeout, runtime_id=runtime_id)


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(description=__doc__)
    sub = p.add_subparsers(dest="command", required=True)
    sub.add_parser("doctor")
    sub.add_parser("bootstrap-tools")
    bt = sub.add_parser("bootstrap-templates")
    bt.add_argument("--platform", choices=tuple(toolchain.TEMPLATE_PROFILES), default="windows")
    bt.add_argument("--timeout", type=int, default=600)
    cf = sub.add_parser("check-file-size")
    cf.add_argument("--report", action="store_true")
    cl = sub.add_parser("check-localization")
    cl.add_argument("--json", action="store_true")
    fl = sub.add_parser("format-localization")
    fl.add_argument("--check", action="store_true")
    fl.add_argument("--json", action="store_true")
    for gate_cmd in ("check-ui-theme", "check-ui-chrome", "check-l10n-hygiene"):
        gc = sub.add_parser(gate_cmd)
        gc.add_argument("--json", action="store_true")
    res = sub.add_parser("restore")
    res.add_argument("--configuration", choices=("Debug", "Release", "ExportRelease"), default="Release")
    res.add_argument("--runtime", choices=tuple(dev_export.RUNTIME_PLATFORMS))
    res.add_argument("--update-locks", action="store_true")
    res.add_argument("--timeout", type=int, default=300)
    for name in ("build", "test", "import"):
        c = sub.add_parser(name)
        c.add_argument("--timeout", type=int, default=300)
    chk = sub.add_parser("check")
    chk.add_argument("--release", action="store_true", help="Include localization and ExportRelease desktop lockfiles.")
    chk.add_argument("--timeout", type=int, default=300)
    ex = sub.add_parser("export")
    ex.add_argument("--preset", required=True)
    ex.add_argument("--output", type=Path, required=True)
    ex.add_argument("--version-prefix")
    ex.add_argument("--version-suffix")
    ex.add_argument("--pe-version")
    ex.add_argument("--informational-version")
    ex.add_argument("--release-build", action="store_true")
    ex.add_argument("--timeout", type=int, default=600)
    exs = sub.add_parser("export-smoke")
    exs.add_argument("--artifact", type=Path, required=True)
    exs.add_argument("--timeout", type=int, default=180)
    sm = sub.add_parser("smoke")
    sm.add_argument("--capture", type=Path)
    sm.add_argument("--capture-dir", type=Path)
    sm.add_argument("--resolution", default="1280x720")
    sm.add_argument("--desktop", action="store_true", help="Allow visible desktop/WSLg window for capture.")
    sm.add_argument("--timeout", type=int, default=180)
    rn = sub.add_parser("run")
    rn.add_argument("--headless", action="store_true")
    rn.add_argument("--resolution", default="1280x720")
    rn.add_argument("--timeout", type=int, default=0)
    ed = sub.add_parser("editor")
    ed.add_argument("--timeout", type=int, default=0)
    sub.add_parser("runtime-bind")
    sub.add_parser("runtime-status")
    for cmd_name in ("runtime-stop", "runtime-destroy"):
        rc = sub.add_parser(cmd_name)
        rc.add_argument("--confirm-instance")
        rc.add_argument("--dry-run", action="store_true")
    return p


def _handle_standalone(args: argparse.Namespace) -> int | None:
    if args.command == "check-file-size":
        return check_file_size.main(["--report"] if args.report else [])
    if args.command == "check-localization":
        return check_localization.main(["check", *(["--json"] if args.json else [])])
    if args.command == "format-localization":
        fmt_args = ["format", *(["--check"] if args.check else []), *(["--json"] if args.json else [])]
        return check_localization.main(fmt_args)
    if args.command == "check-ui-theme":
        return ui_theme_gate.cli_main([
            "--root", str(ROOT), "--scene-dir", "game",
            "--theme", "game/presentation/template_theme.tres",
            "--min-font-size", "12", "--max-inline-overrides", "0",
            *(["--json"] if args.json else []),
        ])
    if args.command == "check-ui-chrome":
        return ui_chrome_gate.cli_main([
            "--root", str(ROOT), "--resource-dir", "game",
            *(["--json"] if args.json else []),
        ])
    if args.command == "check-l10n-hygiene":
        return localization_hygiene.cli_main([
            "--root", str(ROOT), "--source-dir", "game",
            "--manifest", "scripts/localization/domains.json",
            *(["--json"] if args.json else []),
        ])
    if args.command == "export-smoke":
        with runtime.session_lock(ROOT):
            dev_export.run_export_smoke_command(
                ROOT, args.artifact, args.timeout,
                execute_fn=execute, error_line_re=ERROR_LINE,
                marker=EXPORT_OPENING_SMOKE_MARKER,
            )
        return 0
    if args.command == "runtime-bind":
        print(json.dumps(runtime.bind(ROOT), ensure_ascii=False))
        return 0
    if args.command == "runtime-status":
        print(json.dumps(runtime.status(ROOT), ensure_ascii=False))
        return 0
    if args.command == "runtime-stop":
        print(json.dumps(runtime.stop(ROOT, args.confirm_instance, args.dry_run), ensure_ascii=False))
        return 0
    if args.command == "runtime-destroy":
        print(json.dumps(runtime.destroy(ROOT, args.confirm_instance, args.dry_run), ensure_ascii=False))
        return 0
    if args.command == "bootstrap-tools":
        print(json.dumps({"godot": str(toolchain.bootstrap()), "version": toolchain.GODOT_VERSION}, ensure_ascii=False))
        return 0
    if args.command == "bootstrap-templates":
        dest = toolchain.bootstrap_templates(args.platform, args.timeout, binary=toolchain.godot_binary())
        print(json.dumps({
            "templates_dir": str(dest), "version": toolchain.EXPORT_TEMPLATES_VERSION, "platform": args.platform,
        }, ensure_ascii=False))
        return 0
    if args.command == "check":
        steps = RELEASE_CHECK_STEPS if args.release else FAST_CHECK_STEPS
        for idx, step in enumerate(steps, start=1):
            cmd = [sys.executable, str(ROOT / "scripts/dev.py"), *step]
            if step[0] not in NO_TIMEOUT_STEPS:
                cmd.extend(["--timeout", str(args.timeout)])
            execute(cmd, dict(os.environ), f"check-{idx}-{step[0]}", args.timeout + 60)
        return 0
    return None


def _run_smoke(args: argparse.Namespace, dotnet: str, env: dict[str, str]) -> int:
    with runtime.session_lock(ROOT):
        binary = native_preflight(dotnet, env, args.timeout)
        if args.capture_dir or args.capture:
            development.parse_resolution(args.resolution)
            if args.capture_dir:
                target = args.capture_dir.expanduser().resolve()
                target.mkdir(parents=True, exist_ok=True)
                capture_args = ["--capture-dir", str(target)]
            else:
                target = args.capture.expanduser().resolve()
                target.parent.mkdir(parents=True, exist_ok=True)
                capture_args = ["--capture", str(target)]
            if sys.platform.startswith("linux") and not args.desktop:
                development.run_isolated_capture(
                    binary, env, args.resolution, capture_args, args.timeout, game=GAME, execute=execute,
                )
            else:
                cmd = [str(binary), "--audio-driver", "Dummy", "--path", str(GAME),
                       "--resolution", args.resolution, "--", *capture_args]
                execute(cmd, development.native_environment(env, ROOT), "godot-smoke",
                        args.timeout, native=True, require_marker=True)
            return 0
        cmd = [*development.native_args(binary, GAME, headless=True), "--", "--smoke"]
        with tempfile.TemporaryDirectory(prefix="templategame-smoke-") as scratch:
            isolated = dict(env, XDG_DATA_HOME=scratch, APPDATA=scratch)
            execute(cmd, isolated, "godot-smoke", args.timeout, native=True, require_marker=True)
        return 0


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    try:
        rc = _handle_standalone(args)
        if rc is not None:
            return rc
        dotnet, env = toolchain.dotnet_environment(ROOT)
        development.require_net10_runtime(dotnet, env, ROOT)
        if args.command == "doctor":
            binary = toolchain.godot_binary()
            templates_dir = toolchain.export_templates_dir(binary)
            print(json.dumps({
                "sdk": toolchain.SDK_VERSION, "dotnet": dotnet, "runtime_net10": True,
                "godot": str(binary), "godot_version": toolchain.godot_version(binary),
                "templates_dir": str(templates_dir),
                "export_templates_windows": toolchain._templates_ready(
                    templates_dir, toolchain.PRESET_REQUIRED_TEMPLATES["Windows Desktop"]),
                "export_templates_linux": toolchain._templates_ready(
                    templates_dir, toolchain.PRESET_REQUIRED_TEMPLATES["Linux"]),
            }, indent=2, ensure_ascii=False))
            return 0
        if args.command == "restore":
            restore_profile(dotnet, env, args.configuration, args.update_locks, args.timeout, runtime_id=args.runtime)
            return 0
        if args.command == "export":
            with runtime.session_lock(ROOT):
                dev_export.run_export_command(
                    GAME, args, dotnet, env, args.timeout,
                    native_preflight_fn=_export_native_preflight, native_args_fn=_export_native_args,
                    restore_profile_fn=_export_restore_profile, execute_fn=execute,
                )
            return 0
        if args.command == "build":
            execute(development.dotnet_command(dotnet, "build", SOLUTION), env, "release-build", args.timeout)
            return 0
        if args.command == "test":
            test_scripts_dir = ROOT / "scripts/tests"
            if test_scripts_dir.is_dir() and any(test_scripts_dir.glob("test_*.py")):
                execute([sys.executable, "-B", "-m", "unittest", "discover", "-s", "scripts/tests", "-v"],
                        env, "tool-tests", args.timeout)
            if not TEST_PROJECTS:
                raise ToolError("No C# test projects found under tests/*/*.csproj.")
            for proj in TEST_PROJECTS:
                execute(
                    [*development.dotnet_command(dotnet, "test", proj), "--verbosity", "normal",
                     "--logger", f"trx;LogFileName={proj.stem}.trx",
                     "--results-directory", str(ROOT / "artifacts" / "tests")],
                    env, f"test-{proj.stem}", args.timeout,
                )
            return 0
        if args.command == "import":
            with runtime.session_lock(ROOT):
                binary = native_preflight(dotnet, env, args.timeout)
                development.run_godot_import(
                    binary, development.native_environment(env, ROOT), args.timeout,
                    native_args_fn=_export_native_args, execute_fn=execute,
                    ignore_error_patterns=(dev_export.EXPORT_DUMMY_TEXTURE_LEAK,),
                )
            return 0
        if args.command == "smoke":
            return _run_smoke(args, dotnet, env)
        if args.command == "run":
            binary = native_preflight(dotnet, env, 300)
            cmd = development.native_args(binary, GAME, args.headless, args.resolution)
            execute_owned(cmd, development.native_environment(env, ROOT), "godot-run", args.timeout, kind="run", native=True)
            return 0
        if args.command == "editor":
            binary = native_preflight(dotnet, env, 300)
            execute_owned([str(binary), "--path", str(GAME), "--editor"],
                          development.native_environment(env, ROOT), "godot-editor", args.timeout, kind="editor")
            return 0
        return 1
    except (ToolError, runtime.OwnershipError, OSError, ValueError, subprocess.SubprocessError) as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
