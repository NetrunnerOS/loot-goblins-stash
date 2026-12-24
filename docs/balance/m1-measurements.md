# Milestone 1 balance measurements

What simulated goblins and heroes did with the numbers in `data/tuning/balance.json` on 2026-12-23 (UTC). The goblins are
simple test players, so use the results to compare versions of the game, not to judge how hard it is for a person.
Any change to rules, numbers or dungeons makes them out of date.

Since Vinny's first playtest everyone moves 33% faster: a goblin walks 4 m a second instead of 3, and heroes and monsters
speed up with it. Everything here was measured at the new speed, unless it says otherwise.

The sets without a command came from one-off scripts that are not in this repo.

## How long heroes stay on a floor

100 floors each, without a goblin's interference. The second squad comes at 300 s, and the first
one had left before then on every floor tested. At the old speed they stayed 11 to 18% longer.

| Floor | Median | 10% to 90% | Longest | Share of the gold taken | A hero falls | The squad panics | The squad rests |
|---|---|---|---|---|---|---|---|
| 1 | 146 s | 62 to 195 s | 203 s | 26% | 14% | 1% | 68% |
| 2 | 147 s | 61 to 180 s | 198 s | 27% | 8% | 0% | 75% |
| 3 | 139 s | 57 to 186 s | 200 s | 35% | 19% | 5% | 69% |
| 4 | 155 s | 75 to 207 s | 225 s | 27% | 15% | 1% | 66% |
| 5 | 161 s | 78 to 208 s | 239 s | 26% | 15% | 4% | 72% |
| 6 | 166 s | 75 to 203 s | 216 s | 46% | 15% | 1% | 80% |
| 7 | 170 s | 87 to 220 s | 254 s | 24% | 18% | 3% | 67% |
| 8 | 175 s | 93 to 212 s | 233 s | 26% | 16% | 1% | 71% |
| 9 | 175 s | 99 to 218 s | 227 s | 39% | 14% | 3% | 73% |
| 10 | 193 s | 110 to 233 s | 248 s | 35% | 16% | 3% | 72% |
| 11 | 180 s | 104 to 216 s | 249 s | 36% | 9% | 3% | 62% |
| 12 | 192 s | 96 to 231 s | 248 s | 47% | 21% | 3% | 83% |

Floors 3, 6, 9 and 12 have a vault, which is why the heroes take more there.

## Who gets caught in a chase

150 chases for each floor and load, with a Sneak, stamina, real hits and the Rogue's cut-off (M1.7b). The goblin is looting
when the heroes come past and then sprints for the nearest tunnel. Load is the weight carried divided by the safe load.

| Load | Goblin runs | Floor 1 | Floor 5 | Floor 8 | Floor 12 |
|---|---|---|---|---|---|
| 0.4 | At the first warning | 0% | 0% | 1% | 1% |
| 1 | At the first warning | 0% | 0% | 2% | 5% |
| 1.25 | At the first warning | 9% | 19% | 21% | 39% |
| 1.3 | At the first warning | 46% | 57% | 51% | 74% |
| 0.4 | Once it is hunted | 9% | 15% | 21% | 65% |
| 1 | Once it is hunted | 18% | 25% | 27% | 67% |
| 1.25 | Once it is hunted | 42% | 59% | 57% | 76% |
| 1.3 | Once it is hunted | 58% | 71% | 67% | 78% |

- Up to the safe load, running at the first warning nearly always works.
- Above 1.25 the goblin can't sprint, which is the jump between the last two loads.
- The faster walk made it easier to get away nearly everywhere. The exception is a goblin that waits until it is hunted on
  Floor 12: at the safe load or less it is now caught 11 to 16 points more often.
- The Rogue cut the goblin off in at most 3% of chases on any floor.
- At the old speed, stabbing with the shiv on the way changed the results by at most 4 points.

