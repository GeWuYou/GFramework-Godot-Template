#!/usr/bin/env python3
# Copyright (c) 2025-2026 GeWuYou
# SPDX-License-Identifier: Apache-2.0

"""Thin compatibility wrapper delegating SemVer auto-tagging to ``gframework-game-tools``."""
from __future__ import annotations

from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
WHEEL_VERSION = "2.1.0"
WHEEL_URL = (
    "https://github.com/GeWuYou/GFramework/releases/download/"
    f"v5.1.0/gframework_game_tools-{WHEEL_VERSION}-py3-none-any.whl"
)
WHEEL_SHA256 = "b63f22bfafcd8a5b44614e5780ebf1b75227d687e8b3dfc8b37970b811947b5f"

try:
    from gframework_game_tools.auto_tag_cli import (
        AutoTagError,
        GitHubTagAPI,
        auto_tag,
        cli_main as _cli_main,
    )
except ModuleNotFoundError as exc:
    raise ModuleNotFoundError(
        f"gframework-game-tools ({WHEEL_VERSION}) is required. "
        f"Download {WHEEL_URL} (SHA-256: {WHEEL_SHA256}) and install with `pip install --no-deps`."
    ) from exc

__all__ = ["AutoTagError", "GitHubTagAPI", "auto_tag", "main"]


def main(argv: list[str] | None = None) -> int:
    return int(_cli_main(argv, default_root=ROOT))


if __name__ == "__main__":
    raise SystemExit(main())
