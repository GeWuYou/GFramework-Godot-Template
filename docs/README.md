# TemplateGame Documentation Index

This repository uses **progressive-disclosure documentation**: keep root instructions slim, place layer-specific rules beside the code they govern, and maintain human-authored design and workflow references under `docs/`.

## Start Here

| Document | Audience | Purpose |
| :--- | :--- | :--- |
| [README.md](../README.md) | All contributors | Quick start, prerequisites, project instantiation, and command cheat sheet |
| [AGENTS.md](../AGENTS.md) | AI agents & contributors | Global invariants, architecture overview, quality gate summary, and managed GFramework AI index |
| [design.md](design.md) | Designers & engineers | Game design single source of truth (pillars, core loop, progression, systems) |
| [development.md](development.md) | Engineers & CI maintainers | Local verification, `gft` quality gates, lockfile profiles, localization, and `.editorconfig` analyzers |

## Nested `AGENTS.md` Convention

Layer-specific engineering rules live in nested `AGENTS.md` files so contributors and agents only load rules relevant to the layer they are editing:

| Scope | File | Governs |
| :--- | :--- | :--- |
| Repository root | [AGENTS.md](../AGENTS.md) | Repo-wide invariants, verification commands, commit rules, and synced GFramework AI index (`<= 10 KB` total) |
| Pure C# core | [src/TemplateGame.Core/AGENTS.md](../src/TemplateGame.Core/AGENTS.md) | Zero-Godot isolation, determinism (`GF_Det_001`), AOT/trim safety, and content rule loading |
| Godot runtime & UI | [game/AGENTS.md](../game/AGENTS.md) | Godot host lifecycle, UI theme/chrome discipline, audio, save/settings, and `.po` localization |

### Authoring Rules

- Keep every active document under `docs/` reachable from `AGENTS.md`, `README.md`, or `docs/README.md` (`DOC005`).
- Prefer linking to authoritative config/code over duplicating constants; verify links, budgets, and parity with `gft check-docs`.
- If a document is retired into an archive directory (`docs/archive/<topic>.md`), add a read-only archive banner at the top.
