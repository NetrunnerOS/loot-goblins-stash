# Milestone / Turn Plan

Execution roadmap for Loot Goblin's Stash v2.0. Each turn is one OpenCode work
package: one module plus its tests, targeting a small diff (hand-authored code
≤ 400 LOC unless the work is generated data).

**Legend:** ✅ complete · ⏳ next · ☐ planned

## Milestone 0 — Contracts, data, and math

| Turn | Scope | Status |
|---|---|---|
| M0.1 | Repo scaffold, solution, CI, `balance.json` v0.1, architecture guard | ✅ |
| M0.2a | Item model + item JSON schema + polymorphic curse union | ✅ |
| M0.2b | Perk, denizen, goblin-variant, floor models + schemas | ✅ |
| M0.2c | Tuning loader + catalog loader + aggregated validation errors | ✅ |
| M0.3a | GDD → JSON converter (reads the `.docx` directly) | ✅ |
| M0.3b | Review Categories A–B | ✅ |
| M0.3c | Review Categories C–D + 14 structured curses | ✅ |
| M0.3d | Review Categories E–F | ✅ |
| M0.3e | Perks, denizens, goblin variants, floors | ✅ |
| Audit | Contract hardening from the M0.1/M0.2 audit (architecture guard, completeness, perk/variant validators, schema fixes) | ✅ |
| M0.4 | Load Ratio + Seam-Tear math | ✅ |
| M0.5 | Grid/Pad contact resolver + `R_noise` | ✅ |
| M0.6 | `V_net` + Heat `ΔH` | ✅ |
| M0.7 | Hero detection `dD/dt` | ✅ |
| M0.8 | Property sweep, coverage gate, contract freeze | ✅ |
| M0 exit | Exit review against the five exit criteria. Closed by Vinny on 2026-12-23 with the follow-ups listed in the review | ✅ |
| M0 follow-up | Compare every table and section heading with the full GDD, once Vinny shares it | ☐ |

## Milestone 1 — Headless / debug vertical slice

| Turn | Scope | Status |
|---|---|---|
| M1.1 | Grid inventory runtime (place/rotate/stack/lock) + CLI printer | ✅ |
| M1.2 | ProcGen stages 1–2: seed/budget + macro Hero Spine | ✅ |
| M1.3 | ProcGen stage 3: capillary sub-grid | ✅ |
| M1.4 | ProcGen stages 4–5: aftermath simulation + socket weighting | ✅ |
| M1.5 | ProcGen stage 6: extraction/broker placement + lair injection | ✅ |
| M1.5b | Goblin movement, stamina, stances, finding and opening hidden passages | ✅ |
| M1.6 | Hero squad model, detection meter, HFSM skeleton | ✅ |
| M1.7a | HFSM states 1–4 (Delve, Combat, Loot, Camp) | ✅ |
| M1.7b | HFSM states 5–8 (Investigate, Hunt, Panic, Extract) | ✅ |
| M1.7c | 15-minute Encounter Director + overtime. Then write and freeze the hero contract, `docs/contracts/hfsm_contracts.md` | ✅ |
| M1.8 | Extraction, valuation, Heat, save/load | ✅ |
| M1.9 | Headless simulation harness + deterministic replay hash | ✅ |
| M1.10 | Godot greybox debug slice ([how to play](../../game/README.md)) | ✅ |
| M1.7d | Monster behaviour, bribes and Barnaby's shop ([rules](../contracts/monsters.md)) | ✅ |
| M1.11a | All 14 curses work ([rules](../contracts/curses.md)) | ✅ |
| M1.11b | Usable items: food, drinks, bombs, traps and wraps, poison, and armour that takes time to pull off a body ([rules](../contracts/items.md)) | ✅ |
| M1.11c | XP, buying and wearing perks, and 20 perk effects ([rules](../contracts/perks.md)) | ✅ |

## Milestone 2 — Art swap + first raid / Hobgoblin unlock

