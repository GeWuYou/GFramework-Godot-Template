# AGENTS.md — `game/`

Layer rules for the Godot 4.8 .NET presentation and runtime host (`game/TemplateGame.csproj`). Read root [AGENTS.md](../AGENTS.md) for global invariants and [docs/development.md](../docs/development.md) for full gate details.

## Composition Root & Runtime Primitives

- Keep DI wiring and architecture registration confined to composition roots (`game/app/GameArchitecture.cs`, `game/app/GameRoot.cs`, `game/acceptance/`); never access DI containers elsewhere (`GF_Arch_002`).
- Reuse installed GFramework 5.5.0 primitives instead of hand-rolling infrastructure (inspect signatures offline with `gft api search` / `gft api show`):
  - Host & UI routing: `GodotGameHost`, `AddGodotGameRuntime` (`GodotRuntimeOptions.PauseDuringTransition`), `UiService` (explicit `ownsControl`), `IPauseStackManager` + `GodotPauseHandler`, `ThemeVariations.*` (generated from `template_theme.tres`), `Ui.*`, `GodotModalShell`, `GodotSettingsModal`, `UiDirtyGroup`/`UiDirtySlot<T>`, `UiSubscriptionScope`, `GodotConfirmDialog`, `GodotToastStack`, `GodotAnchoredPopover`.
  - Persistence & settings: `VersionedDocumentStore<T>`, `GuardedDocumentSlot<T>` & `GuardedSaveWorkflow` (`AutoSaveDebounceOptions`), `ScopedStorage`/`GodotFileStorage`, `GodotSettings.CreateModelWithOptions` (`GodotSettingsOptions`), `SettingsModel<UnifiedSettingsDataRepository>`, `SettingsRowFactory`, `GodotRebindRow`, `[GenerateSettingsData]`, and `game/settings/GameSettingsJsonContext.cs`.
  - Audio & diagnostics: `GodotAudioServiceOptions.FromBusMap`, `GodotDiagnosticsCoordinator.ExportBundleWithWatermarkAsync`, `GeWuYou.GFramework.Godot.Acceptance`, `GodotUiReadabilityProbe`, `GameVersionFormatter`.

## Godot, Lifecycle & UI Gates

- **`GF_Godot_001`–`GF_Godot_006`**: Use `SetAnchorsAndOffsetsPreset`, generated `InputActions` & `LocalizationKeys` constants, centralized theme definitions (`game/presentation/template_theme.tres`), allocation-clean `_Process`/`_PhysicsProcess`/`_Input` loops, and `IStorage`/`GodotFileStorage` writes (no raw `System.IO.File` writes outside `game/acceptance/`).
- **`GF_Life_001`–`GF_Life_003`**: Capture resource leases and subscription/pause handles; never call `ConfigureAwait(false)` inside Godot nodes or async hosts.
- **Size ceilings**: `game/` files `<= 500` lines (`<= 80` lines / `<= 40` statements per method); `game/acceptance/` files `<= 800` lines (`<= 120` lines / `<= 80` statements).
- **UI & localization gates**: Keep inline `.tscn` theme overrides at `0`, minimum font size `>= 12px`, and all user-facing strings in `game/localization/` via `scripts/localization/domains.json`. Run `gft format-localization` after `.po` edits and verify with `gft check-localization`, `gft check-l10n-hygiene`, `gft check-ui-theme`, and `gft check-ui-chrome`.
- **Headless & Xvfb verification**: Run `gft import` and `gft smoke` headlessly; visual captures default to isolated `xvfb-run` on Linux.
