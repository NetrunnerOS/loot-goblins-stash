# Using items

Built in M1.11b from rules Vinny approved on 2026-12-23. The numbers are in `data/tuning/balance.json` (`loot.*`,
`use.*`, `monsters.poison.*`) and `data/items/items.json`, and may still change. What the player reads about each item is one
entry in `game/scripts/ItemText.cs`. An item with an entry gets a tip by itself, the first time it is in the sack.

## How it works

- **Eating and drinking** takes 1 s standing still. Moving stops it, and the item is only used up at the end. Vinny chose
  this over using such items on the run. `GoblinOnFloor.CanConsume` says whether an item would do anything now. What the
  goblin feels is in `Run.Food`. It goes on after the goblin leaves the floor or reloads.
- **Throwing** works at once, also while running, through `FloorPlay.Supplies.Use`. An item lands where the player aims, up to
  8 m away, and stops at walls. The goblin can use one a second. It drops whatever it was busy with, and does not count as
  being spotted.
- **Wrapping** and calming a curse also work at once, through `FloorPlay.Supplies.UseOn`, once a second.
- **What stays on the floor** is in `Supplies.Hazards`, and is saved. Distances count from the middle, and nothing reaches
  through walls. A puddle catches each hero and each monster only once. The goblin's own puddles and wires do nothing to it.
- **Armour next to a body** takes its own time to pull off, the `stripSeconds` in its data, from 1 to 5 s. Next to means
  one of the eight tiles around it. A carried Strap-Shear Hook Knife (101) halves that, but never below a normal pick-up.
  All other loot takes 1 s, and so does armour that anyone has picked up before. `GoblinOnFloor.SecondsToTake` gives the time.

## Food and drinks

| Item | What it does |
|---|---|
| 077 Healing Draught | 25 health over 4 s. More of them add up |
| 087 Rat-Jerky | 10 health at once |
| 078 Stamina Tonic | 50 stamina over 8 s. More of them add up |
| 092 Elixir of Haste | 35% faster for 12 s |
| 088 Cave-Shroom | Picking up, opening and mending take half as long for 45 s |
| 085 Liquid Shadow | Heroes cannot see the goblin for 7 s, except in the Mage's bright light. They still hear it. Monsters still see it |
| 091 Antivenom Moss | Cures poison, which so far only comes from [Vespera's bite](monsters.md) |

At full health the goblin refuses food that heals. Anything that lasts for some time starts over instead of adding up.

## Bombs, puddles and wires

| Item | What it does |
|---|---|
| 080 Smoke Bomb | A 4 m cloud for 9 s. Neither heroes nor monsters see the goblin through it. Heroes still hear it |
| 082 Flash-Powder Egg | Blinds heroes and angry monsters up to 6 m away, in a quarter circle toward the aim, for 3.5 s. Heard 8 m away |
| 089 Decoy Cracker | Heroes who hear it, up to 12 m from where it lands, go and look. Hunters don't |
| 083 Stench-Gourd | A 4 m cloud for 20 s. If it reaches into the camp, resting heroes wait outside until it is gone. In it the goblin gets no stamina back, except from a tonic |
| 079 Bat-Grease | A 3 m puddle for 30 s. Running heroes and angry monsters fall for 2 s |
| 086 Tar-Pitch | A 2.5 m puddle for 60 s. Holds heroes and angry monsters for 5 s. A held hero can still turn and hit |
| 098 Piano-Wire | Laid at the goblin's feet. The first hero within 1.5 m falls for 2 s, and the wire is gone |
| 084 Holy Water | Thrown: stuns skeletons within 3 m for 10 s |

Neither grease nor wire trips the Vanguard, who also leaves the wire in place.

## Items for other items

| Item | What it does |
|---|---|
| 090 Muffle-Wax | An item that clinks makes no more noise until it comes home |
| 105 Silk-Wrap | The same for any item, and it can't fall out of a torn sack |
| 084 Holy Water | A curse sleeps for 60 s, see [curses](curses.md) |
| 101 Strap-Shear Hook Knife | Carried: halves the time to pull armour off a body |

What items change for a simple test player is in the [measurements](../balance/m1-measurements.md#what-usable-items-change).
