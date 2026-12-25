# Dungeon contract, v0.1

What `LGS.ProcGen` promises to the rest of the game. The numbers are in `data/tuning/balance.json`
(`procgen.*`, `aftermath.*`, `loot.*`, `monsters.*`) and `data/floors/floors.json`, and may still change.

## Same seed, same run

`RunGenerator.Generate(theme, seed, heat)` always returns the same three floors for the same input. A saved run
keeps only its seed, starting Heat and changes, so it is rebuilt this way on loading. `GoldenRunTests` checks whole
runs against `golden-runs.txt`. **A change to the generator, its numbers or the item list usually breaks that test,
and also changes the dungeon in any saved run.** If that is intended, run the tests once with
`LGS_UPDATE_CONTRACTS=1`, commit the file, and say so in the commit.

From the second trip on, players [choose the way](ways.md) into each floor. `Generate(theme, seed, heat, ways)` makes the floors down to
the last way given, and the usual way gives the same floor as before. The table describes a calm floor. Moods change dens, gold, monsters and
the dumbwaiter, and never the main route.

## What every floor guarantees

| Subject | Promise |
|---|---|
| Size | 1 tile is 2 m. No two rooms touch, and nothing leaves the map |
| Rooms | In walking order from the entrance, then side rooms, then dens. A `RoomIndex` counts in that order. A secret room comes last |
| Main route | 5 to 7, 6 to 8, 7 to 9 or 8 to 10 rooms by theme, joined by corridors two tiles wide. One camp, and at least one fight |
| Off the route | 1 to 3 side rooms, plus one for a lair unless the lair guards the vault. 1 or 2 loops |
| Vault | On Floors 3, 6, 9 and 12 only. It is the last room and has one corridor |
| Dens and tunnels | 2 to 4 dens, reached only by tunnels. Vents are one tile wide, culverts two |
| Who fits | Every main room can be reached by every goblin. Small goblins reach every den, the Hobgoblin never all of them |
| Hidden passage | On about 8% of floors. 1% of those lead to a secret room, which nothing else reaches |
| Way home | One per floor, at least two rooms from the entrance and never in the last room. On vault floors it is past the camp and at least three rooms away |
| Way down | In the last room, on every floor without a vault |
| Lairs | At most one per floor, and each at most once per run, with its owner inside |
| Barnaby | Once per run, on the first or second floor |
| Loot | No room goes over its budget. Secret rooms and the vault come on top of the floor's gold. A vault holds about 30% as much as the rest of its floor, and more with Heat |
| Placement | Loot, mess, monsters and exits never share a tile |

The tests in `LGS.ProcGen.Tests` check these promises. Most use 1,000 seeds for each of the 12 floors.

## Where the design differs

The game wins, by Vinny's decision on 2026-12-23. The design column comes from Vinny's summary.

| Subject | Design | Game |
|---|---|---|
| Floors | 4, with 1,200 to 6,500 gold | 12 in four themes, with 532 to 2,882 gold each |
| Main route | 12 to 16 rooms, corridors at least 3 tiles wide | 5 to 10 rooms, corridors 2 tiles wide |
| Ways out | 3 exits, at least 45% of the way in | One way home, and stairs down where there is no vault |
| Earlier fights | Simulated over the 180 seconds before the run | Bodies, broken gear and scorch marks placed in fight rooms |
| Better loot | 35% more rare and cursed items in hidden rooms, lairs and elite rooms | Vaults and storerooms lean to dearer items. Dens hold small treasures and cursed items |