| Turn | Scope | Status |
|---|---|---|
| M2.1 | Art manifest, registry, validator, placeholder atlas | ✅ |
| Effects | Effect and status overlays for items, characters and overhead markers. The game shows only a few of the overhead markers so far ([rules](../../game/assets/runtime/effects-01/README.md)) | ✅ |
| M2.2a | UI 9-slice art swap: panels, buttons, bars, belt and the sack ([how they are made](../../tools/ui-maker/README.md)) | ✅ |
| M2.2a+ | Fewer words on the screens, and tips that show once, the first time something comes up ([how to add one](../../game/README.md#words-and-tips)) | ✅ |
| M2.2b | 108 item icon swap. Batches 01 and 02 (36 icons) are finished and show in the game | ☐ |
| M2.3a | Floors 1–3 tileset swap (Sunken Cistern) ([how they are made](../../tools/tile-maker/README.md)) | ✅ |
| M2.3b | Floors 4–6 tileset swap (Clockwork Reliquary) | ✅ |
| M2.3c | Sneak animation set ([how it is made](../../tools/goblin-maker/README.md)) and the art contract ([rules](../contracts/art_manifest_contract.md)) | ✅ |
| M2.4 | Stash Raid simulation: 3 zones, traps, morale/greed. Then write and freeze the raid contract, `docs/contracts/raid_contracts.md` | ✅ |
| M2.5 | Raid debug play + four upgrade tiers ([rules](../contracts/raid_contracts.md)) | ✅ |
| M2.6 | Hobgoblin rules: vents, stance, bribe, combat hand, parry/sap ([rules](../contracts/hobgoblin.md)). His four perks wait until Vinny has played with him | ✅ |
| M2.7 | Unlock persistence + save migration ([rules](../contracts/unlocks.md)) | ✅ |
| M2.8 | Art batch 3: denizens, F3/F4, Hobgoblin animations ([how they are made](../../tools/monster-maker/README.md)) | ✅ |
| M2.9 | End-to-end acceptance + performance capture | ☐ |

## Current position

M0.4 to M0.8 are complete: load, seam tears, noise, loot value, Heat and hero
detection are in `LGS.Core.Rules`. The public API and tuning keys are frozen by
`ContractFreezeTests`; tuning values can still change. M1.1 adds the
sack itself (`Sack`) and a command that packs and prints one (`src/LGS.Cli`). M1.2
adds `LGS.ProcGen`: a fresh seed gives each run its own main route, and the same seed
replays it. M1.3 adds vents, culverts and hidden dens that only goblins can
use, and an 8% chance per floor of one hidden passage. One hidden passage in 100 leads to a
super secret room with a boon. Monsters in
hidden passages still need rules. There are 12 floors: each of
the four themes covers three floors in a row. A run covers
three floors and loot is banked at home after it. The player can also leave for home early,
and can never go back into a floor they have left.
Side rooms, loops and
odd-shaped rooms were added after M1.3. M1.4 fills a whole run at a time (`RunGenerator`): fight rooms
get bodies, broken gear and scorch marks, each kind of room has its own loot, and about half of the gold suits
the theme. Only Floors 3, 6, 9 and 12 have a vault. On the others the main route ends in an ordinary hall, and
side rooms hold about twice as much as main rooms.
M1.6 adds `LGS.HeroAI`, built ahead of M1.5: a squad of four walks the main route, and each
hero has their own suspicion, investigates, hunts, shouts, and rejoins the line. From 50 Heat, heroes gain a
level and the vault holds more. M1.7a to M1.7c add the rest of the heroes: fights, loot, rests, panic, hits, getting
caught, the shiv, and the floor clock. `FloorPlay` runs a whole floor. M1.7d adds monsters that chase the goblin, bribes,
and Barnaby's shop.
M1.5 adds `RunFloor.Population`: a dumbwaiter home on every floor, stairs down in the last room of floors
without a vault, one lair at most per floor, Barnaby once per run before the vault floor, and one or two groups of
ordinary monsters. On vault floors the dumbwaiter is past the camp and at least three rooms from the entrance.
It only says where things are. M1.5b adds `LGS.Goblins`: `GoblinOnFloor` moves the player's goblin through rooms,
vents and culverts, uses up its stamina, picks loot up, opens the hidden passage, and leaves the floor.
M1.9 adds `LGS.Headless`: `HeadlessRun` plays a whole run with no screen and records every action, `Replay` plays it
again and compares a fingerprint of the whole game every 10 s, and `AutoPlayer` is a simple player for trying out runs.
It knows the whole floor, so its results compare versions of the game and do not measure how hard it is.
`FloorCheck` looks for floors that cannot be finished. What was measured so far is in
[Milestone 1 measurements](../balance/m1-measurements.md).
M1.10 adds the Godot game in `game/`. `RunScreen` turns keys into actions for `HeadlessRun.Do` and records every run.
`GoblinSight` works out what the player may see.
After Vinny's first playtest on 2026-12-23 everyone moves 33% faster (`movement.walkMetresPerSecond`). `HeadlessRun` takes
30 steps a second instead of 10, goblins keep their speed along walls and slip into openings beside them, and `Walker`
draws bodies that step and lean.
M1.11 makes curses, perks and [items](../contracts/items.md) work. Of the treasures and gifts, 20 do something, and 12 wait for
later turns. Two of those now work in the Hobgoblin's hands.
M2.4 adds `LGS.StashRaid`: `RaidPlay` runs a raid on the goblin's burrow, with traps, morale and three endings. `Campaign` starts and
ends it, and `RaidDefender` in `LGS.Headless` is a test player for it.
M2.7 makes players [earn the Pry-Rat and the Hobgoblin](../contracts/unlocks.md), converts older saves, and adds a way to start over.
M2.5 puts raids on the screen: `RaidSetupScreen` to prepare, `RaidScreen` to defend, and practice raids that change nothing. Cogs build
four upgrades of the burrow. Trips wait while a raid is due.
M2.6 gives the Hobgoblin [two moves and two hands](../contracts/hobgoblin.md), for trips and raids: `HobgoblinMoves` for the knock-out and the parry, and
places for a weapon and a shield in `Sack`. His perks 30 to 33 wait until Vinny has played with him.
The roguelite rules, which Vinny approved on 2026-12-24, come in four turns. The first adds [tricks](../contracts/tricks.md) to pick at every
staircase, a hot streak, XP for depth and vault gold on top of the floor's. The second and third add [two ways down](../contracts/ways.md):
eight hero squads, ten moods of a floor, and six prizes for the dangerous way. The fourth adds eight tricks that the player has to
[earn](../contracts/tricks.md#earning-a-trick), and the Trick Book at home.
Milestone 0 is closed.
Its follow-ups are below.

## Milestone 0 exit review (2026-12-23)

Vinny's five criteria. Vinny closed Milestone 0 with the remaining work moved to later turns. The design
document (GDD) is not in this repo. [Vinny's summary of it](../design/design-summary.md) is the source for the vectors and the register.

| Criterion | Result |
|---|---|
| **Catalog and math tests:** all GDD tables as automated tests, including the §2.7 golden vectors, and at least 95% branch coverage on the math modules | **Met for the vectors and coverage.** All 18 golden vectors are tests. Four of them (seam tear, Heat) expect the game's value, by Vinny's decision, see [math contract](../contracts/math_contracts.md). **Follow-up:** the other GDD tables can't be compared until Vinny shares the GDD. CI fails below 95% branch coverage. |
| **Engine-agnostic core:** no engine, rendering, audio or input references in `LGS.Core` | **Met.** Enforced by `LGS.Architecture.Tests`. |
| **Ambiguity sign-off:** at least D1–D5, D13 and D18 | **Met.** Vinny signed off all 18 on 2026-12-23, as the game works today. See the [register](ambiguity-register.md). |
| **Frozen contracts:** `docs/contracts/*` frozen at v0.1, with golden random seeds passing | **Met for what is built.** Public API, tuning keys, golden seeds and golden runs are locked by tests. The data, math and dungeon contracts are frozen at v0.1. **Follow-up:** the hero contract came with M1.7c and raids with M2.4. Art comes with M2.3c. |
| **Tuning traceability:** every constant in `balance.json` has a `gddRef`, verified by gdd-anchor-check | **Met as far as the repo can show.** `GddAnchorCheckTests` checks all 360 against `docs/contracts/gdd-anchors.txt`. 242 are marked as proposals. **Follow-up:** compare the anchor list with the GDD. |

## What the dungeon layouts need from later turns

Every floor has a main route, 1 to 3 side rooms, 1 or 2 loops, and rooms that can be
rectangular, L-shaped, round, collapsed or pillared. A vault, on Floors 3, 6, 9 and 12, has a single corridor.

| Turn | What it has to handle |
|---|---|
| M1.7d | An overloaded sack now tears while the goblin moves: `GoblinOnFloor.Step` returns the crash for `HeroSquad.Hear`, and `Run` keeps the wear. 1 or 2 items at the sack's edge fall at the goblin's feet, and `GoblinOnFloor.MendSack` uses up a Sinew-and-Needle Kit. Every run starts with a mended sack. Barnaby mends the sack fully for 1 GP per 1% of wear. |
| M1.10 | Done: it plays through `HeadlessRun.Do`, so that every run in the debug slice can be recorded and replayed. It gives `FloorPlay.Step` the player's input, and calls its `Stab`, `Bribe` and `CallDumbwaiter`. See the [hero contract](../contracts/hfsm_contracts.md). |
| M1.11 | The perk for barging through cracked walls is only data. The acid's data says 1.5 s; the approved rule is 2 s. |
| M1.7d | Done: see [monsters, bribes and the shop](../contracts/monsters.md). No generated loot has a hidden bonus yet, so Barnaby has nothing to reveal. |
| M2.3, M2.8 | Done for all four themes: walls with corners and ends, pillars, vent grates, water, rafters, stairs, cracked walls and bolted doors, on the 64 x 32 grid. There is no rubble: a collapsed room only has less floor. Walls are tall, but low where a tall one would hide floor that the player knows. |

## Going home, the stash and saving (M1.8)

`GoblinOnFloor` calls it when the goblin picks up loot or leaves. `Campaign` is the whole game: the
stash, Heat, unlocked themes and the current `Run`. `LGS.Save` writes it to disk.

- A run is the three floors of one theme. Going home from the first or second floor ends it early with
  the loot. Going home from the third finishes the theme and unlocks the next. There is no way back up.
- Loot goes on the stash shelves as items, with no size limit yet, and is taxed when sold. Coins
  are taxed on arrival and go into the purse.
- Heat rises on arrival by the after-tax value, plus royal items, plus being spotted once per run.
- Being caught, or running out of health, loses the sack but not the secret pocket. Then only the
  pocket's contents add Heat.
- A goblin can pack stash items for a run. They take up sack space, are lost like any other loot, and
  add no Heat when they come home again.
- Health carries over between floors and is full at the start of each run.
- Every change is saved at once. Loading puts the goblin at the floor's entrance, or
  where it was if heroes were hunting it; taken loot stays
  taken and dropped items stay on their tiles.

| Turn | What it has to connect |
|---|---|
| All | Rebuild a loaded run with `RunGenerator.Generate(theme, Run.Seed, Run.StartHeat)`, leave out the ids in `Run.Taken` and add `Run.Dropped`. |
| M1.11 | Six perks wait for things that are not in the game, see [perks](../contracts/perks.md). Take them out of `PerkIds.Later` when they work. The Royal curse's extra Heat is not counted yet. |

## Agreed rules for M1.7

Built in M1.7a to M1.7c. Numbers and details are in the [hero contract](../contracts/hfsm_contracts.md).

1. **Fight:** heroes stop for about 30 seconds to fight monsters on their route. They get hurt, and notice a goblin half as fast.
2. **Loot:** they take the best item in each main room they pass.
3. **Camp:** if anyone is below 60% health, they rest for a minute at the camp. The Cleric heals everyone and one hero keeps watch.
4. **Panic and leave:** when two heroes have fallen, the rest drop their loot and run. A fallen hero's loot stays with the body. Otherwise they leave at the end of the route.
5. **Hits:** a hunting hero in reach hits every 2 seconds, for 30 (Vanguard), 25 (Mage, from up to 6 m), 20 (Rogue) or 15 (Cleric), and 15% harder per level.
6. **Caught:** the goblin's health reaches 0, whatever the cause.
7. **Timer:** 5 minutes per floor, with a fresh clock and squad on each. At 5 minutes a second squad, one level higher, searches every room. From 8 minutes, heroes always know where the goblin is.
8. **Shiv:** the four small goblins' only attack, meant for getting away and not for winning fights. It does 8 damage to an adjacent hero, once every 1.5 seconds, and 16 to a hero who has not noticed the goblin. It staggers a Rogue, Mage or Cleric for 1 second, at most once every 10 seconds per hero, and never a Vanguard. The hero hunts at once, others within 8 m hear it, and it counts as being spotted. A small goblin should lose a straight fight with any healthy hero.
