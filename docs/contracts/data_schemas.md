# Data contract, v0.1

`data/schemas/*.json` holds the exact shapes. `CatalogLoader` checks every catalog against them on load.

| Catalog | What tests hold fixed |
|---|---|
| Items | 108, `001` to `108`: A 20, B 20, C 22, D 14, E 16, F 16. Every D item has a curse. Condition multipliers 0.45, 0.75, 1.00, 1.35 |
| Perks | 33: Sneak 6, Hoarder 6, Alchemist 6, Pry-Rat 4, Hobgoblin 5, Universal 6. One innate per goblin, and five equipped slots |
| Denizens | 10 |
| Goblins | 5 |
| Floor themes | 4, each covering three floors |
| Curses | `REQUIRE_UI_FLIP` and `HP_DRAIN` are separate effects. Barnaby 1.75, purified 1.40 |

## Differences from the design

- The design says an item has clink 0 exactly when it is a `PAD`. Here every `PAD` item has clink 0, but
  22 other items are silent too, such as the Yew Recurve Bow (007) and the Smoke Bomb (080).
- The design lets the Joust-Lance (017) sit at 0 or 180 degrees. Here it can't be turned at all. It takes
  the same 1 x 4 cells either way.
