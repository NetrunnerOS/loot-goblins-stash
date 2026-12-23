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
| M0 exit | Exit review against the five exit criteria | ⏳ |

## Milestone 1 — Headless / debug vertical slice

| Turn | Scope | Status |
|---|---|---|
| M1.1 | Grid inventory runtime (place/rotate/stack/lock) + CLI printer | ✅ |
| M1.2 | ProcGen stages 1–2: seed/budget + macro Hero Spine | ✅ |
| M1.3 | ProcGen stage 3: capillary sub-grid | ✅ |
| M1.4 | ProcGen stages 4–5: aftermath simulation + socket weighting | ✅ |
| M1.5 | ProcGen stage 6: extraction/broker placement + lair injection | ✅ |
| M1.5b | *Proposed:* goblin movement, stances, finding and opening hidden passages | ☐ |
| M1.6 | Hero squad model, detection meter, HFSM skeleton | ✅ |
| M1.7a | HFSM states 1–4 (Delve, Combat, Loot, Camp) | ☐ |
| M1.7b | HFSM states 5–8 (Investigate, Hunt, Panic, Extract) | ☐ |
| M1.7c | 15-minute Encounter Director + overtime | ☐ |
| M1.8 | Extraction, valuation, Heat, save/load | ✅ |
| M1.9 | Headless simulation harness + deterministic replay hash | ☐ |
| M1.10 | Godot greybox debug slice | ☐ |
| M1.7d | *Proposed:* monster behaviour, bribes and Barnaby's shop | ☐ |
| M1.11 | *Proposed:* remaining perk, curse and special item effects | ☐ |

## Milestone 2 — Art swap + first raid / Hobgoblin unlock

| Turn | Scope | Status |
|---|---|---|
| M2.1 | Art manifest, registry, validator, placeholder atlas | ✅ |
| M2.2a | UI 9-slice art swap | ☐ |
| M2.2b | 108 item icon swap | ☐ |
| M2.3a | Floors 1–3 tileset swap (Sunken Cistern) | ☐ |
| M2.3b | Floors 4–6 tileset swap (Clockwork Reliquary) | ☐ |
| M2.3c | Sneak animation set | ☐ |
| M2.4 | Stash Raid simulation: 3 zones, traps, morale/greed | ☐ |
| M2.5 | Raid debug play + four upgrade tiers | ☐ |
| M2.6 | Hobgoblin rules: vents, stance, bribe, combat hand, parry/sap | ☐ |
| M2.7 | Unlock persistence + save migration | ☐ |
| M2.8 | Art batch 3: denizens, F3/F4, Hobgoblin animations | ☐ |
| M2.9 | End-to-end acceptance + performance capture | ☐ |

## Current position

M0.4 to M0.8 are complete: load, seam tears, noise, loot value, Heat and hero
detection are in `LGS.Core.Rules`. The public API and tuning keys are frozen by
`ContractFreezeTests`; tuning values can still change. M1.1 adds the
sack itself (`Sack`) and a command that packs and prints one (`src/LGS.Cli`). M1.2
adds `LGS.ProcGen`: a fresh seed gives each run its own main route, and the same seed
replays it. M1.3 adds vents, culverts and hidden dens that only goblins can
use, and an 8% chance per floor of one hidden passage. One hidden passage in 100 leads to a
super secret room with a boon. Opening hidden passages, and the
monsters in them, still need rules in M1.5b. There are 12 floors: each of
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
level and the vault holds more. Fights, camping, damage and catching a goblin still need M1.7.
M1.5 adds `RunFloor.Population`: a dumbwaiter home on every floor, stairs down in the last room of floors
without a vault, one lair at most per floor, Barnaby once per run before the vault floor, and one or two groups of
ordinary monsters. On vault floors the dumbwaiter is past the camp and at least three rooms from the entrance.
It only says where things are.
The next turns are **M1.5b** (proposed) and **M1.7a**. The M0 exit review is still open:
see below.

## Milestone 0 exit review (2026-12-23)

Vinny's five criteria. Milestone 0 closes when every row is met. The design document (GDD) and its
ambiguity register are not in this repo.

