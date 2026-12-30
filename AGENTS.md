# AGENTS.md

This document defines the architecture, quality gates, and verification workflows for `TemplateGame` (Godot 4.8 .NET + .NET 10.0.403 + GFramework 5.3.0).

All contributors and AI agents must follow these rules when modifying this repository.

## Project Structure (3-Project Solution)

The solution root is `TemplateGame.sln` targeting `net10.0` with SDK `10.0.403` pinned in `global.json`:

- `src/TemplateGame.Core/`: Pure C# domain/simulation/content library (`IsAotCompatible=true`). Must have **zero** dependencies on `Godot.*`, `GFramework.Godot.*`, or DI containers (`GF_Arch_001`). Uses `System.Text.Json` source generation (`TemplateGameJsonContext`) and embedded JSON rules (`Content/Rules/*.json`).
- `game/`: Godot 4.8 .NET presentation and runtime host (`TemplateGame.csproj` referencing `GeWuYou.GFramework.Godot.All`, `project.godot`, `export_presets.cfg`, `app/`, `presentation/`, `save/`, `settings/`, `localization/`). Uses GFramework 5.3.0 runtime primitives (`GodotGameHost`, `AddGodotGameRuntime(..., options: new GodotRuntimeOptions { ... })`, `UiService` retained modal routing with explicit `ownsControl`, `IPauseStackManager` + `GodotPauseHandler`, `GodotConfirmDialog`, `GodotToastStack`, `GodotAnchoredPopover`, `GodotLocalizationService` + generated `LocalizationKeys` & `AudioBuses`, `VersionedDocumentStore<T>` + `GuardedSaveWorkflow` + `DirtyFlushDebouncePolicy` over `ScopedStorage`/`GodotFileStorage`, `GodotDiagnosticsCoordinator.ExportBundleWithWatermarkAsync`, `GodotAudioServiceOptions.FromBusMap`, `SettingsModel<UnifiedSettingsDataRepository>`, `SettingsRowFactory` with `Label` handles, `GodotRebindRow`, `[GenerateSettingsData]`, zero-reflection `GameSettingsJsonContext`, `GeWuYou.GFramework.Godot.Acceptance` + `GodotUiReadabilityProbe`, and `GameVersionFormatter`).
- `tests/TemplateGame.Core.Tests/`: NUnit test suite verifying pure domain logic, content loading, and reflection/architecture contracts without requiring the Godot binary.
- `game_tools.toml`, `.agents/skills/gframework-*`, & `scripts/`: Declarative workflow configuration for installed `gframework-game-tools` (`2.3.0`, `gft` CLI, including `gft api search/show` and `gft ai sync --check`) plus thin compatibility wrappers (`scripts/dev.py`, `scripts/auto_tag.py`), project instantiation (`scripts/rename_project.py`), localization manifest (`scripts/localization/domains.json`), and Python unit tests (`scripts/tests/`).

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
  - `GF_Godot_001`–`GF_Godot_006`: Use `SetAnchorsAndOffsetsPreset`, generated `InputActions` & `LocalizationKeys` constants, theme discipline, allocation-clean frame loops, and `IStorage`/`GodotFileStorage` instead of direct `System.IO.File` writes.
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

Use `gft` (backed by `game_tools.toml` and `gframework-game-tools 2.3.0`) or its thin wrapper `python3 scripts/dev.py` as the single development entrypoint:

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

<!-- gframework:ai-index:start -->
## GFramework AI Index (v5.3.0)
- Installed packages (14): `GeWuYou.GFramework.Analyzers`, `GeWuYou.GFramework.Core`, `GeWuYou.GFramework.Core.Abstractions`, `GeWuYou.GFramework.Game`, `GeWuYou.GFramework.Game.Abstractions`, `GeWuYou.GFramework.Game.SourceGenerators` (+8 more)
- Mandatory discovery rule: Before implementing infrastructure or guessing framework APIs, run `gft api search <query>` and `gft api show <TypeOrMember> [--signatures]`.