Earlier tests led to the longer warning in `85f56ff`: suspicion used to go from 40 to 100 in about half a second, so
nearly every goblin that was noticed was also hunted. Now it takes 3 s for level 1 heroes and 1.5 s for level 5.

## Monsters and bribes

40 runs for each theme with M1.7d (`2718a1f`), at the old speed and without heroes. The goblin stays under its safe load and does not avoid monsters.

| Theme | Monster groups per floor | Angry groups per floor | The same, with bribes | Bribes per floor | Caught, without and with bribes |
|---|---|---|---|---|---|
| 1 | 2.31 | 0.14 | 0.02 | 2.08 | 0% and 0% |
| 2 | 2.58 | 0.16 | 0.07 | 2.27 | 0% and 0% |
| 3 | 2.59 | 0.64 | 0.13 | 1.98 | 5% and 0% |
| 4 | 1.76 | 0.13 | 0.04 | 1.56 | 0% and 0% |

Skeletons cause most of the trouble in theme 3: 80% of the crews turned angry without a bone token or a bribe.

## Does greed pay?

240 runs each with a Sneak in theme 1:

```powershell
dotnet run --project src/LGS.Cli -c Release -- play sneak 1 x240
dotnet run --project src/LGS.Cli -c Release -- play sneak 1 x240 1.6
```

| Sack packed to | Caught | Finished the theme | Went home early | Average gold brought home, all runs |
|---|---|---|---|---|
| The safe load | 38% | 59% | 4% | about 180 |
| 1.6 times the safe load | 55% | 40% | 5% | about 150 |

Packing more still does not pay for this test player, although greed is meant to be a bigger risk for a bigger reward.
Check it against real play before changing any numbers.

## What perks change

240 runs each in theme 1. The test player only gains from perks that work by themselves. It does not steal,
throw pebbles, play dead or charge on purpose. Averages count all runs, also those that got caught.

| Goblin, sack packed to | Perks | Caught | Gold after tax | XP |
|---|---|---|---|---|
| Hoarder, the safe load | none | 42% | 286 | 367 |
| Hoarder, the safe load | 8, 9, 11, 12, 26 | 39% | 328 | 419 |
| Hoarder, 1.6 times the safe load | none | 59% | 242 | 389 |
| Hoarder, 1.6 times the safe load | 8, 9, 11, 12, 26 | 59% | 265 | 420 |
| Sneak, the safe load | none | 38% | 180 | 228 |
| Sneak, the safe load | 3, 26, 27, 28 | 36% | 197 | 251 |

Perks for the sack bring a Hoarder about 10 to 15% more gold. Far over the safe load it takes less gold home than at it, but
earns as much XP, thanks to the bonus for escaping overloaded.

3 of the 1,440 runs never ended and are left out. In the one that was looked at, the goblin hid deep in a vent while every
hero waited outside. Heroes cannot strike into tunnels, so neither side could move. Runs get stuck at the old speed too.

## What usable items change

120 runs each in theme 1, without perks. With items, the test player eats what heals it when it is hurt enough, and throws or lays one
thing at a time (smoke, flash, grease, tar or wire) at heroes who hunt it. It uses only 1 or 2 items a trip, because it picks up what is
worth the most gold. Averages count all runs, also those that got caught.

| Goblin, sack packed to | Items | Caught | Gold after tax |
|---|---|---|---|
| Sneak, the safe load | no | 44% | 165 |
| Sneak, the safe load | yes | 33% | 195 |
| Sneak, 1.6 times the safe load | no | 56% | 144 |
| Sneak, 1.6 times the safe load | yes | 48% | 166 |
| Hoarder, the safe load | no | 50% | 246 |
| Hoarder, the safe load | yes | 35% | 316 |
| Hoarder, 1.6 times the safe load | no | 61% | 230 |
| Hoarder, 1.6 times the safe load | yes | 58% | 239 |

With 120 runs, a difference of less than about 12 points can still be chance. The tables above were measured before items worked. One run
never ended and is left out.

## What treasures change

