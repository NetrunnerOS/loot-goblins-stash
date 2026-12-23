# Milestone 1 balance measurements

What simulated goblins and heroes did with the numbers in `data/tuning/balance.json` on 2026-12-23 (UTC). The goblins are
simple test players, so use the results to compare versions of the game, not to judge how hard it is for a person.
Any change to rules, numbers or dungeons makes them out of date.

The sets without a command came from one-off scripts that are not in this repo.

## How long heroes stay on a floor

Measured with the finished hero rules (M1.7a to M1.7c, `7be3233`), without a goblin's interference. The second squad comes
at 300 s, and the first one had left before then on every floor tested.

| Floor | Median | 10% to 90% | Longest | Share of the gold taken | A hero falls | The squad panics | The squad rests |
|---|---|---|---|---|---|---|---|
| 1 | 163 s | 81 to 214 s | 229 s | 26% | 13% | 1% | 68% |
| 2 | 165 s | 86 to 199 s | 255 s | 26% | 9% | 1% | 75% |
| 3 | 154 s | 76 to 197 s | 224 s | 35% | 17% | 3% | 75% |
| 4 | 177 s | 98 to 229 s | 251 s | 27% | 17% | 2% | 69% |
| 5 | 179 s | 95 to 234 s | 267 s | 26% | 14% | 4% | 70% |
| 6 | 187 s | 98 to 224 s | 245 s | 45% | 15% | 2% | 79% |
| 7 | 200 s | 116 to 249 s | 289 s | 23% | 18% | 4% | 71% |
| 8 | 203 s | 125 to 241 s | 268 s | 26% | 17% | 2% | 69% |
| 9 | 201 s | 113 to 247 s | 259 s | 39% | 16% | 5% | 72% |
| 10 | 217 s | 131 to 264 s | 287 s | 34% | 17% | 5% | 70% |
| 11 | 211 s | 144 to 260 s | 289 s | 37% | 12% | 2% | 67% |
| 12 | 222 s | 125 to 256 s | 287 s | 46% | 23% | 5% | 79% |

Floors 3, 6, 9 and 12 have a vault, which is why the heroes take more there.

## Who gets caught in a chase

150 chases for each floor and load, with a Sneak, stamina, real hits and the Rogue's cut-off (M1.7b). The goblin is looting
when the heroes come past and then sprints for the nearest tunnel. Load is the weight carried divided by the safe load.

| Load | Goblin runs | Floor 1 | Floor 5 | Floor 8 | Floor 12 |
|---|---|---|---|---|---|
| 0.4 | At the first warning | 1% | 1% | 1% | 3% |
| 1 | At the first warning | 3% | 3% | 4% | 10% |
| 1.25 | At the first warning | 19% | 29% | 29% | 45% |
| 1.3 | At the first warning | 51% | 60% | 55% | 76% |
| 0.4 | Once it is hunted | 21% | 28% | 36% | 49% |
| 1 | Once it is hunted | 28% | 33% | 43% | 56% |
| 1.25 | Once it is hunted | 52% | 65% | 61% | 78% |
| 1.3 | Once it is hunted | 64% | 73% | 71% | 81% |

- Up to the safe load, running at the first warning nearly always works.
- Above 1.25 the goblin can't sprint, which is the jump between the last two loads.
- Stabbing with the shiv on the way changed the results by at most 4 points.
- The Rogue cut the goblin off in at most 4% of chases on any floor.

Earlier tests led to the longer warning in `85f56ff`: suspicion used to go from 40 to 100 in about half a second, so
nearly every goblin that was noticed was also hunted. Now it takes 3 s for level 1 heroes and 1.5 s for level 5.

## Monsters and bribes

40 runs for each theme with M1.7d (`2718a1f`), without heroes. The goblin stays under its safe load and does not avoid monsters.

| Theme | Monster groups per floor | Angry groups per floor | The same, with bribes | Bribes per floor | Caught, without and with bribes |
|---|---|---|---|---|---|
| 1 | 2.31 | 0.14 | 0.02 | 2.08 | 0% and 0% |
| 2 | 2.58 | 0.16 | 0.07 | 2.27 | 0% and 0% |
| 3 | 2.59 | 0.64 | 0.13 | 1.98 | 5% and 0% |
| 4 | 1.76 | 0.13 | 0.04 | 1.56 | 0% and 0% |

Skeletons cause most of the trouble in theme 3: 80% of the crews turned angry without a bone token or a bribe.

## Does greed pay?

60 runs each with a Sneak in theme 1. The results are the same with M1.7d (`9209452`) and with M1.10 (`44d90d9`):

```powershell
dotnet run --project src/LGS.Cli -c Release -- play sneak 1 x60
dotnet run --project src/LGS.Cli -c Release -- play sneak 1 x60 1.6
```

| Sack packed to | Caught | Finished the theme | Went home early | Average gold brought home, all runs |
|---|---|---|---|---|
| The safe load | 48% | 48% | 3% | about 150 |
| 1.6 times the safe load | 68% | 30% | 2% | about 110 |

Packing more did not pay for this test player, although greed is meant to be a bigger risk for a bigger reward. The sample
is small, so check it against real play before changing any numbers.

## What perks change

60 runs each in theme 1 with M1.11c. The test player only gains from perks that work by themselves. It does not steal,
throw pebbles, play dead or charge on purpose. Averages count all runs, also those that got caught.

| Goblin, sack packed to | Perks | Caught | Gold after tax | XP |
|---|---|---|---|---|
| Hoarder, the safe load | none | 53% | 235 | 303 |
| Hoarder, the safe load | 8, 9, 11, 12, 26 | 45% | 300 | 384 |
| Hoarder, 1.6 times the safe load | none | 76% | 144 | 232 |
| Hoarder, 1.6 times the safe load | 8, 9, 11, 12, 26 | 66% | 228 | 359 |
| Sneak, the safe load | none | 60% | 126 | 159 |
| Sneak, the safe load | 3, 26, 27, 28 | 58% | 141 | 178 |

A Hoarder with nothing but perks for the sack earns nearly as much XP far over the safe load as at it. Without them, packing
light still pays better for this player.

## Can every floor be finished?

`check 10000` looked at 120,000 floors from 10,000 seeds with M1.9 (`5bf9f9d`) and found none that can't be finished.
