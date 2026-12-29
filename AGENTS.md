# AGENTS.md

This document defines the architecture, quality gates, and verification workflows for `TemplateGame` (Godot 4.8 .NET + .NET 10.0.403 + GFramework 4.1.1).

All contributors and AI agents must follow these rules when modifying this repository.

## Project Structure (3-Project Solution)

The solution root is `TemplateGame.sln` targeting `net10.0` with SDK `10.0.403` pinned in `global.json`:

- `src/TemplateGame.Core/`: Pure C# domain/simulation/content library (`IsAotCompatible=true`). Must have **zero** dependencies on `Godot.*`, `GFramework.Godot.*`, or DI containers (`GF_Arch_001`). Uses `System.Text.Json` source generation (`TemplateGameJsonContext`) and embedded JSON rules (`Content/Rules/*.json`).
- `game/`: Godot 4.8 .NET presentation and runtime host (`TemplateGame.csproj`, `project.godot`, `export_presets.cfg`, `app/`, `presentation/`, `settings/`, `localization/`). Uses GFramework 4.1.1 runtime primitives (`GodotGameHost`, `AddGodotGameRuntime(..., wireInputBridge: true)`, `UiService` retained modal routing, `IPauseStackManager` + `GodotPauseHandler`, `GodotConfirmDialog`, `GodotLocalizationService`, `GodotDiagnosticsCoordinator.ExportBundleWithWatermarkAsync`, `SettingsRowFactory`, `GodotRebindRow`, `[GenerateSettingsData]`, and `GameVersionFormatter`).
- `tests/TemplateGame.Core.Tests/`: NUnit test suite verifying pure domain logic, content loading, and reflection/architecture contracts without requiring the Godot binary.
- `scripts/`: Python 3.11+ development, export, localization, file-size, and project-instantiation tooling (`dev.py`, `dev_export.py`, `check_file_size.py`, `check_localization.py`, `rename_project.py`, `tests/`). Vendored shared runtime helpers (`gframework_game_tools` v1.7.0) live in `scripts/gframework_game_tools/` (do not edit manually; update via upstream `vendor.py`).

## Compile-Time & Static Quality Gates

Never weaken, suppress, or downgrade enforced rules in `.editorconfig` or `Directory.Build.props`:

- **File & method size**:
  - `src/**.cs` and `game/**.cs`: `<= 500` physical lines (`GF_Size_001`), methods `<= 80` lines / `<= 40` statements (`MA0051`).
  - `tests/**.cs` and `game/acceptance/**.cs`: `<= 800` lines, methods `<= 120` lines / `<= 80` statements.
  - Partial types: `<= 1500` aggregate lines and `<= 8` files (`GF_Size_002`). No mechanical numbered splits such as `*.Part1.cs` (`GF_Size_003`).
  - Non-C# assets checked by `scripts/check_file_size.py`: `scripts/*.py <= 600` lines, `scripts/tests/*.py <= 800` lines, `game/**/*.gdshader <= 300` lines.
- **Architecture & AOT safety**:
  - `GF_Arch_001`: `TemplateGame.Core` cannot reference `Godot.*`, `GFramework.Godot.*`, or `Microsoft.Extensions.DependencyInjection.*`.
  - `GF_Arch_002`: No service-locator/DI container calls outside composition roots.
  - `GF_Reflect_001` & `IL2026`/`IL3050`/`IL2060`/`IL2070`/`IL2075`: No runtime reflection, `dynamic`, or reflection-based JSON serialization in production code.
- **Godot & lifecycle safety**:
  - `GF_Godot_001`: Use `SetAnchorsAndOffsetsPreset`, never bare `SetAnchorsPreset`.
  - `GF_Godot_002`: Never hardcode input action string literals; use generated input action constants.
  - `GF_Life_001`–`GF_Life_003`: Capture resource leases and event handles; never call `ConfigureAwait(false)` inside Godot nodes or async architecture hosts.
  - `MA0015`, `MA0025`, `MA0051`, `MA0056`: Enforced as build errors.
- **Locked NuGet dependency graphs**:
  - `Directory.Build.props` separates lockfiles per configuration and RID (`packages.lock.json`, `packages.Release.lock.json`, `packages.ExportRelease.<rid>.lock.json`).
  - Always restore through `python3 scripts/dev.py restore`. Only pass `--update-locks` when intentionally changing package references or after instantiating a renamed project.

## Localization Rules

- Catalogs live under `game/localization/<locale>/<domain>.po` and are governed by `scripts/localization/domains.json` (`defaultLocale: zh_CN`, locales `zh_CN` and `en`).
- Keys follow `l10n.<domain>.<key>` and must stay sorted in UTF-16 Ordinal order across every locale with matching `.NET` composite format placeholders.
- Run `python3 scripts/dev.py format-localization` after adding or editing keys to sort `.po` files and sync `locale/translations` in `game/project.godot`.
- Validate catalogs, unused keys, and static C# references (`GameText.Tr`, `GameText.Fmt`, `TranslationServer.Translate`) with `python3 scripts/dev.py check-localization`, and verify UI hardcoded-text & `.po` whitespace hygiene with `python3 scripts/dev.py check-l10n-hygiene`.

## Verification & Non-Intrusive Execution

Use `scripts/dev.py` as the single development entrypoint:

- **Fast prototype check** (default):
  `python3 scripts/dev.py check`
  Runs `check-file-size`, `doctor`, `restore --configuration Release`, `build`, `test`, `import`, and headless `smoke`.
- **Full release-grade check**:
  `python3 scripts/dev.py check --release`
  Adds `check-localization`, `check-ui-theme` (`THEME001`–`THEME003`), `check-ui-chrome` (`UIB001`–`UIB005`), `check-l10n-hygiene` (`L10N201`–`L10N202`), and locked `ExportRelease` restores for `win-x64` and `linux-x64`.
- **Static UI & localization gates**:
  - `python3 scripts/dev.py check-ui-theme`: Enforces `.tscn` inline theme-override limits, declared `theme_type_variation` tokens in `game/presentation/template_theme.tres`, and minimum 12px font size.
  - `python3 scripts/dev.py check-ui-chrome`: Enforces 9-slice, `StyleBox` content-margin vs. border safety, and `ScrollContainer` clipping rules.
  - `python3 scripts/dev.py check-l10n-hygiene`: Rejects hardcoded C# UI display text literals and `.po` leading/trailing whitespace drift.
- **Exported artifact smoke**:
  - `python3 scripts/dev.py export-smoke --artifact <path>`: Verifies exported executable + `.pck` layout and runs headless `--export-opening-smoke` (expecting `TEMPLATE_GAME_EXPORT_OPENING_PASS`).
- **Non-intrusive headless & Xvfb validation**:
  - `python3 scripts/dev.py import` and `python3 scripts/dev.py smoke` run completely headless with `--audio-driver Dummy` and isolated user data.
  - Visual captures (`python3 scripts/dev.py smoke --capture <path>` or `--capture-dir <dir>`) automatically run inside isolated Linux `xvfb-run` without popping up desktop windows or audio. Only pass `--desktop` with explicit user approval.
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
