# Loot Goblin's Stash v2.0 — Strictly Grounded All-Milestones Context Pack

**Source scope:** Conversation context only (Architecture & Execution Specification v2.0, Plan Revision R1, and the Milestone 0 review screenshot).  
**No-assumption rule:** Every numeric constant, formula, rule, and file path below comes from the conversation context. Items absent from the conversation (such as actual on-disk contents of `E:\Claude`, actual `dotnet test` branch coverage output, or raw `Loot_Goblins_Stash_Complete_GDD-v2.docx` prose) are explicitly tagged `[ABSENT / UNVERIFIED ON DISK]`.

---

## 1. Milestone Exit Criteria & Definition of Done

### Milestone 0 — Schema + Math Tests (Foundation)
- All GDD tables encoded as tests.
- Zero engine references in `LGS.Core` (enforced by `LGS.Architecture.Tests`).
- Ambiguity register signed off (at least `D1`–`D5`, `D13`, `D18`).
- Contracts frozen (`docs/contracts/*` v0.1, ≥95% branch coverage on math modules, deterministic RNG golden seeds).
- Every constant in `data/tuning/balance.json` has a `gddRef` (`gdd-anchor-check`).
- `[ABSENT / UNVERIFIED ON DISK]` Review screenshot reported `LGS.Architecture.Tests` as passing and branch coverage as `97.8%` in `E:\Claude`, but reported golden vectors, the ambiguity register, and `docs/contracts` files as missing/open on disk.

### Milestone 1 — Headless / Debug Vertical Slice
- Full 15-minute run plays headlessly and in Godot greybox debug slice.
- Deterministic replay hashes match across runs.
- Save/load round-trips cleanly.
- Heat `H = 100` triggers a raid stub.
- ProcGen fuzzing finds no unsolvable floor across `10,000` seeds.

### Milestone 2 — Art Swap + First Raid / Hobgoblin Unlock
- Every art swap is manifest-only (no gameplay code changes).
- First Stash Raid unlocks the Hobgoblin permanently.
- All `108` items (`#001`–`#108`), `33` perks (`#01`–`#33`), `10` denizens, and `5` variants load and render.
- No unresolved `DECIDE` blocks a milestone gate.

### Definition of Done (Per Work Package)
- Compiles; tests added and green.
- No `TODO` without a tracked issue.
- Every constant has a `gddRef`.
- Determinism seeds unchanged (or migration documented).
- `docs/contracts` updated; no engine types leaked into `LGS.Core`.

---

## 2. Ground Rules & Scope Anchors (§0)

- `A1`: GDD is source of truth; numeric constants live in `data/tuning/balance.json` with `gddRef`; no magic numbers in code.
- `A2`: Simulation core is engine-agnostic and pure; reference host is Godot 4.x .NET / C# 12; only `game/` adapter changes for other hosts.
- `A3`: Determinism via seeded, named RNG streams (`procgen`, `loot`, `hero-ai`, `curses`, `raid`); replays hash-verified.
- `A4`: Data-driven rules validated against JSON Schemas at boot and in CI.
- `A5`: `DECIDE` markers are GDD ambiguities with default resolutions pending sign-off.
- `A6`: 4 floors + specialist lairs, 10-entity ecosystem, 5 playable variants, 108 items (`#001`–`#108`), 33 perks (`#01`–`#33`), 6-stage Dual-Graph ProcGen, 3-zone Stash Raid, 8-state Hero HFSM.

---

## 3. Canonical Schemas & R1 Revisions (§1 & Revision R1)

### 3.1 Catalog Assertions
- Items: `108` total (`#001`–`#108`); categories `A=20`, `B=20`, `C=22`, `D=14`, `E=16`, `F=16`.
- `clink === 0` <=> `PAD` tag.
- Every `ROYAL` item has `royalHeat === 12`.
- Every Category D item has a `CurseDef`.
- Condition multipliers: `SHATTERED` `0.45`, `BATTLE_WORN` `0.75`, `INTACT` `1.00`, `MASTERWORK` `1.35`.
- Item rotation/pivot (R1 §5.2): canonical footprint at rotation `0`; pivot `[0.5, 0.5]`; icon canvas `48w × 48h` px `@1x`; `#017` Gilded Ceremonial Joust-Lance is canonical `1×4` vertical with `allowedRotations: [0, 180]`.

