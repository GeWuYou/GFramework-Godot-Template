#!/usr/bin/env python3
"""Static file-size ceiling gate for non-C# TemplateGame assets (.py, .gdshader).

C# single-file size (GF_Size_001), multi-file partial aggregation (GF_Size_002), and mechanical
split filenames (GF_Size_003) are enforced at compile time by GeWuYou.GFramework.Analyzers via
root .editorconfig.
"""
from __future__ import annotations

import argparse
from pathlib import Path, PurePosixPath
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))

from gframework_game_tools.quality import count_lines, discover_files

ROOT = SCRIPT_DIR.parent
LIMITS: dict[str, int] = {
    "script_py": 600,
    "test_py": 800,
    "shader": 300,
}


def classify(rel: str) -> str | None:
    suffix = PurePosixPath(rel).suffix.lower()
    if suffix == ".py":
        if rel.startswith("scripts/tests/"):
            return "test_py"
        if rel.startswith("scripts/"):
            return "script_py"
    if suffix == ".gdshader" and rel.startswith("game/"):
        return "shader"
    return None


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--report", action="store_true")
    args = parser.parse_args(argv)
    violations: list[str] = []
    checked = 0
    for rel in discover_files(ROOT, excluded_prefixes=("game/addons/", "scripts/gframework_game_tools/")):
        category = classify(rel)
        if category is None:
            continue
        checked += 1
        lines = count_lines((ROOT / rel).read_text(encoding="utf-8", errors="replace"))
        limit = LIMITS[category]
        if lines > limit:
            violations.append(f"SIZE001 {rel}: {lines} lines exceeds {category} ceiling ({limit})")
    if violations:
        for item in violations:
            print(item, file=sys.stderr)
        return 1
    if args.report:
        print(f"file-size-gate: {checked} governed files checked, 0 violations.")
    else:
        print(f"OK ({checked} governed files within ceilings)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
