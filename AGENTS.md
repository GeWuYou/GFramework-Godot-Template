# AGENTS.md

This document defines the architecture, quality gates, and verification workflows for `TemplateGame` (Godot 4.8 .NET + .NET 10.0.403 + GFramework 5.0.0).

All contributors and AI agents must follow these rules when modifying this repository.

## Project Structure (3-Project Solution)

The solution root is `TemplateGame.sln` targeting `net10.0` with SDK `10.0.403` pinned in `global.json`:

- `src/TemplateGame.Core/`: Pure C# domain/simulation/content library (`IsAotCompatible=true`). Must have **zero** dependencies on `Godot.*`, `GFramework.Godot.*`, or DI containers (`GF_Arch_001`). Uses `System.Text.Json` source generation (`TemplateGameJsonContext`) and embedded JSON rules (`Content/Rules/*.json`).
- `game/`: Godot 4.8 .NET presentation and runtime host (`TemplateGame.csproj`, `project.godot`, `export_presets.cfg`, `app/`, `presentation/`, `settings/`, `localization/`). Uses GFramework 5.0.0 runtime primitives (`GodotGameHost`, `AddGodotGameRuntime(..., options: new GodotRuntimeOptions { ... })`, `UiService` retained modal routing with explicit `ownsControl`, `IPauseStackManager` + `GodotPauseHandler`, `GodotConfirmDialog`, `GodotLocalizationService`, `GodotDiagnosticsCoordinator.ExportBundleWithWatermarkAsync`, `GodotAudioServiceOptions.FromBusMap`, `SettingsModel<UnifiedSettingsDataRepository>`, `SettingsRowFactory` with `Label` handles, `GodotRebindRow`, `[GenerateSettingsData]`, zero-reflection `GameSettingsJsonContext`, `GeWuYou.GFramework.Godot.Acceptance`, and `GameVersionFormatter`).
- `tests/TemplateGame.Core.Tests/`: NUnit test suite verifying pure domain logic, content loading, and reflection/architecture contracts without requiring the Godot binary.
- `game_tools.toml` & `scripts/`: Declarative workflow configuration for installed `gframework-game-tools` (`2.0.0`, `gft` CLI) plus thin compatibility wrappers (`scripts/dev.py`, `scripts/auto_tag.py`), project instantiation (`scripts/rename_project.py`), localization manifest (`scripts/localization/domains.json`), and Python unit tests (`scripts/tests/`).

## Compile-Time & Static Quality Gates

Never weaken, suppress, or downgrade enforced rules in `.editorconfig` or `Directory.Build.props` (`<GFrameworkAnalyzerPreset>GodotGameStrict</GFrameworkAnalyzerPreset>`):

- **File & method size**:
  - `src/**.cs` and `game/**.cs`: `<= 500` physical lines (`GF_Size_001`), methods `<= 80` lines / `<= 40` statements (`MA0051`).
  - `tests/**.cs` and `game/acceptance/**.cs`: `<= 800` lines, methods `<= 120` lines / `<= 80` statements.
  - Partial types: `<= 1500` aggregate lines and `<= 8` files (`GF_Size_002`). No mechanical numbered splits such as `*.Part1.cs` (`GF_Size_003`).
  - Non-C# assets checked by `gft check-file-size`: `scripts/*.py <= 600` lines, `scripts/tests/*.py <= 800` lines, `game/**/*.gdshader <= 300` lines.
- **Architecture, determinism & AOT safety**:
  - `GF_Arch_001`: `TemplateGame.Core` cannot reference `Godot.*`, `GFramework.Godot.*`, or `Microsoft.Extensions.DependencyInjection.*`.
  - `GF_Arch_002`: No service-locator/DI container calls outside composition roots.
  - `GF_Reflect_001` & `IL2026`/`IL3050`/`IL2060`/`IL2070`/`IL2075`: No runtime reflection, `dynamic`, or reflection-based JSON serialization in production code.
  - `GF_Det_001`: Deterministic simulation discipline enforced via `GodotGameStrict`.
- **Godot & lifecycle safety**:
  - `GF_Godot_001`–`GF_Godot_004`: Use `SetAnchorsAndOffsetsPreset`, generated `InputActions` constants, theme discipline, and allocation-clean frame loops.
  - `GF_Life_001`–`GF_Life_003`: Capture resource leases and event handles; never call `ConfigureAwait(false)` inside Godot nodes or async architecture hosts.
  - `MA0015`, `MA0025`, `MA0051`, `MA0056`: Enforced as build errors.
