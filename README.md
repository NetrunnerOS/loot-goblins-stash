# Loot Goblin's Stash

Reverse dungeon crawler / stealth-scavenger extraction RPG. This repository is the
implementation workspace for the v2.0 Game Design Document.

**Status:** M0.1 scaffold only. No gameplay code, catalogs, or Godot scenes yet.

## Requirements

- .NET SDK 8.0.4xx (C# 12)
- Godot 4.x .NET edition for the game host (added at M1.10)
- Git

## Build & test

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

## Layout

```text
src/LGS.Core/                  Pure simulation + math (no engine references)
tests/LGS.Architecture.Tests/  Boundary tests enforcing the Core isolation rule
data/tuning/balance.json       Global tuning constants, each with a GDD reference
game/                          Godot 4 .NET host (placeholder until M1.10)
docs/adr/                      Architecture decision records
.github/workflows/ci.yml       CI build + test
```

## Architecture rules

1. `LGS.Core` is engine-agnostic: no Godot, rendering, audio, or input references.
2. The Godot host (`game/`) depends on the core; the core never depends on it.
3. All gameplay numbers live in `data/tuning/balance.json` with a `gddRef`.
4. Catalogs (items, perks, denizens, variants) are generated and validated, never hand-typed.
5. Determinism is part of the contract: seeded RNG streams and replay hashes.

## Tuning registry convention

`balance.json` contains a flat `constants` map. Every entry has the shape
`{ "value": <number>, "gddRef": "<GDD section>" }`. Per-entity values (item weight,
clink, footprint, variant safe load) belong in their catalogs, not here.