### 3.2 Perk Counts & 5-Slot Loadout Model (R1 §2 / D15)
| Tree | IDs | Total | Innate | Selectable |
|---|---|---|---|---|
| Sneak | `#01–#06` | 6 | `#01` | 5 |
| Hoarder | `#07–#12` | 6 | `#07` | 5 |
| Alchemist | `#13–#18` | 6 | `#13` | 5 |
| Pry-Rat | `#19–#22` | 4 | `#19` | 3 |
| Hobgoblin | `#29–#33` | 5 | `#29` | 4 |
| Universal | `#23–#28` | 6 | — | 6 |

- `PerkLoadout`: `variant`, `innatePerkId` (always active, no slot cost), `equippedPerkIds` (`<= 5`, no duplicates, never includes innate, tree in `{variant tree, Universal}`), `unlockedPerkIds`.

### 3.3 Curse Channels (R1 §3)
- `HP_TICK` removed.
- Separate channels per `(itemInstanceId, effectIndex, channel)`:
  - `REQUIRE_UI_FLIP` (`#068`: `everySeconds: 60`, `failDamage: 10`; flip resets only this channel).
  - `HP_DRAIN` (`#076`: `damage: 1`, `everySeconds: 15`; unaffected by UI flip).
  - Other `CurseEffect` kinds: `WEIGHT_GROWTH`, `NOISE_PULSE`, `HP_ON_GRID_MOVE`, `GRID_LOCK`, `VENT_LOCK`, `AUDIO_PARANOIA`, `GOLD_DRAIN`, `ROYAL_TAG`, `TORCH_SNUB`, `REVEAL_TO_FACTION`.
- Curse multipliers: `barnabyMultiplier = 1.75` (barter credit per R1 D10), `hexWeaverPurifiedMultiplier = 1.40`.

### 3.4 Goblin Variants (§5 & R1 D8)
| Variant | HP | Safe Load | Grid | Notes |
|---|---|---|---|---|
| Sneak | 100 | 18 kg | `5×4` (R1 D8) | Secret Pocket `2×1` |
| Hoarder | 115 | 38 kg | `7×6` | Secret Pocket `2×2` via perk `#11` |
| Alchemist | 100 | 22 kg | `6×4` (R1 D8) | 6 reagent slots |
| Pry-Rat | 100 | 24 kg | `6×4` (R1 D8) | `1.25×` stamina regen |
| Hobgoblin | 165 | 32 kg | `6×6` | Raid-unlocked; no 1-tile vents; `+1.5 m` noise bonus (R1 §1); crouch `0.70`; vis `0.75/1.35`; `0.65×` bribes |

### 3.5 Ten-Entity Roster (§1.4)
- Orc Bruisers, Skeleton Crews, Trapsmiths, Barnaby the Mimic, Crucible Ooze, Weeping Hex-Weaver, Skitter-Queen Vespera, Clockwork Tax-Custodian, Carrion Rooks, Sump-Warden Murk.

### 3.6 Ambiguity Register (`D1`–`D18`, R1 Defaults)
- `D1`: Hard load-tier steps; no interpolation.
- `D2` (R1): Hobgoblin `+1.5 m` applied once inside `acousticRadiusM` before `M_stance`; `baseFootstepRadiusM(L)` is pure/variant-independent.
- `D3`: `tearThresholdL` separate from load-tier `1.35` (`1.50` with perk `#09`).
- `D4`: `N_unpadded` counts per shared unit edge between distinct items; `PAD` neutralizes.
- `D5`: `sum(C_i)` sums carried sack + equipped combat-hand items; wrapped items contribute `0`.
- `D6`: `STILL` zeroes base term; static carried clink still applies.
- `D7`: Stack keeps base footprint/clink; weight = `base + (units - 1) * weightPerUnitKg`.
- `D8` (R1): Grids `5×4` (Sneak), `6×4` (Alchemist, Pry-Rat), `7×6` (Hoarder), `6×6` (Hobgoblin).
- `D9`: Default `INTACT` (`1.00` in practice).
- `D10` (R1): Barnaby payout is `barterCredit` separate from taxed `V_net` GP; appraised T1=`1.40`, T2=`2.10`, T3=`2.80`.
- `D11`: Per-item `floor`, then sum; Secret Pocket excluded from taxed total.
- `D12` (R1): Royal Tag counts for Heat on extraction; Sanctum Breach sets `H = 40`.
- `D13`: Clamp `d >= 0.5 m`, `D in [0, 100]`; HUNT exits to SUSPICIOUS after `D < 40` and 5 s quiet.
- `D14`: Explicit `S_stance` table values (`0.75 / 1.35`).
- `D15` (R1): 5 equipped slots; pool = non-innate variant tree + Universal.
- `D16`: Overtime runs indefinitely; Sweep-Wardens every 90 s after 15:00.
- `D17`: Hex-Weaver guaranteed F3 (rare F4); Silk-Vault F1–F3; Murk F1.
- `D18`: `#017` Joust-Lance is canonical `1×4` vertical, `allowedRotations: [0, 180]`.

