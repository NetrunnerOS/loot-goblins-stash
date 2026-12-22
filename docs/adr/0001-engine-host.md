# ADR-0001: Godot 4 .NET as the game host

- **Status:** Accepted (R1 sign-off)
- **Date:** 2026-12-22

## Context

The project needs a 2.5D top-down isometric host with strong 2D tooling, a
cross-platform export path, and a C#-friendly workflow. The simulation and math
must stay independently unit-testable and engine-agnostic.

## Decision

Use **Godot 4.x .NET** as the presentation host. Gameplay rules live in pure C#
projects (`LGS.Core`, `LGS.ProcGen`, `LGS.HeroAI`, `LGS.StashRaid`, `LGS.Save`,
`LGS.Art`). The Godot project under `game/` contains only adapters: input,
rendering, audio, and scene wiring.

## Consequences

- `LGS.Core` has zero Godot references, enforced by `LGS.Architecture.Tests`.
- The simulation can run headless in CI and in the debug harness.
- If the host ever changes, only `game/` is replaced.
- Godot export templates and the .NET edition are required for packaging, but not
  for the core build/test loop.
