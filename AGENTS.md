# AGENTS.md

This document defines repository-wide invariants, progressive-disclosure documentation routes, and verification workflows for `TemplateGame` (Godot `4.8` .NET + .NET `10.0.403` + GFramework `5.6.0`).

All contributors and AI agents must follow these rules when modifying this repository.

## Progressive Disclosure & Documentation Map

Keep root `AGENTS.md` slim (`<= 10 KB` total, `<= 8 KB` handwritten, lines `<= 350` chars). Read the nested `AGENTS.md` closest to the files you edit before making changes:

- **Documentation index**: [docs/README.md](docs/README.md)
- **Game design SSOT**: [docs/design.md](docs/design.md)
- **Developer workflow, lockfiles & analyzers**: [docs/development.md](docs/development.md)
- **Pure C# core rules**: [src/TemplateGame.Core/AGENTS.md](src/TemplateGame.Core/AGENTS.md)
- **Godot runtime, UI, audio & localization rules**: [game/AGENTS.md](game/AGENTS.md)

## Project Structure (3-Project Solution)

The solution root is `TemplateGame.sln` targeting `net10.0` with SDK `10.0.403` pinned in `global.json`:

- `src/TemplateGame.Core/`: Pure C# domain, simulation, and embedded JSON rules (`IsAotCompatible=true`). Zero `Godot.*`, `GFramework.Godot.*`, or DI dependencies (`GF_Arch_001`). See [src/TemplateGame.Core/AGENTS.md](src/TemplateGame.Core/AGENTS.md).
- `game/`: Godot `4.8` .NET host (`game/TemplateGame.csproj`), scenes, UI theme, audio, save/settings, and gettext `.po` catalogs. See [game/AGENTS.md](game/AGENTS.md).
- `tests/TemplateGame.Core.Tests/`: Fast NUnit suite for domain logic, catalogs, and architecture contracts without requiring the Godot binary.
- `game_tools.toml`, `.agents/skills/`, & `scripts/`: `gft` (`2.5.0`) config, synced skills, thin wrappers (`scripts/dev.py`, `scripts/auto_tag.py`), `scripts/localization/domains.json`, and `scripts/tests/`.

## Non-Negotiable Quality Gates

Never weaken, suppress, or downgrade enforced rules in `.editorconfig` or `Directory.Build.props` (`GodotGameStrict`). Full analyzer details live in [docs/development.md](docs/development.md):

- **Size ceilings**: `src/` & `game/` C# files `<= 500` lines (`GF_Size_001`, methods `<= 80` lines / `<= 40` statements via `MA0051`); `tests/` & `game/acceptance/` `<= 800` lines. Partials `<= 1500` lines / `<= 8` files (`GF_Size_002`, no numbered splits `GF_Size_003`).
- **Architecture, determinism & AOT**: `GF_Arch_001`, `GF_Arch_002`, `GF_Det_001`, `GF_Reflect_001`, and `IL2026`/`IL3050`/`IL2060`/`IL2070`/`IL2075` are build errors.
- **Godot, lifecycle & Meziantou**: `GF_Godot_001`–`GF_Godot_006`, `GF_Godot_008`, `GF_Life_001`–`GF_Life_004`, `MA0015`, `MA0025`, `MA0051`, `MA0056` are build errors (plus `GF_Godot_007`, `GF_Godot_009`, `GF_Life_005` preset warnings).
- **Locked NuGet graphs**: Restore via `gft restore` (`packages.lock.json`, `packages.Release.lock.json`, `packages.ExportRelease.<rid>.lock.json`). Pass `--update-locks` only when changing packages or after renaming the template.
- **Documentation & AI parity**: Keep links, `AGENTS.md` budgets, `.editorconfig` claims, and AI index synchronized (`gft check-docs`, `gft ai sync --check --offline`).

## Verification & Non-Intrusive Execution

Use `gft` (or `python3 scripts/dev.py`) as the single development entrypoint:

- **Default full check**: `gft check` (parallel static gates, Python tests, `doctor`, Release restore/build/test, `ai sync --check`, Godot import, headless smoke).
- **Release-grade check**: `gft check --release` (adds locked `ExportRelease` restores for `win-x64` and `linux-x64`).
- **Docs & AI hygiene**: `gft check-docs` and `gft ai sync --check --offline`.
- **Static gates only**: `gft check --gates-only`.
- **Non-intrusive execution**: `gft import` and `gft smoke` run headlessly (`--audio-driver Dummy`); visual captures (`gft smoke --capture`) isolate inside Linux `xvfb-run` (pass `--desktop` only with explicit approval). Never commit `.godot/`, `.local/`, `artifacts/`, `bin/`, or `obj/`.

## Instantiating a New Project

```bash
python3 scripts/rename_project.py --name MyGame --display-name "My Game" --slug mygame --remove-rename-tools
```

Then regenerate lockfiles (`gft restore --configuration Release --update-locks` and other profiles) and run `gft check`.

## Commit & Pull Request Conventions

- Use Conventional Commits: `<type>(<scope>): <summary>`.
- Keep PRs focused, include verification commands/outputs, and never commit generated build outputs or local secrets.

<!-- gframework:ai-index:start -->
## GFramework AI Index (v5.6.0)
- Installed packages (15): `GeWuYou.GFramework.Analyzers`, `GeWuYou.GFramework.Core`, `GeWuYou.GFramework.Core.Abstractions`, `GeWuYou.GFramework.Game`, `GeWuYou.GFramework.Game.Abstractions`, `GeWuYou.GFramework.Game.SourceGenerators` (+9 more)
- Mandatory discovery rule: Before implementing infrastructure or guessing framework APIs, run `gft api search <query>` and `gft api show <TypeOrMember> [--signatures]`.

| Need | Entrypoint / Package | Never Hand-Roll |
| --- | --- | --- |
| Roslyn analyzers, presets (GodotGameStrict/… | `analyzers-and-sourcegen` (GFramework.Analyzers) | Manual GetNode string lookups, raw Input action… |
| Composition root, DI wiring, and ordered In… | `Architecture` (GFramework.Core) | Global service locators or static singletons; I… |
| Zero-alloc performance monitoring, exclusiv… | `RuntimePerformanceMonitor` (GFramework.Core) | Ad-hoc Stopwatch nested-scope subtractors or cu… |
| Typed event bus, reactive properties, HFSM… | `EventBus` (GFramework.Core) | Ad-hoc static event brokers without IDisposable… |
| Engine-free gameplay tags, gamepad stick ma… | `GameplayTag` (GFramework.Gameplay.Common) | String-splitting tag hierarchies or ad-hoc dead… |
| Grouped audio service, frame deduplication,… | `GodotAudioService` (GFramework.Godot) | Per-frame duplicate SFX triggers, unguarded Sub… |
| Godot 4.8 architecture host, storage/settin… | `GodotGameHost` (GFramework.Godot) | Raw System.IO.File writes under user:// instead… |
| UI input bridge, zero-poll GamepadOnly focu… | `GodotUiInputBridge` (GFramework.Godot) | Ad-hoc JoypadMotion deadzone polling, flickerin… |
| Isolated headless acceptance harness, diagn… | `GodotAcceptance` (GFramework.Godot.Acceptance) | Ad-hoc CLI flag parsers that mutate live user:/… |
| Settings shell, tooltips, confirm dialogs,… | `GodotSettingsShell` (GFramework.Godot) | Custom floating toast stacks, tooltip overlays,… |
| Pooled VFX/Sprite2D budgets, directional ki… | `CombatFeelCoordinator` (GFramework.Godot.Vfx) | Unbounded per-hit Instantiate() particle/Sprite… |
| Godot ENet multiplayer peer transport and U… | `GodotEnetPeerTransport<TEnvelope>` (GFramework.Godot… | Raw ENetMultiplayerPeer boilerplate or hand-rol… |
| Engine-free settings contracts, shutdown fl… | `LocalizationSettingsOptions` (GFramework.Game.Abstra… | Hardcoded locale fallback tables or ad-hoc UI s… |
| ... | Run `gft api search <query>` (+8 more) | - |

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