---

## 4. Math Contracts & §2.7 Golden Vectors

- **Load (`LGS.Core/Math/LoadMath`):** `L = W_total / W_max`. Tiers: `<= 0.50` NIMBLE, `<= 1.00` STANDARD, `<= 1.35` HEAVY, `<= 1.60` SEAM_STRAIN, `> 1.60` PINNED. Speed: `105%`, `100%`, `100 - 80*(L-1)%`, `55%`, `20%`. Stamina drain: `0.85`, `1.00`, `1.60`, `2.40`, `4.00`. `R_base`: `3.0`, `4.5`, `4.5 + 12.8*(L-1)`, `12.0`, `14.0` m (pure, variant-independent).
- **Seam-Tear (`LGS.Core/Math/SeamTearMath`):** `P_tear = clamp(2.4 * (L - tearThresholdL) + (1.0 - S_dur) + sharpBorderPenalty, 0.05, 0.85)`. Failure: `S_dur = max(0, S_dur - 0.20)`, 1–2 border items spill (Gossamer Silk-Wrap immune), `15.0 m` crash.
- **Noise (`LGS.Core/Math/NoiseMath`):** `R_noise = ((R_base(L) + variant.baseNoiseBonusM) * M_stance) + 0.30 * sum(C_i) + 0.65 * N_unpadded`. `M_stance`: STILL `0.0`, CROUCH `0.45` (Hobgoblin `0.70`), WALK `1.00`, SPRINT `1.85`. Hearing: `R_noise >= d * M_occlusion` (`1.0` open, `1.8` door/wall).
- **Valuation (`LGS.Core/Math/ValuationMath`):** `V_net = floor(V_base * M_cond * M_affix * (1 - T_syndicate))`. Unidentified `0.65`, standard cursed fence `0.30`, Barnaby `1.75` (barter credit), Hex-Weaver purified `1.40`, appraised T1/T2/T3 `1.40/2.10/2.80`. Tax clamped `[0, 0.15]` (base `0.15`, perk `#26` `0.09`, `#058` `-0.05`, raid rebate `0` for 2 runs).
- **Heat (`LGS.Core/Math/HeatMath`):** `dH = floor(V_extracted / 250) + 12 * N_royal + 15 * N_spotted_escapes`, clamped `[0, 100]`. Raid outcomes: `TOTAL_REPEL -> 0`, `SUCCESSFUL_CON -> 15`, `SANCTUM_BREACH -> 40`.
- **Detection (`LGS.Core/Math/DetectionMath`):** `dD/dt = ((B_tile * S_stance) / max(d, 0.5)^2) * K_angle - R_decay` (`R_decay = 12/s` out of sight only). `B_tile`: `0.2` dark, `1.0` dim, `2.8` torchlit. `K_angle`: `1.2` center, `0.5` peripheral. Audio interrupt: `D = max(D, 45)` + waypoint.