| Need | Entrypoint / Package | Never Hand-Roll |
| --- | --- | --- |
| Roslyn analyzers, presets (GodotGameStrict/… | `analyzers-and-sourcegen` (GFramework.Analyzers) | Manual GetNode string lookups, raw Input action… |
| Composition root, DI wiring, and ordered In… | `Architecture` (GFramework.Core) | Global service locators or static singletons; I… |
| Typed event bus, reactive properties, HFSM… | `EventBus` (GFramework.Core) | Ad-hoc static event brokers without IDisposable… |
| Engine-free gameplay tags, gamepad stick ma… | `GameplayTag` (GFramework.Gameplay.Common) | String-splitting tag hierarchies or ad-hoc dead… |
| Godot 4.8 architecture host, main-thread di… | `GodotGameHost` (GFramework.Godot) | Raw System.IO.File writes under user:// instead… |
| Gamepad input helpers, device-switch hyster… | `GodotGamepadInputHelper` (GFramework.Godot) | Ad-hoc JoypadMotion deadzone polling, flickerin… |
| Isolated headless acceptance harness, diagn… | `GodotAcceptance` (GFramework.Godot.Acceptance) | Ad-hoc CLI flag parsers that mutate live user:/… |
| Toasts, anchored popovers, button feedback,… | `GodotToastStack` (GFramework.Godot) | Custom floating toast stacks or viewport-clampe… |
| Pooled VFX/Sprite2D budgets, procedural hol… | `CombatFeelCoordinator` (GFramework.Godot.Vfx) | Unbounded per-hit Instantiate() particle/Sprite… |
| Godot ENet multiplayer peer transport and U… | `GodotEnetPeerTransport<TEnvelope>` (GFramework.Godot… | Raw ENetMultiplayerPeer boilerplate or hand-rol… |
| Engine-free settings data contracts and loc… | `LocalizationSettingsOptions` (GFramework.Game.Abstra… | Hardcoded locale fallback tables duplicated bet… |
| Single-layer UTF-8 settings persistence, se… | `UnifiedSettingsDataRepository` (GFramework.Game) | Custom ConfigFile or raw JSON settings writers… |
| Atomic versioned saves, corrupt/backup side… | `VersionedDocumentStore<T>` (GFramework.Game) | Direct System.IO.File.WriteAllText/WriteAllByte… |
| ... | Run `gft api search <query>` (+6 more) | - |

### Optional / When NOT to Use
- `GeWuYou.GFramework.Cqrs`: Skip for small prototypes or simple direct method calls where request/handler indirection…
- `GeWuYou.GFramework.Game.Modding`: Skip for pure NativeAOT builds or games that only need data-only YAML content packs.
- `GeWuYou.GFramework.Ecs.Arch`: Skip when entity counts are small and plain C# models or Godot nodes are simpler to maint…
- `GeWuYou.GFramework.Networking`: Skip for offline single-player games; add GeWuYou.GFramework.Godot.Networking or Networki…
- `GeWuYou.GFramework.Networking.Steam`: Skip for non-Steam builds or offline games that do not integrate Steamworks lobbies, SDR…
- `GeWuYou.GFramework.Godot.Testing`: Skip when pure C# rules can be tested directly with GeWuYou.GFramework.Testing without sc…
- `GeWuYou.GFramework.Godot.Yaml`: Skip if your project does not load YAML data tables from Godot res:// or exported PCK res…
- `GeWuYou.GFramework.Game.Harmony`: Skip for NativeAOT builds or games that only support data-only content packs without runt…

### Synced Skills
- `gframework-gameplay-determinism`: `.agents/skills/gframework-gameplay-determinism/SKILL.md`
- `gframework-godot-runtime`: `.agents/skills/gframework-godot-runtime/SKILL.md`
- `gframework-persistence-saves`: `.agents/skills/gframework-persistence-saves/SKILL.md`
- `gframework-sourcegen-analyzers`: `.agents/skills/gframework-sourcegen-analyzers/SKILL.md`
<!-- gframework:ai-index:end -->
