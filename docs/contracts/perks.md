# XP and perks

Built in M1.11c, after Vinny approved the rules. The numbers are in `data/tuning/balance.json` (`xp.*`, `perk.*`) and
`data/perks/perks.json`, and may still change. What the player reads about each perk is in `game/scripts/PerkText.cs`:
one short line for the list, and the details, which show when the mouse rests on the perk.

## Earning XP

All goblins share one pot. A trip earns, once it is over (`XpRules.Earn`):

- **1 XP for every gold of new loot that came home**, after tax. Loot packed from the stash does not count again.
- **50% more** for coming home over the safe load, or **100% more** above 1.35 times the safe load. The lighter of two loads
  counts: when the dumbwaiter was called and when the goblin left.
- **10% more for every floor** that was left without any hero hunting the goblin there.
- **50% more** for coming home from the second floor of a trip, or **100% more** from the third.
- **1% more for each Guild Dog-Tag** on the shelf at home, up to 10%, counted over all of the above.

A caught goblin earns XP for what still gets home, and no bonuses. XP and perks are never lost.

## Buying and wearing

A tier 1 perk costs 600 XP, tier 2 costs 2,500 and tier 3 costs 7,000. Prices went up when depth began to pay XP. It is bought once, for all goblins that can wear it:
those of its own tree, or any goblin. A goblin wears up to five, besides its starting perk. Swapping is free at home and
impossible during a trip (`Campaign.BuyPerk`, `Campaign.Equip`). Nothing but the price stands in the way of a perk.

`PerkIds.IsForSale` leaves out ten perks. Four belong to [the Hobgoblin](hobgoblin.md), 30 to 33, and wait until Vinny has
played with him. The others act on things the game does not have yet:

| Perk | Waits for |
|---|---|
| 4 Cutpurse Reflex | loot that loses condition when the sack tears |
| 6 Ghost of the Vault | pressure plates, webs and alarm runes |
| 14 Fume Hood Lungs | poison mist, darts and fumes |
| 17 Acidic Salvage | more locks to melt |
| 18 Chain-Reaction Saboteur | hero morale |
| 21 Trap Hijacker | pressure traps |

To add one of these later, build it, take its number out of `PerkIds.Later`, and give it a short line and its details in `PerkText`.

## What each perk does

`GoblinPerks` turns a goblin's perks into plain numbers. `PerkTricks` holds what a goblin does to heroes on a floor.

| Perk | Rule |
|---|---|
| 1 Sneak's starting perk | Crouches 20% faster. Pulls things off bodies in 25% less time |
| 2 Velvet Fingers | Steals the most valuable thing a hero carries, in 1 s within reach. The hero must be resting or fighting monsters, with suspicion below 50. Once per hero per floor. Without room in the sack, the loot lands at the goblin's feet. Robbing someone the Hobgoblin has knocked out takes no perk |
| 3 Gutter Silhouette | Noticed 65% slower while crouched and still outside bright light |
| 5 Snuff-Dart | Puts out the Mage's light from up to 7 m, for 8 s, every 12 s. Silent |
| 8 Pack-Rat Geometry | Weapons, armour and treasure that clink weigh 10% less next to cloth, once |
| 9 Double-Stitched Gussets | The sack starts at 150%, can be mended up to that, and tears above 1.5 times the safe load instead of 1.35 |
| 10 Shoulder Charge | At the safe load or more, sprint for 1.5 s and come within 1.5 m of a hero: they are down for 3 s, drop their most valuable loot, and then hunt the goblin. Happens by itself, every 25 s. Not the Vanguard. Above 1.25 times the safe load a goblin can't sprint, so it can't charge either |
| 11 Cheek-Pouch Expansion | The secret pocket has 2 x 2 squares |
| 12 Greed Momentum | 1.5% faster for every 100 gold in the sack after tax, 22.5% at most |
| 13 Alchemist's starting perk | Six more slots for single-square potions and flasks (category E). They make no noise there. They still weigh, and are lost when the goblin is caught |
| 15 Volatile Recycling | Crushes something shattered in 1 s into a 1.5 m patch of dust that lies there for 30 s. Heroes who cross it are 40% slower for 5 s |
| 16 Potent Bribe-Stew | Orcs paid with Boar Ribs (093) and a Cave-Shroom (088) guard for 80 s instead of 40. Uses up both |
| 20 Vent-Gremlin | 35% faster in vents. Sees the whole room from the last two tiles before a grate |
| 22 Dumbwaiter Overdrive | The dumbwaiter takes 3 s instead of 8, and its bell is heard 6 m away instead of 20 |
| 23 Vulture's Nose | Bodies within 18 m show through walls, in the colour of the most valuable loot beside them |
| 24 Barnaby's Best Chum | A fourth thing for sale, and 15% more credit for cursed items |
| 25 Play Possum | Heroes don't notice a goblin that lies still, except one who already hunts it, or a Rogue within 4 m. Every 45 s. Monsters are not fooled |
| 26 Syndicate Tax-Dodger | 9% tax instead of 15%. For sales at home it counts when the goblin that came home last wore it |
| 27 Curse Callous | Curses act half as often and take half the health, at least 1 |
| 28 Blood in the Water | When a hero falls anywhere on the floor: 10 s of silent sprinting, and things come off bodies 50% faster |

Throwing a pebble, stealing, crushing and playing dead drop whatever the goblin was busy with.

Loading a save makes every perk ready again. What heroes lost, dust on the floor and longer guards are saved.
What the perks change for a simple test player is in the [measurements](../balance/m1-measurements.md#what-perks-change).
