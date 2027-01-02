# GFramework-Godot-Template

A modern **Godot 4.8 (.NET)** + **.NET 10** + **GFramework 5.6.0** game template with a strict 3-project architecture, single-line `GeWuYou.GFramework.Godot.All` adoption, compile-time Roslyn quality gates (`GodotGameStrict`), deterministic locked NuGet restores, typed `.po` localization (`LocalizationKeys`), offline NuGet AI skill sync (`gft ai sync`), and declarative `gframework-game-tools 2.5.0` (`gft` CLI) verification tooling.

## Architecture Overview

```text
TemplateGame.sln
├── game_tools.toml                 # Declarative gframework-game-tools 2.5.0 (gft CLI) configuration
├── .agents/skills/gframework-*     # Synced GFramework AI skills (enforced via `gft ai sync --check`)
├── src/TemplateGame.Core/          # Pure C# simulation, rules, and AOT-safe JSON catalog (zero Godot refs)
├── game/                           # Godot 4.8 .NET host, scenes, UI presentation, and gettext .po catalogs
│   ├── TemplateGame.csproj
│   ├── project.godot
│   └── localization/{zh_CN,en}/{common,settings}.po
├── tests/TemplateGame.Core.Tests/  # Fast NUnit tests running purely on .NET 10 (no Godot binary needed)
└── scripts/                        # Thin dev/auto-tag wrappers, project renamer, and localization manifest
```

### Key Guardrails Built In

- **Strict Layer Isolation**: `TemplateGame.Core` enforces `IsAotCompatible=true` and forbids `Godot.*`, `GFramework.Godot.*`, and DI container references (`GF_Arch_001`, `GF_Arch_002`).
- **Compile-Time Analyzer Gates**: Powered by `GeWuYou.GFramework.Godot.All` (`5.6.0`, bundling runtime + `Game.SourceGenerators` + `Godot.SourceGenerators` + `Analyzers`), `GeWuYou.GFramework.Analyzers` (`5.6.0`, `GodotGameStrict` preset), and `Meziantou.Analyzer` (`3.0.344`) via `.editorconfig`:
  - File and method ceilings (`GF_Size_001`–`GF_Size_003`, `MA0051`).
  - Zero runtime reflection / trim-safe serialization (`GF_Reflect_001`, `IL2026`, `IL3050`, `IL2060`, `IL2070`, `IL2075`, plus `ReflectionGateContractAssert`).
  - Determinism, Godot UI/theme/shader/localization arity, input-action, storage, and async lifecycle safety (`GF_Det_001`, `GF_Godot_001`–`GF_Godot_009`, `GF_Life_001`–`GF_Life_005`).
- **Offline NuGet AI Discovery**: Synced `AGENTS.md` capability index (`<= 4 KB`) and `.agents/skills/gframework-*` skills maintained via `gft ai sync --check` and offline API inspection via `gft api search/show`.
- **Multi-Profile Locked Restores**: Separate NuGet lockfiles for `Debug`, `Release`, and `ExportRelease` (`win-x64` / `linux-x64`) prevent Godot editor restores from clobbering release or export dependency graphs.
- **Multi-Domain Gettext Localization**: Sorted `.po` catalogs under `game/localization/<locale>/<domain>.po` validated for key parity, placeholder arity, Han-character leaks, and C# call-site references.
- **Non-Intrusive Verification**: Headless `--import` and `--smoke` checks run without opening desktop windows; Linux screenshot captures isolate inside `xvfb-run` by default.

## Prerequisites

- **.NET SDK `10.0.403`** (pinned in `global.json`) with the `.NET 10` runtime.
- **Python `3.11+`** with **`gframework-game-tools 2.5.0`** installed (zero third-party runtime dependencies):
  ```bash
  curl -fsSL https://github.com/GeWuYou/GFramework/releases/download/v5.6.0/gframework_game_tools-2.5.0-py3-none-any.whl -o gframework_game_tools-2.5.0-py3-none-any.whl
  echo 'fbe4c79c3b516a51cf46e3a4293bdb5c6b3aa3f0252dabb52b3b120478d1db63  gframework_game_tools-2.5.0-py3-none-any.whl' | sha256sum -c -
  python3 -m pip install --no-deps gframework_game_tools-2.5.0-py3-none-any.whl
  gft --version
  ```
