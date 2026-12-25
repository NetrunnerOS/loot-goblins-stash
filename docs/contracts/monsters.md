# Monsters, bribes and Barnaby's shop

Built in M1.7d from rules Vinny approved on 2026-12-22. Numbers are in `data/tuning/balance.json` (`monsters.*`,
`barnaby.*`) and may still change. `FloorPlay.Step` runs the monsters. Code: `MonstersOnFloor` and `BarnabyShop`.

## Monsters

They stay at their post and leave the goblin alone until it provokes them. An angry group chases at the goblin's walking
speed, hits for 10 every 2 s, and is heard by heroes within 10 m. It gives up after 5 s without seeing the goblin, or when
the goblin is 15 m from where the chase began. It cannot enter tunnels. The shiv does nothing to it.

Vespera's bite also poisons: 2 health a second for 10 s, counted from the last bite. It goes on after the goblin leaves the
floor or reloads, and can get it caught. Chewing Antivenom Moss takes 1 s standing still and cures it.

| Monster | Provoked by | Takes | In return |
|---|---|---|---|
| Orcs | Standing within 4 m for 5 s | Boar ribs, kettle helm | Heroes in their room are stuck for 40 s |
| | | Trophy helm | They go and fight the nearest heroes for 30 s and are then gone |
| Skeletons | Coming within 6 m without a bone token | Bone token | Nothing more this floor |
| | | Marrow polish, or a wave of the Rib-Wand | They fight the heroes for 30 s and are then gone |
| Trapsmiths | Taking loot in their room | Sprockets, piano wire | A trap at the goblin's feet: 40 damage to the first hero |
| Ooze | An unwrapped item of clink 3 or more within 6 m | Boar ribs, wool cloak | One item goes up a condition step |
| Vespera | More than the safe load within 6 m | Boar ribs | A silk wrap |
| Murk | More than the safe load in his room or canal | Rat jerky, or 10 health | Up to 12 squares of loot go home, safe even if the goblin is caught |
| Rooks | Taking loot right next to a body | Gold teeth only | A gem worth 295 to 900 GP |
| Hex-Weaver | An unwrapped holy item within 6 m | A cursed item, dog-tags | One curse lifted |
| Tax-Custodian | A royal item within 6 m, or noise over 9 m that reaches it | Sprockets, heart-spring | It fights the heroes for 30 s and is then gone |

With the Old Friends [trick](tricks.md), every deal is free. Without it, any deal except the Rooks' can be paid in gold instead: 40 per theme number, and 35% less for the Hobgoblin. A deal is struck within 8 m, in
sight, once per group and floor. It also ends that group's anger for the floor.

The Rib-Wand works once per floor and is not used up. Whoever carries it is left alone by skeletons, and the Silvered Rapier does the
opposite. Calm trapsmiths also buy the Snapped Crossbow, besides their one deal. If all heroes have left the floor, monsters sent at them go
back to their post.

Smoke, grease, tar, flash powder and the Runehammer also work on angry monsters, Holy Water on skeletons, and acid on the Ooze, which then
sleeps for the rest of the floor. Heroes walk past a sleeping Ooze. See [items.md](items.md). A stunned
monster stands still and hits nobody. It still gives up when it does not see the goblin for 5 s.

## Barnaby

`FloorPlay.Shop` is there while the goblin is next to him. He never fights.

- He pays 1.75 times the value of a cursed item, in credit that only he accepts. It is untaxed and lasts between runs.
- He sells three supplies per run at 1.25 times their value. Like packed items, they add no Heat. For Tongue-Jerky he puts out three
  new ones, and nothing comes back before he has shown everything.
- He mends the sack for 1 GP per 1% of wear, and reveals an item's hidden bonus for 25 GP.
- Credit is spent before gold.
