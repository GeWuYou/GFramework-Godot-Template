# GFramework-Godot-Template

A modern **Godot 4.8 (.NET)** + **.NET 10** + **GFramework 4.1.1** game template with a strict 3-project architecture, compile-time Roslyn quality gates, deterministic locked NuGet restores, multi-domain `.po` localization, and cross-platform headless/Xvfb verification tooling.

## Architecture Overview

```text
TemplateGame.sln
├── src/TemplateGame.Core/          # Pure C# simulation, rules, and AOT-safe JSON catalog (zero Godot refs)
├── game/                           # Godot 4.8 .NET host, scenes, UI presentation, and gettext .po catalogs
│   ├── TemplateGame.csproj
│   ├── project.godot
│   └── localization/{zh_CN,en}/common.po
├── tests/TemplateGame.Core.Tests/  # Fast NUnit tests running purely on .NET 10 (no Godot binary needed)
└── scripts/                        # Unified Python 3.11+ dev/verify/export/rename CLI
```

### Key Guardrails Built In

- **Strict Layer Isolation**: `TemplateGame.Core` enforces `IsAotCompatible=true` and forbids `Godot.*`, `GFramework.Godot.*`, and DI container references (`GF_Arch_001`, `GF_Arch_002`).
- **Compile-Time Analyzer Gates**: Powered by `GeWuYou.GFramework.Analyzers` (`4.1.1`), `GeWuYou.GFramework.Game.SourceGenerators` (`4.1.1`), and `Meziantou.Analyzer` (`3.0.344`) via `.editorconfig`:
  - File and method ceilings (`GF_Size_001`–`GF_Size_003`, `MA0051`).
  - Zero runtime reflection / trim-safe serialization (`GF_Reflect_001`, `IL2026`, `IL3050`, `IL2060`, `IL2070`, `IL2075`).
  - Godot UI, input-action, and async lifecycle safety (`GF_Godot_001`, `GF_Godot_002`, `GF_Life_001`–`GF_Life_003`).
- **Multi-Profile Locked Restores**: Separate NuGet lockfiles for `Debug`, `Release`, and `ExportRelease` (`win-x64` / `linux-x64`) prevent Godot editor restores from clobbering release or export dependency graphs.
- **Multi-Domain Gettext Localization**: Sorted `.po` catalogs under `game/localization/<locale>/<domain>.po` validated for key parity, placeholder arity, Han-character leaks, and C# call-site references.
- **Non-Intrusive Verification**: Headless `--import` and `--smoke` checks run without opening desktop windows; Linux screenshot captures isolate inside `xvfb-run` by default.

## Prerequisites

- **.NET SDK `10.0.403`** (pinned in `global.json`) with the `.NET 10` runtime.
- **Python `3.11+`** (pure stdlib; no `pip install` required).
- **Godot `4.8` (.NET / Mono)** — install automatically into a verified per-user cache with:
  ```bash
  python3 scripts/dev.py bootstrap-tools
  ```
- *(Optional, Linux screenshot capture)* `xvfb-run` (`xvfb` package) for offscreen visual smoke captures.

## Quick Start

### 1. Instantiate Your Project

Use `scripts/rename_project.py` to replace `TemplateGame` identifiers, project files, smoke markers, and cache namespaces in one step:

```bash
# Preview planned changes first
python3 scripts/rename_project.py --name MyGame --display-name "My Game" --slug mygame --dry-run

# Apply rename and remove template-only rename tools
python3 scripts/rename_project.py --name MyGame --display-name "My Game" --slug mygame --remove-rename-tools
```

Optional flags:
- `--smoke-marker <MARKER>`: Override the smoke log marker (defaults to `<SLUG>_SMOKE_PASS`).
- `--gitea-ci-runner <label>`: Generate `.gitea/workflows/ci.yml` configured for your self-hosted runner label with pre-baked `.NET 10.0.403` + `Godot 4.8.stable.mono` detection.

After renaming, regenerate the NuGet lockfiles for your renamed projects:

```bash
python3 scripts/dev.py restore --configuration Release --update-locks
python3 scripts/dev.py restore --configuration Debug --update-locks
# Optional, for release exports:
python3 scripts/dev.py restore --configuration ExportRelease --runtime win-x64 --update-locks
python3 scripts/dev.py restore --configuration ExportRelease --runtime linux-x64 --update-locks
```

### 2. Run Development & Verification Commands

All workflows go through `scripts/dev.py`:

| Command | Purpose |
| :--- | :--- |
| `python3 scripts/dev.py doctor` | Verify `.NET 10.0.403`, Godot `4.8.stable.mono`, and export templates |
| `python3 scripts/dev.py bootstrap-tools` | Download and SHA-512-verify Godot `4.8` .NET into the user cache |
| `python3 scripts/dev.py bootstrap-templates --platform desktop` | Download and verify Godot `4.8` .NET export templates |
| `python3 scripts/dev.py check` | **Fast prototype check**: file sizes, doctor, Release restore/build/test, Godot import & headless smoke |
| `python3 scripts/dev.py check --release` | **Release-grade check**: adds localization, UI theme/chrome, localization hygiene, and `ExportRelease` (`win-x64`, `linux-x64`) lockfile checks |
| `python3 scripts/dev.py check-file-size --report` | Verify Python and `.gdshader` file-size ceilings |
| `python3 scripts/dev.py check-localization` | Validate `.po` catalogs, key parity, placeholders, unused keys, and C# references |
| `python3 scripts/dev.py check-ui-theme` | Validate `.tscn` inline overrides, declared theme variations, and minimum 12px font size |
| `python3 scripts/dev.py check-ui-chrome` | Validate UI chrome `StyleBox` margins, 9-slice integrity, and `ScrollContainer` clipping |
| `python3 scripts/dev.py check-l10n-hygiene` | Detect hardcoded C# UI text literals and `.po` whitespace drift |
| `python3 scripts/dev.py format-localization` | Sort `.po` catalogs in UTF-16 Ordinal order and sync `game/project.godot` |
| `python3 scripts/dev.py smoke --capture artifacts/smoke.png` | Run isolated offscreen capture (`xvfb-run` on Linux; pass `--desktop` only when explicitly approved) |
| `python3 scripts/dev.py run` / `editor` | Launch the game or Godot editor with tracked runtime ownership receipts |
| `python3 scripts/dev.py export --preset "Linux" --output exports/game.x86_64` | Export a clean release build and reject leaked `.pdb`/`.xml`/internal artifacts |
| `python3 scripts/dev.py export-smoke --artifact exports/game.x86_64` | Verify exported executable + `.pck` layout and run headless `--export-opening-smoke` |

## Documentation

- GFramework documentation: https://gewuyou.github.io/GFramework
- Contributor and agent rules: [AGENTS.md](AGENTS.md)

## License

### Source Code
Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).

### Game Assets
Game assets (art, audio, fonts, and media) are not covered by the Apache 2.0 license unless explicitly stated otherwise.
