#!/usr/bin/env python3
"""Pure-stdlib multi-domain localization catalog validator, reference checker, and formatter."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from gframework_game_tools.localization import (
    LocalizationConfigError,
    check_catalogs,
    format_catalogs,
)
from gframework_game_tools.localization_ref_check import (
    LocalizationRefCheckConfig,
    check_localization_references,
)

ROOT = SCRIPT_DIR.parent
DEFAULT_MANIFEST = "scripts/localization/domains.json"
REF_CONFIG = LocalizationRefCheckConfig(
    call_heads=("GameText.Tr", "GameText.Fmt", "TranslationServer.Translate"),
    ui_probe_file=None,
    check_unused_keys=True,
)


def run_check(
    root: Path = ROOT,
    manifest_path: Path | None = None,
    ref_config: LocalizationRefCheckConfig = REF_CONFIG,
) -> dict[str, object]:
    """Validate multi-domain PO catalogs and static C# localization references."""
    repo_root = root.resolve()
    manifest = (manifest_path if manifest_path is not None else repo_root / DEFAULT_MANIFEST).resolve()
    catalog_diags, counts = check_catalogs(repo_root, manifest)
    ref_diags, ref_stats = check_localization_references(repo_root, manifest, ref_config)
    all_diags = sorted(set(catalog_diags) | set(ref_diags))
    return {
        "ok": not all_diags,
        "counts": counts,
        "catalogViolations": [diag.format_line() for diag in catalog_diags],
        "referenceViolations": [diag.format_line() for diag in ref_diags],
        "violations": [diag.format_line() for diag in all_diags],
        "referenceStats": ref_stats,
    }


def run_format(
    root: Path = ROOT,
    manifest_path: Path | None = None,
    *,
    check_only: bool = False,
) -> dict[str, object]:
    """Normalize multi-domain PO catalogs in UTF-16 Ordinal order and sync game/project.godot."""
    repo_root = root.resolve()
    manifest = (manifest_path if manifest_path is not None else repo_root / DEFAULT_MANIFEST).resolve()
    return format_catalogs(repo_root, manifest, check_only=check_only)


def build_parser() -> argparse.ArgumentParser:
    """Build CLI parser supporting check and format modes."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("check", "format"))
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--manifest", type=Path, default=None)
    parser.add_argument("--check", action="store_true", help="Report whether format would make changes without writing.")
    parser.add_argument("--json", action="store_true", help="Emit machine-readable JSON output.")
    return parser


def main(argv: list[str] | None = None) -> int:
    """CLI entrypoint for localization check and format commands."""
    args = build_parser().parse_args(argv)
    try:
        if args.mode == "check":
            report = run_check(args.root, args.manifest)
            if args.json:
                print(json.dumps(report, ensure_ascii=False, indent=2))
            else:
                for line in report["violations"]:
                    print(line)
                counts = report["counts"]
                stats = report["referenceStats"]
                summary = ", ".join(f"{code}={count}" for code, count in counts.items())
                print(
                    f"Localization check ({summary}; csFiles={stats['csFiles']}, "
                    f"directCalls={stats['directCalls']}): "
                    f"{len(report['catalogViolations'])} catalog violation(s), "
                    f"{len(report['referenceViolations'])} reference violation(s)."
                )
            return 0 if report["ok"] else 1

        result = run_format(args.root, args.manifest, check_only=args.check)
        if args.json:
            print(json.dumps(result, ensure_ascii=False, indent=2))
        else:
            status = "needs formatting" if (args.check and result["changed"]) else "formatted"
            print(
                f"Localization catalogs {status}: "
                f"{len(result['changedFiles'])} file(s), counts={result['counts']}."
            )
        return 1 if (args.check and result["changed"]) else 0
    except LocalizationConfigError as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
