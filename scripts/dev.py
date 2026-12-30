#!/usr/bin/env python3
"""Thin compatibility wrapper delegating to the installed ``gframework-game-tools`` CLI (``gft``)."""
from __future__ import annotations

from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
CONFIG_PATH = ROOT / "game_tools.toml"
WHEEL_VERSION = "2.3.1"
WHEEL_URL = (
    "https://github.com/GeWuYou/GFramework/releases/download/"
    f"v5.3.1/gframework_game_tools-{WHEEL_VERSION}-py3-none-any.whl"
)
WHEEL_SHA256 = "c130159f18d8a68b114e7c144c6200e3bd6ea4756394ba6fc2d8a43fef5dd91d"


def _print_install_hint() -> None:
    print(
        f"ERROR: gframework-game-tools ({WHEEL_VERSION}) is not installed in this Python environment.\n"
        "Install the verified release wheel into a virtual environment (or user environment):\n"
        f"  curl -fsSL {WHEEL_URL} -o gframework_game_tools-{WHEEL_VERSION}-py3-none-any.whl\n"
        f"  echo '{WHEEL_SHA256}  gframework_game_tools-{WHEEL_VERSION}-py3-none-any.whl' | sha256sum -c -\n"
        f"  python3 -m pip install --no-deps gframework_game_tools-{WHEEL_VERSION}-py3-none-any.whl\n"
        "Once installed, run either `gft <command>` or `python3 scripts/dev.py <command>`.",
        file=sys.stderr,
    )


def main(argv: list[str] | None = None) -> int:
    try:
        from gframework_game_tools import cli as gft_cli
    except ModuleNotFoundError:
        _print_install_hint()
        return 1

    raw_args = list(sys.argv[1:] if argv is None else argv)
    has_config = any(arg == "--config" or arg.startswith("--config=") for arg in raw_args)
    forwarded = raw_args if has_config else ["--config", str(CONFIG_PATH), *raw_args]
    return int(gft_cli.main(forwarded))


if __name__ == "__main__":
    raise SystemExit(main())
