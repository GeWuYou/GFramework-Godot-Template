"""TemplateGame export profiles and post-export release artifact leak checks."""
from __future__ import annotations

from pathlib import Path

from gframework_game_tools.export import (
    EXPORT_DUMMY_TEXTURE_LEAK,
    EXPORT_PROFILES,
    PE_VERSION_RE,
    _stamp_export_preset_version,
    run_export_command as _shared_run_export_command,
    run_export_smoke_impl,
    temporary_export_preset_version,
    validate_pe_version,
    verify_export_layout,
)
from gframework_game_tools.toolchain import ToolError

RUNTIME_PLATFORMS = {rid: platform for rid, platform in EXPORT_PROFILES.values()}
FORBIDDEN_EXPORT_SUFFIXES = (".pdb", ".xml")
FORBIDDEN_EXPORT_FILENAMES = ("steam_appid.txt", "art_manifest.json")
FORBIDDEN_EXPORT_REL_SUFFIXES = ("assets/source.md",)


def _is_forbidden_export_file(rel_posix: str) -> bool:
    lowered = rel_posix.lower()
    name = Path(lowered).name
    if any(name.endswith(suffix) for suffix in FORBIDDEN_EXPORT_SUFFIXES):
        return True
    if name in FORBIDDEN_EXPORT_FILENAMES:
        return True
    return any(lowered == suffix or lowered.endswith("/" + suffix) for suffix in FORBIDDEN_EXPORT_REL_SUFFIXES)


def find_forbidden_export_artifacts(root_dir: Path, *, recursive: bool = True) -> list[str]:
    """Return sorted relative POSIX paths of files forbidden in exported or packaged release bundles."""
    if not root_dir.is_dir():
        return []
    candidates = root_dir.rglob("*") if recursive else root_dir.iterdir()
    found: list[str] = []
    for item in candidates:
        if not item.is_file():
            continue
        rel = item.relative_to(root_dir).as_posix()
        if _is_forbidden_export_file(rel):
            found.append(rel)
    return sorted(found)


def verify_clean_export_output(destination: Path) -> None:
    """Reject exported outputs that leak debug symbols, XML docs, or internal manifests."""
    output_dir = destination.expanduser().resolve().parent
    leaks = find_forbidden_export_artifacts(output_dir, recursive=False)
    for child in sorted(output_dir.iterdir()):
        if child.is_dir() and child.name.startswith("data_"):
            for rel in find_forbidden_export_artifacts(child, recursive=True):
                leaks.append(f"{child.name}/{rel}")
    if leaks:
        joined = ", ".join(sorted(leaks))
        raise ToolError(f"Exported output contains forbidden release artifacts: {joined}")


def run_export_command(game_dir: Path, args, dotnet: str, environment: dict[str, str], timeout: int, **kwargs) -> None:
    _shared_run_export_command(game_dir, args, dotnet, environment, timeout, **kwargs)
    verify_clean_export_output(args.output)


def run_export_smoke_command(
    root: Path,
    artifact: Path,
    timeout: int,
    *,
    execute_fn,
    error_line_re,
    marker: str,
) -> None:
    """Validate exported artifact layout and execute headless opening smoke against it."""
    verify_export_layout(artifact)
    run_export_smoke_impl(
        root,
        artifact,
        timeout,
        execute_fn=execute_fn,
        error_line_re=error_line_re,
        marker=marker,
    )
