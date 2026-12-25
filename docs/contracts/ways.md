# Two ways down

Built after Vinny approved the roguelite rules on 2026-12-24. The numbers are in `data/tuning/balance.json` (`squad.*`, `mood.*`,
`prize.*`). The words on the cards are in `game/scripts/WayText.cs`.

## Choosing

- From the second trip on, the way in from home and every staircase offer two ways (`Campaign.WayOffer`, `Campaign.TakeWay`), once
  the trick is picked. A way is a squad, a mood and sometimes a prize. The other way closes.
- The first is **calm**: 0 or 1 danger marks and no prize. The second is **dangerous**: 2 or 3 marks and a prize. Marks are those of
  the squad and the mood together, and more than 3 is never offered.
- The two never share a squad or a mood. The squad the goblin met last does not come again on the next floor, on a new trip either.
- Every offer has its own random stream from the run's seed. Quitting and coming back shows the same two.
- A floor is made once its way is chosen: `RunGenerator.Generate(theme, seed, heat, ways)`, see
  [the dungeon contract](procgen_contracts.md). The first trip has the usual four and Calm on every floor.

"From" in the tables: trip 2, or once that floor has been finished.

## Squads

| Squad | Marks | From | Rule |
|---|---|---|---|
| Rookies | 0 | Trip 2 | Six heroes with 60% health. All run once one of them has fallen |
| Tin Lids | 0 | Floor 3 | Three Vanguards and a Cleric |
| The Usual Four | 1 | Trip 1 | One hero of each class |
| Candle Club | 1 | Trip 2 | Three Mages and a Cleric, one level higher |
| Gold Diggers | 1 | Trip 2 | The usual four, 35% faster along their route. They take up to three things from every room |
| Quiet Knives | 2 | Floor 3 | Three Rogues, 8 m apart. They hear everything from twice as far, and walk past monsters. Bribed guards still stop them |
| The Hound | 2 | Floor 3 | One Rogue. After 1 minute he always knows where the goblin is, and follows at 55% of a Rogue's chase. That does not count as being hunted until he hits. He can't enter tunnels, but waits at their ends. He never leaves the floor before his minute is up |
| Veterans | 2 | Floor 6 | The usual four, two levels higher |

The second squad, which comes in after five minutes, is always the usual four.

## Moods

| Mood | Marks | From | Rule |
|---|---|---|---|
| Calm | 0 | Trip 1 | Nothing odd |
| Rat Warren | 0 | Trip 2 | Four dens, with half of the floor's gold |
| Bright Lights | 1 | Trip 2 | Every room is lit. Corridors and tunnels are not |
| Haul Day | 1 | Trip 2 | Half of what lay in the other rooms is in the camp. Dens and the vault keep theirs |
| Short Candle | 1 | Trip 2 | The second squad comes after 2:30 |
| Echo | 1 | Floor 3 | Everything the goblin does is heard 25% further away |
| Flooded | 1 | Floor 3 | Everyone is at half speed in corridors, monsters too. Tunnels stay dry |
| Full House | 1 | Floor 3 | Monsters in up to five rooms, never in the first two |
| No Way Home | 1 | Floor 6 | The dumbwaiter is broken. Never on a third floor |
| Two Parties | 2 | Floor 6 | The second squad comes in after 1 minute |

Heroes always know where the goblin is after 8 minutes, whatever the mood.

## Prizes

| Prize | 2 marks | 3 marks | When it is the goblin's |
|---|---|---|---|
| Rich floor | 50% more gold on the floor | 100% more | Found on the floor |
| Treasure | A treasure that does something, in a chest | Two chests | Found on the floor. An arrow points there |
| Spare trick | One more pick of three | One more pick of five | At the next stairs |
| Cogs | 8 | 16 | On leaving the floor. Getting caught later doesn't lose them |
| Cold trail | 15 less Heat | 30 less | Once home |
| Fame | 25% more XP for the trip | 50% more | Once home |

A prize that is of no use is never offered: Cogs once the burrow is finished, a cold trail without Heat, fame once every perk is bought,
and a spare trick on a third floor.

## Where it is in the code

`WayRules` in `LGS.Core` lists squads and moods with their marks and works out an offer. `HeroSquad` plays the squads, `Populator` and
`LootPlacer` in `LGS.ProcGen` fill a floor by its mood, and `FloorPlay` and `GoblinOnFloor` do the rest. A way is saved by name, so squads, moods
and prizes must not be renamed. `CampaignState.Trips` counts trips. For an older save it is worked out from what the player has.
