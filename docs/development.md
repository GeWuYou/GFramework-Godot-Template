# Development & Verification Guide

This guide covers daily engineering workflows, `gft` quality gates, lockfile management, progressive-disclosure `AGENTS.md` files, and compile-time analyzer rules for `TemplateGame` (Godot `4.8` .NET + .NET `10.0.403` + GFramework `5.6.0`).

## 1. Environment Bootstrap

- Verify local SDK, Godot binary, and export templates:
  ```bash
  gft doctor
  ```
- Install pinned Godot `4.8` (.NET) and desktop export templates into the per-user cache:
  ```bash
  gft bootstrap-tools
  gft bootstrap-templates --platform desktop
  ```
- `python3 scripts/dev.py <command>` is a thin wrapper forwarding to `gft --config game_tools.toml <command>`.

## 2. Verification Workflows

`game_tools.toml` enables `[check] parallel = true` so static gates run concurrently before build/test/smoke.

| Command | What It Runs |
| :--- | :--- |
| `gft check --parallel` | Full local check: all enabled static gates, Python tests, `doctor`, Release restore/build/test, `ai sync --check`, Godot import, and headless smoke |
| `gft check --release` | Release-grade check: everything above plus locked `ExportRelease` restores for `win-x64` and `linux-x64` |
| `gft check --gates-only` | Fast static gates only (`check-file-size`, `check-localization`, `check-l10n-hygiene`, `check-ui-theme`, `check-ui-chrome`, `check-docs`, Python tests) |
| `gft check-docs` | Pure-stdlib documentation hygiene gate (`DOC001`–`DOC006`: links/paths, `AGENTS.md` byte & line budgets, SSOT parity, dual-CI & `.editorconfig` parity, orphan/topology checks, offline AI index freshness) |
| `gft ai sync --check --offline` | Lockfile-only verification that the managed `AGENTS.md` AI index matches resolved GFramework packages without requiring a NuGet restore |
| `gft api search <query>` / `gft api show <Type>` | Offline inspection of installed GFramework package APIs and XML documentation |
| `gft export-smoke --artifact <path>` | Validates exported executable + `.pck` layout and runs headless `--export-opening-smoke` (`TEMPLATE_GAME_EXPORT_OPENING_PASS`) |

### Non-Intrusive Headless & Xvfb Execution

- `gft import` and `gft smoke` execute headlessly with `--audio-driver Dummy` and isolated user data directories.
- Visual captures (`gft smoke --capture <path>` or `--capture-dir <dir>`) automatically isolate inside Linux `xvfb-run`; pass `--desktop` only with explicit user approval.
- Interactive `gft run` / `gft editor` sessions track ownership under `.local/runtime.json` (`runtime-bind`, `runtime-status`, `runtime-stop`, `runtime-destroy`).
- Never commit `.godot/`, `.local/`, `artifacts/`, `bin/`, or `obj/`.

## 3. NuGet Lockfile Management

`Directory.Build.props` separates NuGet lockfiles per build configuration and export RID so editor/Debug restores never clobber Release or ExportRelease graphs:

- Debug: `packages.lock.json`
- Release: `packages.Release.lock.json`
- ExportRelease: `packages.ExportRelease.<rid>.lock.json` (`win-x64`, `linux-x64`)

Always restore through `gft restore` (or `python3 scripts/dev.py restore`). Only pass `--update-locks` when intentionally changing package references or immediately after instantiating a renamed project:

```bash
gft restore --configuration Release --update-locks
gft restore --configuration Debug --update-locks
gft restore --configuration ExportRelease --runtime win-x64 --update-locks
gft restore --configuration ExportRelease --runtime linux-x64 --update-locks
```

## 4. Localization Workflow

- Catalogs live under `game/localization/` (`zh_CN` default, `en`) and are governed by `scripts/localization/domains.json`.
- Keys follow `l10n.<domain>.<key>`, sorted in UTF-16 Ordinal order across all locales with matching `.NET` composite format placeholders.
- After editing `.po` files, run `gft format-localization` to sort entries and synchronize `locale/translations` in `game/project.godot`.
- Validate catalogs, unused keys, and static C# references (`GameText.Tr`, `GameText.Fmt`, `TranslationServer.Translate`) with `gft check-localization`, and check hardcoded UI literals & `.po` whitespace hygiene with `gft check-l10n-hygiene`.

## 5. Nested `AGENTS.md` Progressive Disclosure

- Root [AGENTS.md](../AGENTS.md) holds global invariants and the managed GFramework AI index (`<= 10 KB` total, `<= 8 KB` handwritten, lines `<= 350` chars).
- Pure domain rules live in [src/TemplateGame.Core/AGENTS.md](../src/TemplateGame.Core/AGENTS.md).
- Godot presentation, UI, audio, and persistence rules live in [game/AGENTS.md](../game/AGENTS.md).

## 6. `.editorconfig` Analyzer Overview (`GodotGameStrict`)

Never weaken, suppress, or downgrade enforced analyzer rules in `.editorconfig` or `Directory.Build.props`:

- **File & method ceilings**:
  - `src/` and `game/` C# files: `<= 500` physical lines (`GF_Size_001`), methods `<= 80` lines / `<= 40` statements (`MA0051`).
  - `tests/` and `game/acceptance/` C# files: `<= 800` lines, methods `<= 120` lines / `<= 80` statements.
  - Partial types: `<= 1500` aggregate lines and `<= 8` files (`GF_Size_002`); no mechanical numbered split filenames (`GF_Size_003`).
  - Non-C# assets checked by `gft check-file-size`: Python scripts `<= 600` lines, Python tests `<= 800` lines, `.gdshader` files `<= 300` lines.
- **Architecture, determinism & AOT safety**:
  - `GF_Arch_001`: `TemplateGame.Core` cannot reference `Godot.*`, `GFramework.Godot.*`, or `Microsoft.Extensions.DependencyInjection.*`.
  - `GF_Arch_002`: No service-locator/DI container access outside composition roots.
  - `GF_Reflect_001` & `IL2026`/`IL3050`/`IL2060`/`IL2070`/`IL2075`: No runtime reflection, `dynamic`, or reflection JSON in production code.
  - `GF_Det_001`: Deterministic simulation APIs only.
- **Godot, lifecycle & Meziantou gates**:
  - `GF_Godot_001`–`GF_Godot_009`: `SetAnchorsAndOffsetsPreset`, generated `InputActions`, `LocalizationKeys` (including format arity `GF_Godot_008`), `ThemeVariations`/`ThemeColors`/`ThemeFonts` (`GF_Godot_007`), theme facade discipline, allocation-clean frame loops, `IStorage`/`GodotFileStorage` writes, and shader parameter constants (`GF_Godot_009`).
  - `GF_Life_001`–`GF_Life_005`: Capture resource leases and event handles; never call `ConfigureAwait(false)` in Godot nodes or async architecture hosts; avoid `async void` (`GF_Life_004`) and signal/event subscription leaks (`GF_Life_005`).
  - `MA0015`, `MA0025`, `MA0051`, `MA0056`: Enforced as build errors.

## Related Documentation

- [Documentation Index](README.md)
- [Game Design Document](design.md)
- [Root Agent Rules](../AGENTS.md)
