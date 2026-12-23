# Using items

Being built in M1.11b. The numbers are in `data/tuning/balance.json` (`loot.*`, `use.*`, `monsters.poison.*`) and
`data/items/items.json`, and may still change.

- **Eating and drinking** takes 1 s standing still. Moving stops it, and the item is only used up at the end. Vinny chose
  this over using such items on the run. `GoblinOnFloor.CanConsume` says whether an item would do anything now.
- **Armour next to a body** takes its own time to pull off, the `stripSeconds` in its data, from 1 to 5 s. Next to means
  one of the eight tiles around it. A carried Strap-Shear Hook Knife (101) halves that, but never below a normal pick-up.
  All other loot takes 1 s, and so does armour that anyone has picked up before. `GoblinOnFloor.SecondsToTake` gives the time.

| Item | What it does |
|---|---|
| 091 Antivenom Moss | Eaten: cures poison, which so far only comes from [Vespera's bite](monsters.md) |
| 101 Strap-Shear Hook Knife | Carried: halves the time to pull armour off a body |