| Criterion | Result |
|---|---|
| **Catalog and math tests:** all GDD tables as automated tests, including the §2.7 golden vectors, and at least 95% branch coverage on the math modules | **Open.** Coverage is met: 97.8% of branches in `LGS.Core.Rules`, and CI fails below 95%. The §2.7 golden vectors are not in the repo, and the tables can't be compared with the GDD without it. |
| **Engine-agnostic core:** no engine, rendering, audio or input references in `LGS.Core` | **Met.** Enforced by `LGS.Architecture.Tests`. |
| **Ambiguity sign-off:** at least D1–D5, D13 and D18 | **Open.** The register is not in the repo. Only D10, D12 and D13 are mentioned, in `balance.json`. |
| **Frozen contracts:** `docs/contracts/*` frozen at v0.1, with golden random seeds passing | **Met for what exists:** the public API, tuning keys and golden seeds. Any other contract the GDD names is missing. |
| **Tuning traceability:** every constant in `balance.json` has a `gddRef`, verified by gdd-anchor-check | **Partly met.** All 139 have one, and loading fails without it or if it names no section from §1 to §11. 66 of them are marked "PROPOSED, not in the GDD yet". No tool named gdd-anchor-check exists, so nothing compares the references with the GDD itself. |

## What the dungeon layouts need from later turns

Every floor has a main route, 1 to 3 side rooms, 1 or 2 loops, and rooms that can be
rectangular, L-shaped, round, collapsed or pillared. A vault, on Floors 3, 6, 9 and 12, has a single corridor.

| Turn | What it has to handle |
|---|---|
| M1.5b | No existing turn covers the goblin moving about. **Decide:** how close a goblin must be to spot a hidden passage, and how long and how loud opening each kind is. Calling the dumbwaiter takes 8 s and rings a bell (perk data already shortens and muffles it). |
| M1.7a | A squad follows the main route, and `HeroSquad.Activity` never leaves `DELVE` yet. The Cleric's healing and the Vanguard's footing are only data so far. They only search side rooms when looking for the goblin. |
| M1.7b | Loops allow chases. Heroes chase and search already, but nothing happens when they reach the goblin. From Floor 7, the Rogue goes the other way around a loop to cut it off. |
| M1.7d | No existing turn covers monsters or trading. `Population` only gives each one a tile. **Decide:** how many are in a group, how far they roam, and whether they fight heroes who walk in. |
| M2.3 | Tiles need inner and outer wall corners, pillars, rubble, vent and culvert mouths, cracked walls and bolted doors, all on the 64 x 32 grid. |
| M2.3, M2.8 | Tilesets for Floors 7 to 9 and 10 to 12 are only listed in M2.8. |

## Going home, the stash and saving (M1.8)

Built ahead of M1.5, and nothing in a dungeon calls it yet. `Campaign` is the whole game: the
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
- Every change is saved at once. Loading puts the goblin at the floor's entrance; taken loot stays
  taken and dropped items stay on their tiles.

| Turn | What it has to connect |
|---|---|
| All | Rebuild a loaded run with `RunGenerator.Generate(theme, Run.Seed, Run.StartHeat)`, leave out the ids in `Run.Taken` and add `Run.Dropped`. |
| M1.5b | Using the dumbwaiter calls `Campaign.Leave(FloorExit.HOME)` and using the stairs calls `Leave(FloorExit.DOWN)`. |
| M1.7 | Call `Run.MarkSpotted`, `Campaign.Hurt` and `Campaign.GetCaught`. Heroes are not in the save yet, so quitting would shake off a chase; add their state to `RunState`. |
| M1.11 | Perks that change the tax pass a `TaxStatus`. The Royal curse's extra Heat is not counted yet. |
| M2.4 | Raids change the stash and Heat, and need methods on `Campaign`. |

## Agreed rules for M1.7

Approved, but not to be built until asked for.

1. **Fight:** heroes stop for about 30 seconds to fight monsters on their route. They get hurt, and notice a goblin half as fast.
2. **Loot:** they take the best item in each main room they pass.
3. **Camp:** if anyone is below 60% health, they rest for a minute at the camp. The Cleric heals everyone and one hero keeps watch.
4. **Panic and leave:** when two heroes have fallen, the rest drop their loot and run. A fallen hero's loot stays with the body. Otherwise they leave at the end of the route.
5. **Hits:** a hunting hero in reach hits every 2 seconds, for 30 (Vanguard), 25 (Mage, from up to 6 m), 20 (Rogue) or 15 (Cleric), and 15% harder per level.
6. **Caught:** the goblin's health reaches 0, whatever the cause.
7. **Timer:** 5 minutes per floor, with a fresh clock and squad on each. At 5 minutes a second squad, one level higher, searches every room. From 8 minutes, heroes always know where the goblin is.