- **Godot `4.8` (.NET / Mono)** — install automatically into a verified per-user cache with:
  ```bash
  gft bootstrap-tools
  ```
- *(Optional, Linux screenshot capture)* `xvfb-run` (`xvfb` package) for offscreen visual smoke captures.

## Quick Start

### 1. Instantiate Your Project

Use the template rename script to replace `TemplateGame` identifiers, project files, smoke markers, and cache namespaces in one step:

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

All workflows run through `gft` (configured by `game_tools.toml`) or its thin compatibility wrapper `python3 scripts/dev.py`:

| Command | Purpose |
| :--- | :--- |
| `gft doctor` | Verify `.NET 10.0.403`, Godot `4.8.stable.mono`, and export templates |
| `gft bootstrap-tools` | Download and SHA-512-verify Godot `4.8` .NET into the user cache |
| `gft bootstrap-templates --platform desktop` | Download and verify Godot `4.8` .NET export templates |
| `gft check` | **Full local check**: static gates, doctor, Release restore/build/test, Godot import & headless smoke |
| `gft check --release` | **Release-grade check**: adds locked `ExportRelease` (`win-x64`, `linux-x64`) lockfile checks |
| `gft check --gates-only` | Run only static quality gates (`check-file-size`, `check-docs`, localization, UI theme/chrome, l10n hygiene) |
| `gft check-docs` | Validate Markdown links/paths, `AGENTS.md` byte & line budgets, SSOT/CI parity, and doc topology (`DOC001`–`DOC006`) |
| `gft api search <query>` / `gft api show <Type>` | Inspect exact installed GFramework NuGet capabilities & XML docs offline |
| `gft ai sync` / `gft ai sync --check --offline` | Synchronize or offline-verify bounded `AGENTS.md` AI index & `.agents/skills/gframework-*` skills |
| `gft check-file-size --report` | Verify Python and `.gdshader` file-size ceilings |
| `gft check-localization` | Validate `.po` catalogs, key parity, placeholders, unused keys, and C# references |
| `gft check-ui-theme` | Validate `.tscn` inline overrides, declared theme variations, and minimum 12px font size |
| `gft check-ui-chrome` | Validate UI chrome `StyleBox` margins, 9-slice integrity, and `ScrollContainer` clipping |
| `gft check-l10n-hygiene` | Detect hardcoded C# UI text literals and `.po` whitespace drift |
| `gft format-localization` | Sort `.po` catalogs in UTF-16 Ordinal order and sync `game/project.godot` |
| `gft smoke --capture artifacts/smoke.png` | Run isolated offscreen capture (`xvfb-run` on Linux; pass `--desktop` only when explicitly approved) |
| `gft run` / `editor` | Launch the game or Godot editor with tracked runtime ownership receipts |
| `gft export --preset "Linux" --output exports/game.x86_64` | Export a clean release build and reject leaked `.pdb`/`.xml`/internal artifacts |
| `gft export-smoke --artifact exports/game.x86_64` | Verify exported executable + `.pck` layout and run headless `--export-opening-smoke` |

## Documentation

- Documentation index: [docs/README.md](docs/README.md)
- Game design template: [docs/design.md](docs/design.md)
- Development & verification guide: [docs/development.md](docs/development.md)
- Contributor and agent rules: [AGENTS.md](AGENTS.md)
- GFramework documentation: https://gewuyou.github.io/GFramework

## License

### Source Code
Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).

### Game Assets
Game assets (art, audio, fonts, and media) are not covered by the Apache 2.0 license unless explicitly stated otherwise.