| Module | Input | Expected |
|---|---|---|
| Load | 9 kg / 18 kg | `L = 0.5`, `NIMBLE` |
| Load | 18 kg / 18 kg | `L = 1.0`, `STANDARD` |
| Load | 24.3 kg / 18 kg | `L = 1.35`, `HEAVY`, speed `72%` |
| Load | 28.8 kg / 18 kg | `L = 1.6`, `SEAM_STRAIN` |
| Load | 28.9 kg / 18 kg | `PINNED` |
| Load | `L = 1.2` | Heavy speed `84%`, `R_base = 7.06 m` |
| Seam | `L = 1.40, S_dur = 0.80` | `P = 0.32` |
| Seam | `L = 1.50, S_dur = 1.00` | `P = 0.36` |
| Seam | `L = 1.60, S_dur = 1.00` | `P = 0.60` |
| Seam | `L = 1.35, S_dur = 0.00` | `P = 0.85` (clamped) |
| Noise | Sneak walk `L = 0.8`, `sum(C) = 6`, `N = 3` | `4.5 + 1.8 + 1.95 = 8.25 m` |
| Noise | Hobgoblin crouch `L = 0.8`, no items | `(4.5 + 1.5) * 0.70 = 4.20 m` |
| Value | 280 GP, Masterwork, appraised T2, tax 15% | `floor(674.73) = 674` |
| Heat | 1,200 GP, 1 Royal, 0 escapes | `4 + 12 = 16` |
| Heat | 6,500 GP, 3 Royal, 1 escape | `26 + 36 + 15 = 77` |
| Detect | torchlit, standing, 3 m, center | `0.373/s` |
| Detect | dim, crouched, 2 m, center | `0.120/s` |
| Detect | dark, Hobgoblin crouched, 1 m, center | `0.180/s` |

---

## 5. ProcGen, Hero HFSM, Stash Raid & Art Contracts (§3–§4)

- **ProcGen (6 stages):** Stage 1 Seed & Budget (`1,200` GP F1 -> `6,500` GP F4, `15%` Ooze); Stage 2 Macro Hero Spine (12–16 rooms, cyclic planar, min 3-tile corridor); Stage 3 Micro Capillary Sub-Grid (Delaunay, 1-tile & 2-tile routes); Stage 4 Aftermath (`t in [-180 s, 0]`); Stage 5 Inverse-Accessibility Socket Weighting (`+35%` T3/T4/Cursed on hidden/lair/elite); Stage 6 Extraction & Brokers (3 extractions at `>= 45%` graph distance).
- **Hero HFSM (8 states):** `DELVE_PATROL`, `SUSPICIOUS_INVESTIGATE`, `GOBLIN_HUNT`, `COMBAT_ENGAGED`, `LOOT_AFTERMATH`, `CAMP_RECOVERY`, `PANIC_FRACTURE`, `FLOOR_EXTRACT`.
- **Stash Raid (3 zones):** Mud-Chute killbox, False Vault decoy, True Hoard. 6 trap synergies (`Crispy Bootleg`, `Fool's Jackpot`, `Mimic Roulette`, `Rust & Ruin`, `Bottled Crucible Ooze Grate`, `Rook Nest Chandelier`). Upgrade tiers: `15/30/50/75` Cogs. Sanctum Breach steals `20–30%` loose gold unless lockboxed.
- **Art contract:** `1` floor tile = `2.0 m`, iso diamond `64×32` px (`sx = (gx - gy)*32`, `sy = (gx + gy)*16`). Atlas max `2048×2048`, power-of-two, `4 px` gutter, `2 px` bleed, no rotation. Palette profiles (`STRICT` `6/10`, `STANDARD` `10/16`, `PAINTERLY` `14/22` CIEDE2000 p95/max ΔE; no `#000000`/`#FFFFFF`). `DEV` allows `--fix` quantization + 2 px `#16141A` rim ink; `SWAP_FINAL` hard-fails.

---

## 6. Repo Path Checklist `[ABSENT / UNVERIFIED ON DISK]`

- `docs/gdd/Loot_Goblins_Stash_Complete_GDD-v2.md`
- `docs/contracts/data_schemas.md`, `math_contracts.md`, `procgen_contracts.md`, `hfsm_contracts.md`, `raid_contracts.md`, `art_manifest_contract.md`
- `data/tuning/balance.json`, `data/items/items.json`, `data/perks/perks.json`, `data/denizens/denizens.json`, `data/variants/goblins.json`, `data/floors/floors.json`, `data/raid/traps.json`, `data/raid/upgrades.json`
- `manifests/art/palette.json`, `manifests/art/art_manifest.json`, `manifests/art/atlas_rules.json`, `manifests/swaps/batch-01..03`
- `tests/LGS.Core.Tests/`, `tests/LGS.ProcGen.Tests/`, `tests/LGS.HeroAI.Tests/`, `tests/LGS.StashRaid.Tests/`, `tests/LGS.Save.Tests/`, `tests/LGS.Architecture.Tests/`