# Math contract, v0.1

The formulas in `LGS.Core.Rules`. Every constant is in `data/tuning/balance.json`. The design column comes from
Vinny's summary of the design document. On 2026-12-23 Vinny decided that the game wins where the two differ, and the
design guides what isn't built yet. `GoldenVectorTests` checks all 18 golden vectors.

| Rule | Game today | Design, where it differs |
|---|---|---|
| Load | `L = carried / safe load`, with hard tier limits at 0.50, 1.00, 1.35 and 1.60. Heavy: speed `100 - 80 * (L - 1)` %, base noise `4.5 + 12.8 * (L - 1)` m | Same formulas. Safe loads differ, see below |
| Seam tear | `clamp(2.4 * (L - T) * (1 + (1 - dur)) + sharp, 0.05, 0.85)`, and 0 at or below `T` | Wear is added: `2.4 * (L - T) + (1 - dur) + sharp`, and it applies at `L = T` too |
| Noise | `(base + variant bonus + 0.30 * clink + 0.65 * contacts) * stance` | Stance scales only `base + variant bonus`. Clink and contacts are added in full, even standing still |
| Contacts | One per pair of hard items (clink 2 or more) that touch | One per shared cell edge |
| Value | Sum of `base * units * condition * affix`, then tax, then rounded down once | Rounded down per item, then summed. The secret pocket is not taxed |
| Heat | `net / 100 + 12 * royal + 15 if spotted`, kept in 0 to 100 | `floor(value / 250) + 12 * royal + 15 * spotted escapes` |
| Detection | `500 * angle * light * visibility * level / max(d, 0.5)^2 - 12` per second | No scale of 500 and no hero level. The 12 per second drain applies only out of sight |

## Golden vectors that follow the game

| Vector | Design | Game | Why |
|---|---|---|---|
| Seam tear, L 1.40, durability 0.80 | 0.32 | 0.144 | Wear multiplies the chance instead of adding to it |
| Seam tear, L 1.35, durability 0 | 0.85 | 0 | A sack at the limit never tears |
| Heat, 1,200 gold, 1 royal, no escape | 16 | 24 | 100 gold per Heat instead of 250, so greed matters more |
| Heat, 6,500 gold, 3 royal, 1 escape | 77 | 100 (the cap) | Same |

The three detection vectors agree once the game's scale of 500 is divided out.

## Safe loads

| Goblin | Design | Game |
|---|---|---|
| Sneak | 18 kg | 9 kg |
| Hoarder | 38 kg | 18 kg |
| Alchemist | 22 kg | 10 kg |
| Pry-Rat | 24 kg | 11 kg |
| Hobgoblin | 32 kg | 15 kg |
