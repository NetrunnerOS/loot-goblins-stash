# Loot Goblin's Stash

Reverse dungeon crawler / stealth-scavenger extraction RPG. This repository is the
implementation workspace for the v2.0 Game Design Document.

**Status:** The first playable version is in, see [game/README.md](game/README.md). Milestone 0, M1.1 to M1.10, M2.1 and M2.7 are
complete: data catalogs, game math, the sack, random dungeons with goblin tunnels, loot, monsters and ways out, hero
squads, goblin movement, chases and the floor clock, bribes and a shop, going home with loot, goblins to
unlock, whole runs played and replayed without a screen, and the art tools. The first item icons and the effect overlays are in. See
[docs/plan/milestone-turns.md](docs/plan/milestone-turns.md) for the execution roadmap.

## Requirements

- .NET SDK 10.0.100 or later 10.0.x (C# 14)
- Godot 4.8 or later, .NET edition, to play the game, see [game/README.md](game/README.md)
- Git

## Build & test

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

Pack a sack and print it (run it with no arguments for the format):

```powershell
dotnet run --project src/LGS.Cli -- SNEAK 001@0,0 041x150@1,0 071@2,0r90 pocket:046@0,0
dotnet run --project src/LGS.Cli -- dungeon 1
dotnet run --project src/LGS.Cli -- squad 1
```

Let the computer play whole runs, replay a recorded one, or look for dungeons that cannot be finished:

```powershell
dotnet run --project src/LGS.Cli -c Release -- play sneak 1 42 my.replay
dotnet run --project src/LGS.Cli -c Release -- replay my.replay
dotnet run --project src/LGS.Cli -c Release -- play hoarder 2 x20
dotnet run --project src/LGS.Cli -c Release -- check 1000
dotnet run --project src/LGS.Cli -c Release -- raid 1 x100 u4
```

Play a saved game by typed steps (run `game` with no arguments for the list):

```powershell
dotnet run --project src/LGS.Cli -- game my.save start:SNEAK:1 take:046@0,0 down home sell
```

## Layout

```text
src/LGS.Core/                  Pure simulation + math (no engine references)
src/LGS.ProcGen/               Dungeon generation (depends only on LGS.Core)
src/LGS.Art/                   Art checks, atlas packing and the picture registry
src/LGS.HeroAI/                Hero squads: sight, suspicion, chases, fights and looting (Core and ProcGen only)
src/LGS.Goblins/               The player's goblin: movement, stamina, tunnels, loot and exits
src/LGS.StashRaid/             Raids on the goblin's burrow: traps, morale, and preparing for them
src/LGS.Headless/              Whole runs without a screen: recording, replays and dungeon checks
src/LGS.Save/                  Saved games on disk (depends only on LGS.Core)
src/LGS.Cli/                   Debug command line: a sack, a dungeon, a saved game, or whole runs
tests/LGS.Architecture.Tests/  Boundary tests enforcing the Core isolation rule
tests/LGS.Core.Tests/          Schema, loader, catalog and game math tests, and the frozen contracts
tests/LGS.*.Tests/             One test project for each of ProcGen, HeroAI, Goblins, StashRaid, Headless and Art
data/items|perks|denizens|     Generated catalogs (validated by LGS.Core)
     variants|floors/
data/heroes/                   Hero classes, written by hand
data/schemas/                  JSON Schemas for every catalog
data/tuning/balance.json       Global tuning constants, each with a GDD reference
manifests/art/                 Palette, art rules and the generated art manifest
tools/art-validate/            Checks finished art against the palette and size rules
tools/atlas-pack/              Packs art and placeholders into atlases
tools/icon-maker/              Turns painted pictures into item icons, with their prompts
tools/ui-maker/                Draws the frames, buttons and bars
tools/tile-maker/              Paints the floors, walls and room props
tools/goblin-maker/            Makes the goblin's animations
tools/monster-maker/           Makes the monsters' and the Hobgoblin's animations
tools/gdd-import/              GDD → JSON converter and review overrides
game/                          The game itself, in Godot. See game/README.md
docs/design/                   Design summary, art bible and art spec
docs/plan/                     Roadmap, Milestone 0 exit review and ambiguity register
docs/contracts/                Frozen rules, formulas and golden files
docs/balance/                  Balance measurements behind the current numbers
docs/adr/                      Architecture decision records
.github/workflows/ci.yml       CI build + test
```

## Adding art

The item icons are made with [tools/icon-maker](tools/icon-maker/README.md), the frames, buttons and bars with
[tools/ui-maker](tools/ui-maker/README.md), the cards at the stairs with
[tools/card-maker](tools/card-maker/README.md), the floors and walls with
[tools/tile-maker](tools/tile-maker/README.md), the goblin with
[tools/goblin-maker](tools/goblin-maker/README.md), and the monsters and the Hobgoblin with
[tools/monster-maker](tools/monster-maker/README.md). What the game expects from pictures is in the
[art contract](docs/contracts/art_manifest_contract.md).

Put finished pictures in `game/assets/runtime/<batch>/`, named like
`item/icon/001__rusted-squires-shortsword@1x.png`, then run:

```powershell
dotnet run --project tools/art-validate
dotnet run --project tools/atlas-pack
```

Commit the changed atlases and `manifests/art/art_manifest.json` with the pictures; a test
fails when they are out of date. Never edit those files by hand. If two branches both changed
them, run `atlas-pack` again after merging.

- Items without a picture get a numbered block. The game asks `ArtRegistry` for a key such as
  `item.icon.001`, so new art needs no code change.
- `art-validate --profile SWAP_FINAL` is the release check: colour, outline, margin and
  see-through problems fail instead of warning.
- `art-validate --fix --batch <batch>` turns raw art in `game/assets/source/<batch>/`, already at
  its final size, into finished art: palette colours and a 2 px outline. It never replaces a
  finished picture unless `--overwrite` is given.
- `slice` in `art-classes.json` makes a picture a frame that fits any size: the pixels at the left, top, right and
  bottom that never repeat.
- Sizes, pivots and tolerances live in `manifests/art/art-classes.json` and `palette.json`.
  A `*` in a prefix stands for one part of a key, such as the theme in `env.*.wall.`.

## Architecture rules

1. `LGS.Core` is engine-agnostic: no Godot, rendering, audio, or input references.
2. The Godot host (`game/`) depends on the core; the core never depends on it.
3. All gameplay numbers live in `data/tuning/balance.json` with a `gddRef`.
4. Catalogs are generated by `tools/gdd-import` and validated, never hand-typed. The exception is
   `data/heroes`, because the design document has no hero classes.
5. Determinism is part of the contract: seeded RNG streams and replay hashes.

## Tuning registry convention

`balance.json` contains a flat `constants` map. Every entry has the shape
`{ "value": <number>, "gddRef": "<GDD section>" }`. Per-entity values (item weight,
clink, footprint, variant safe load) belong in their catalogs, not here.
