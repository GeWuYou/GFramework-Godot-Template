# AGENTS.md — `src/TemplateGame.Core/`

Layer rules for the pure C# domain, simulation, and content library (`src/TemplateGame.Core/TemplateGame.Core.csproj`). Read root [AGENTS.md](../../AGENTS.md) for global invariants.

## Architectural & AOT Invariants

- **Zero engine or DI coupling (`GF_Arch_001`, `GF_Arch_002`)**: Never reference `Godot.*`, `GFramework.Godot.*`, or `Microsoft.Extensions.DependencyInjection.*`. Keep every type runnable purely on .NET 10 without the Godot runtime.
- **Strict AOT & trim safety (`IsAotCompatible=true`)**: `GF_Reflect_001`, `IL2026`, `IL3050`, `IL2060`, `IL2070`, and `IL2075` are build errors. Use `System.Text.Json` source generation via `src/TemplateGame.Core/Content/TemplateGameJsonContext.cs`; never use reflection-based serialization or `dynamic`.
- **Determinism (`GF_Det_001`)**: Never call `DateTime.Now`, `System.Random`, `Guid.NewGuid`, or `Stopwatch` inside simulation code. Inject deterministic clocks, seeds, or state transitions explicitly.
- **Embedded content rules**: Keep static balance/rule JSON under `src/TemplateGame.Core/Content/Rules/balance.json` and load through `src/TemplateGame.Core/Content/GameCatalog.cs`.

## Size & Testing Rules

- Keep each `.cs` file `<= 500` physical lines (`GF_Size_001`) and each method `<= 80` lines / `<= 40` statements (`MA0051`). Partial types must stay `<= 1500` aggregate lines and `<= 8` files (`GF_Size_002`) without numbered splits (`GF_Size_003`).
- Cover every new rule, catalog schema, and simulation invariant with fast NUnit tests under `tests/TemplateGame.Core.Tests/` (`gft test`).