120 runs each at the safe load, without perks, by the same test player. It uses the hammer's slam, the red mist and the gold teeth when
heroes hunt it, and it picks up and carries the rest like any other loot. It makes no use of the compass, the chalk, the writ or the
helms, and gives Barnaby and the trapsmiths nothing.

| Goblin, theme | Caught before | Caught now | Gold before | Gold now |
|---|---|---|---|---|
| Sneak, 1 | 33% | 30% | 195 | 205 |
| Sneak, 2 | 38% | 38% | 438 | 436 |
| Sneak, 3 | 57% | 55% | 266 | 275 |
| Sneak, 4 | 54% | 53% | 457 | 469 |
| Hoarder, 1 | 35% | 32% | 316 | 324 |
| Hoarder, 2 | 42% | 38% | 578 | 621 |
| Hoarder, 3 | 58% | 54% | 378 | 418 |
| Hoarder, 4 | 55% | 54% | 648 | 658 |

Each difference on its own can be chance. Together they say that treasures help a little and upset nothing. A player who plans
around them will get more out of them.

## What the Hobgoblin's moves change

120 trips for each theme at the safe load, starting with an empty sack, by the same test player. Now it knocks out whoever it runs into, robs them when
nobody else is within 6 m, and presses the key 0.1 to 0.8 s after a weapon goes up, so that a good part of its parries fail
(`play hobgoblin <theme> x120`).

| Theme | Caught before | Caught now | Home with, before | Home with, now | Sneak caught | Hoarder caught |
|---|---|---|---|---|---|---|
| 1 | 34% | 21% | – | 377 | 30% | 32% |
| 2 | 52% | 27% | 837 | 820 | 38% | 38% |
| 3 | 66% | 54% | 777 | 737 | 55% | 54% |
| 4 | 71% | 56% | 1,119 | 1,062 | 53% | 54% |

Home with is the gold of trips that went to the last floor. Before is theme 1 from 60 trips, because the test player gets stuck in one of the 120.
The Hobgoblin used to be caught more often than anyone else. Now he does better than the others on Floors 1 to 6, and as well as they do further down.

What he starts with makes a big difference. 60 trips each, as above:

| In his hands | Caught, theme 1 | Caught, theme 3 | New loot brought home per trip, theme 1 | Theme 3 |
|---|---|---|---|---|
| Nothing | 25% | 55% | 311 | 402 |
| Oaken Buckler | 13% | 48% | 334 | 400 |
| Sap-Cudgel | 15% | 48% | 392 | 461 |
| Both | 8% | 31% | 408 | 554 |

- He knocks out about two heroes in a trip.
- **Robbing hardly pays.** Without the Sap-Cudgel it brings in next to nothing, because the Vanguard fetches nearly all of the squad's loot. With it, the test
  player gets 8 to 11 gold of loot in a trip. It doesn't wait until the Vanguard has filled their pockets, which a person can.

Nothing changed for the other goblins: the golden replays take as many steps and end the same way as before.

## How long the Pry-Rat takes

The Pry-Rat joins after 15 different tunnels crawled from one end to the other (M2.7). 60 trips each on Floors 1 to 3 at the
safe load, without perks, by the same test player, and then 4,000 random series of those trips. A tunnel counts even when
the goblin is caught later. One of the Hoarder's trips never ended; its tunnels are counted.

| Goblin | Tunnels in a trip | Trips until 15, median | 10% to 90% |
|---|---|---|---|
| Sneak | 2.5 | 6 | 5 to 8 |
| Hoarder | 4.3 | 4 | 3 to 5 |
| Alchemist | 2.9 | 6 | 4 to 7 |

The test player uses tunnels as shortcuts and to hide, and never goes looking for them. Whoever does should be faster.

## Can every floor be finished?

`check 10000` looked at 120,000 floors from 10,000 seeds with M1.9 (`5bf9f9d`) and found none that can't be finished. At the new
speed `check 300` found none either.
