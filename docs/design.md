# TemplateGame Design Document

> **Template Notice**: Replace the placeholder sections below with your game's authoritative design specification after instantiating the project from the template. Keep this document concise and treat it as the single source of truth (SSOT) for gameplay intent.

## 1. Overview & Pillars

- **Title**: `TemplateGame`
- **Genre / Target Platform**: Desktop (`win-x64`, `linux-x64`), Godot 4.8 (.NET) + .NET 10
- **Core Pillars**:
  1. *Pillar 1 — Clarity*: Define the primary player fantasy and visual/UX readability goal.
  2. *Pillar 2 — Determinism*: Keep gameplay rules deterministic inside `src/TemplateGame.Core/` so sessions are testable and reproducible.
  3. *Pillar 3 — Responsiveness*: Keep UI feedback, input rebinding, audio, and save flows snappy and resilient.

## 2. Core Loop

Describe the minute-to-minute player loop and state transitions:

1. **Title / Main Menu**: Start new session, continue saved session, adjust settings, or quit.
2. **Active Gameplay**: Core player actions, simulation ticks, and win/loss conditions (entry point: `src/TemplateGame.Core/Session/GameSession.cs`).
3. **Pause & Meta Flow**: Pause stack modal, settings adjustments, diagnostics export, and safe return to menu.

## 3. Progression & Content Rules

- **Rule Data Location**: Static balance and progression tables live as embedded JSON under `src/TemplateGame.Core/Content/Rules/balance.json` and are deserialized via `src/TemplateGame.Core/Content/TemplateGameJsonContext.cs`.
- **Progression Outline**:
  - *Short-term*: Immediate session goals, scoring, or encounter pacing.
  - *Mid-term*: Unlocks, difficulty tiers, or chapter progression.
  - *Long-term*: Replayability hooks, mastery metrics, or endgame goals.

## 4. Core Systems

| System | Design Notes | Primary Implementation |
| :--- | :--- | :--- |
| Simulation & Rules | Pure C# state transitions, zero engine coupling | `src/TemplateGame.Core/Session/GameSession.cs` |
| Content & Balance | Source-generated JSON catalogs validated by NUnit | `src/TemplateGame.Core/Content/GameCatalog.cs` |
| Presentation & Theme | Shared theme variations, 9-slice chrome, readable typography | `game/presentation/template_theme.tres` |
| Save & Persistence | Versioned atomic saves with guarded write/flush semantics | `game/save/GameSaveService.cs` |
| Settings & Input | Unified settings repository, display/audio/accessibility/keybinds | `game/settings/GameSettingsService.cs` |
| Localization | Multi-domain gettext `.po` catalogs (`zh_CN`, `en`) | `scripts/localization/domains.json` |
| Audio | Bus-mapped SFX/BGM playback with user volume controls | `game/audio/GameAudioService.cs` |

## 5. Out of Scope / Non-Goals

List explicitly deferred features here so contributors and AI agents avoid scope creep during early milestones.

## Related Documentation

- [Documentation Index](README.md)
- [Development & Verification Guide](development.md)
- [Root Agent Rules](../AGENTS.md)
