# Stash raid measurements

Measured on 2026-12-23 with M2.4, and the upgrades with M2.5. The rules are in the [raid contract](../contracts/raid_contracts.md).

## Who wins

150 raids for each line, on a made-up home with about 4,800 GP of common loot, 400 GP, two flasks of grease and two jars of gold
teeth. That is about what a test player owns when Heat first reaches 100.

```powershell
dotnet run --project src/LGS.Cli -c Release -- raid 1 x150
```

The test player (`RaidDefender`) stays in the wall tunnels, pulls ropes and sets new traps while the raiders are busy. It throws nothing
and never stabs. It comes in three kinds, which catch about 1.5, 2.5 and 3.3 of the four raiders with each rope and set up to 1, 3 and 6
traps during the raid.

| Raiders | Test player | Bait, share of the stash | Total Repel | Successful Con | Sanctum Breach | Average change at home |
|---|---|---|---|---|---|---|
| Level 1 | clumsy | 2% | 0% | 0% | 100% | -1,830 GP |
| Level 1 | clumsy | 16% | 0% | 85% | 15% | -1,090 GP |
| Level 1 | average | 2% | 26% | 0% | 74% | -1,470 GP |
| Level 1 | average | 8% | 5% | 0% | 95% | -2,000 GP |
| Level 1 | average | 16% | 21% | 65% | 15% | -990 GP |
| Level 1 | good | 2% | 100% | 0% | 0% | -260 GP |
| Level 1 | good | 16% | 99% | 1% | 0% | -230 GP |
| Level 3 | average | 2% | 0% | 0% | 100% | -1,890 GP |
| Level 3 | average | 16% | 0% | 85% | 15% | -1,140 GP |
| Level 3 | good | 2% | 100% | 0% | 0% | -330 GP |
| Level 3 | good | 16% | 26% | 74% | 0% | -760 GP |
| Level 5 | good | 2% | 0% | 0% | 100% | -1,940 GP |
| Level 5 | good | 16% | 0% | 85% | 15% | -1,150 GP |

The change counts traps, bait, stolen loot and new gear. It leaves out the two trips without tax after a Total Repel.

- Little bait is the gamble. It pays with good timing and costs the most without it. A lot of bait protects the hoard from everyone
  else, but raiders whose hands are full are hard to scare, so from level 3 on it also costs a good player the Total Repel.
- 8% of the stash is the worst choice. It is almost never enough, and it makes the raiders harder to scare.
- A raid takes 45 to 90 seconds.

## What the burrow upgrades are worth

100 raids for each line, on the same home. The test player also sets an Ooze Grate at the entrance when it has that place. It never uses
the bigger lockbox.

```powershell
dotnet run --project src/LGS.Cli -c Release -- raid 3 x100 u4
```

| Raiders | Test player | Bait | Total Repel without upgrades | With all four |
|---|---|---|---|---|
| Level 1 | average | 2% | 27% | 100% |
| Level 1 | average | 16% | 21% | 100% |
| Level 3 | average | 2% | 0% | 100% |
| Level 3 | average | 16% | 0% | 97% |
| Level 3 | good | 16% | 22% | 100% |
| Level 5 | average | 2% | 0% | 56% |
| Level 5 | average | 16% | 0% | 33% |
| Level 5 | good | 2% | 0% | 100% |
| Level 5 | good | 16% | 0% | 100% |

All four together are worth more than two raider levels. They cost 170 Cogs, which takes many trips: 17 Heart-Springs, or about 55 piles of
loose Cogs.

## What bombs are worth

A bomb that catches three raiders costs a level 1 squad 12 morale. To see what that is worth, 100 raids each were played against
squads that start with less.

| Raiders | Test player | Bait | Total Repel from 100 morale | From 88 | From 76 |
|---|---|---|---|---|---|
| Level 1 | average | 2% | 27% | 60% | 100% |
| Level 1 | average | 16% | 21% | 66% | 95% |
| Level 3 | average | 2% | 0% | 6% | 60% |
| Level 3 | good | 16% | 22% | 90% | 100% |
| Level 5 | good | 2% | 0% | 96% | 100% |
| Level 5 | good | 16% | 0% | 11% | 22% |

So one or two good throws decide a raid. A player who only pulls ropes does not beat level 5.

## Compared with the estimate

The rules were approved with a table from a dice model that knew no map. In the real burrow a squad walks in a line and stands still at
the hidden door, so results spread less: a player beats a level nearly always or hardly ever.

| Total Repel with 2% and 16% bait | Estimate | Measured, ropes only |
|---|---|---|
| Level 1, good | 99% / 90% | 100% / 99% |
| Level 1, average | 43% / 19% | 26% / 21% |
| Level 3, good | 84% / 35% | 100% / 26% |
| Level 5, good | 25% / 0% | 0% / 0% |

To get this close, three of the four raiders work on the hidden door right under the last trap, and a trap reaches 4 m.