- **Locked NuGet dependency graphs**:
  - `Directory.Build.props` separates lockfiles per configuration and RID (`packages.lock.json`, `packages.Release.lock.json`, `packages.ExportRelease.<rid>.lock.json`).
  - Always restore through `gft restore` (or `python3 scripts/dev.py restore`). Only pass `--update-locks` when intentionally changing package references or after instantiating a renamed project.

## Localization Rules

- Catalogs live under `game/localization/<locale>/<domain>.po` and are governed by `scripts/localization/domains.json` (`defaultLocale: zh_CN`, locales `zh_CN` and `en`).
- Keys follow `l10n.<domain>.<key>` and must stay sorted in UTF-16 Ordinal order across every locale with matching `.NET` composite format placeholders.
- Run `gft format-localization` (or `python3 scripts/dev.py format-localization`) after adding or editing keys to sort `.po` files and sync `locale/translations` in `game/project.godot`.
- Validate catalogs, unused keys, and static C# references (`GameText.Tr`, `GameText.Fmt`, `TranslationServer.Translate`) with `gft check-localization`, and verify UI hardcoded-text & `.po` whitespace hygiene with `gft check-l10n-hygiene`.

## Verification & Non-Intrusive Execution

Use `gft` (backed by `game_tools.toml` and `gframework-game-tools 2.0.0`) or its thin wrapper `python3 scripts/dev.py` as the single development entrypoint:

- **Fast check** (default):
  `gft check` (or `python3 scripts/dev.py check`)
  Runs enabled static gates (`check-file-size`, `check-localization`, `check-l10n-hygiene`, `check-ui-theme`, `check-ui-chrome`), `doctor`, `restore --configuration Release`, `build`, `test`, `import`, and headless `smoke`.
- **Full release-grade check**:
  `gft check --release` (or `python3 scripts/dev.py check --release`)
  Adds locked `ExportRelease` restores for `win-x64` and `linux-x64` on top of all static gates and native verification.
- **Static gates only**:
  `gft check --gates-only`
- **Static UI & localization gates**:
  - `gft check-ui-theme`: Enforces `.tscn` inline theme-override limits, declared `theme_type_variation` tokens in `game/presentation/template_theme.tres`, and minimum 12px font size.
  - `gft check-ui-chrome`: Enforces 9-slice, `StyleBox` content-margin vs. border safety, and `ScrollContainer` clipping rules.
  - `gft check-l10n-hygiene`: Rejects hardcoded C# UI display text literals and `.po` leading/trailing whitespace drift.
- **Exported artifact smoke**:
  - `gft export-smoke --artifact <path>`: Verifies exported executable + `.pck` layout and runs headless `--export-opening-smoke` (expecting `TEMPLATE_GAME_EXPORT_OPENING_PASS`).
- **Non-intrusive headless & Xvfb validation**:
  - `gft import` and `gft smoke` run completely headless with `--audio-driver Dummy` and isolated user data.
  - Visual captures (`gft smoke --capture <path>` or `--capture-dir <dir>`) automatically run inside isolated Linux `xvfb-run` without popping up desktop windows or audio. Only pass `--desktop` with explicit user approval.
  - Interactive commands (`run`, `editor`) track owned processes via `.local/runtime.json` and support `runtime-bind`, `runtime-status`, `runtime-stop`, and `runtime-destroy`.
- **Logs & outputs**: Never commit `.godot/`, `.local/`, `artifacts/`, `bin/`, or `obj/`.

## Instantiating a New Project

When deriving a new game from this template, run:

```bash
python3 scripts/rename_project.py --name MyGame --display-name "My Game" --slug mygame --remove-rename-tools
```

Then regenerate NuGet lockfiles (`python3 scripts/dev.py restore --configuration Release --update-locks` and `Debug` / `ExportRelease` profiles as needed) and run `python3 scripts/dev.py check`.

## Commit & Pull Request Conventions

- Use Conventional Commits: `<type>(<scope>): <summary>`.
- Keep PRs focused, include verification commands/outputs, and never commit generated build outputs or local secrets.
