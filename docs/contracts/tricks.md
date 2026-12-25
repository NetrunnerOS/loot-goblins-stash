# Tricks

Built after Vinny approved the roguelite rules on 2026-12-24. The numbers are in `data/tuning/balance.json` (`trick.*`). The words
on the cards are in `game/scripts/TrickText.cs`, and the pictures come from [card-maker](../../tools/card-maker/README.md).

A perk is bought with XP and stays. A trick costs nothing, helps on one trip, and is gone afterwards.

## Picking

- The goblin picks one of three before the first floor and at every staircase down (`Campaign.TrickOffer`, `Campaign.PickTrick`).
  Until it has, nothing on the next floor moves, and the floor is not even made (`HeadlessRun.Choosing`).
- The three come from three different families. After the first pick, one of them is always from the family of that first
  trick. Once a goblin holds two of a family, its **master** is on offer until it is picked.
- Sixteen tricks are open from the start. The other eight have to be [earned](#earning-a-trick) first (`Campaign.IsOpen`).
- A trick is never on offer when the goblin has it, wears the perk that does the same, or has no use for it: a Hobgoblin can't
  enter vents, so he never sees Vent-Gremlin.
- Every pick has its own random stream from the run's seed. Quitting and coming back shows the same three.
- Tricks take no perk slot, work together with perks, and don't come along to raids.

**Hot streak:** a goblin that comes home from a third floor keeps its tricks in mind (`Campaign.Streak`), and one of them goes
along on the next trip, on top of the first pick. The home screen shows them. The newest one goes along unless the player picks
another (`Campaign.KeepTrick`). If the next goblin can't use it, it waits for a later trip. Getting caught or going
home earlier doesn't touch a streak that is still waiting.

## What each trick does

| Trick | Family | Rule |
|---|---|---|
| Paper Skin | Shadow | Loot that comes home is worth 1.5 times as much. The extra half is paid in gold, after tax, and earns XP. Half the health |
| Stolen Map | Shadow | The plan of every floor is known from the start: rooms, corridors, tunnels and ways out. Not who or what is there |
| Play Possum | Shadow | Perk 25 |
| Living Shadow | Shadow, earned | While the goblin stands still outside bright light, heroes who aren't hunting it don't see it, however close they are. They still hear it, and hunters see it as always |
| Snuff-Dart | Shadow, earned | Perk 5 |
| **Nobody Home** | Shadow, master | The first time a hero hunts the goblin on a floor, every hero forgets it and notices nothing for 6 s. That hunt doesn't count: the floor can still be one without being hunted. Once per floor, and not after 8 minutes, when heroes always know where it is |
| Quick Feet | Racket | 25% faster in every stance. Everything it does is heard 25% further away |
| Junk Thrower | Racket | Throws something from the sack: the first hero within 1 m of its path is down for 3 s, except the Vanguard. What is thrown shatters, and is broken for good if it was shattered already. It takes the least valuable thing, and supplies and the secret pocket last. Coins and things that are stuck can't be thrown |
| Shoulder Charge | Racket | Perk 10 |
| Loud Mouth | Racket, earned | Every 20 s, the goblin's voice comes from a spot it points at, up to 15 m away and in front of any wall. Heroes within 12 m go to look, as for any noise. It stops nothing the goblin does, not even playing dead |
| Volatile Recycling | Racket, earned | Perk 15 |
| **One-Goblin Riot** | Racket, master | When a hero falls or is knocked down in any way, every other hero within 6 m goes down for 3 s, the Vanguard and a second squad included. All of them drop their most valuable loot, the first one too |
| Strong Back | Greed | The safe load is 40% higher. Sprinting uses stamina twice as fast |
| Gold Nose | Greed | An arrow points to the most valuable loot left on the floor that the goblin can walk to |
| Greed Momentum | Greed | Perk 12 |
| Second Basket | Greed, earned | Once per floor, next to a dumbwaiter that works, up to 4 squares of loot go home without the goblin. They count as brought home, even when it is caught. The bell rings as for a call. It can still call the dumbwaiter for itself, before or after |
| Dumbwaiter Overdrive | Greed, earned | Perk 22 |
| **Bottomless** | Greed, master | A load over the safe one doesn't slow or tire the goblin and never tears the sack, and it makes half the noise. The XP for coming home overloaded still counts the real load, and so does Shoulder Charge |
| Swamp Stink | Filth | Monsters never attack the goblin, and still deal with it. Heroes always notice it within 4 m, unless a wall is between them |
| Slippery | Filth | The first time the goblin would be caught it stays up with 25 health. Heroes within 8 m are blinded for 4 s, and its two most valuable things fall out, not counting the secret pocket and things that are stuck. Once per trip |
| Vent-Gremlin | Filth | Perk 20. Not for the Hobgoblin |
| Curse Lover | Filth, earned | Curses never cost health. Each cursed thing in the sack makes the goblin 6% faster, up to 30%. Everything else that curses do goes on |
| Old Friends | Filth, earned | The first deal with each group of monsters costs nothing, and each group makes only one per floor. Lairs count too, Barnaby doesn't |
| **King of the Dump** | Filth, master | One second into a floor, all its ordinary monsters set out to fight the heroes. Lairs and Barnaby stay. There is nobody left to trade with |

## Earning a trick

Each of the eight takes one feat (`Campaign.Feats.cs`, `feat.*` in `balance.json`). All goblins count together, a feat only goes up, and getting
caught doesn't undo it. An earned trick stays earned, even if its number changes later, and can be on offer at the very next stairs. Raids
don't count.

| Trick | What earns it | What counts |
|---|---|---|
| Living Shadow | 5 floors left unhunted | A floor left on its feet where no hero ever hunted the goblin, by the stairs or the dumbwaiter. They don't have to be in a row |
| Snuff-Dart | 1 floor past the Candle Club | A floor with that squad left on its feet |
| Loud Mouth | 15 heroes fooled | Every hero who goes to look at a Decoy Cracker, the Gold Teeth, or a body that an Effigy Hex makes twitch |
| Volatile Recycling | 10 things shattered | In the sack from a seam tear, or thrown with Junk Thrower |
| Second Basket | 1,000 gold in one trip | The worth after tax of what came home and was not brought from there. The best trip counts |
| Dumbwaiter Overdrive | 3 escapes by dumbwaiter | Going home while a hero hunts the goblin. The Hound counts once he has hit it |
| Curse Lover | 5 cursed things brought home | Only those found on the trip |
| Old Friends | 10 deals with monsters | However they were paid |

The approved rules say that Loud Mouth is earned with thrown pebbles. The game has no pebbles that make a noise, so everything counts that lures heroes.

**The Trick Book** at home (`TrickBook`) shows all 24 tricks by family, and how far the player is with those that are missing.
The game also says so when a trick is earned: on the floor, at the stairs and at home.

## Where it is in the code

`TrickRules` in `LGS.Core` lists the tricks and works out an offer. `GoblinPerks` turns tricks into numbers, as it does for perks, and
`GoblinPerks.Has(TrickId)` asks for one that is more than a number. What a trick does to a floor is in `PerkTricks`, `Supplies` (throwing junk),
`FloorPlay` (Nobody Home, Slippery), `GoblinOnFloor` (the voice, the basket and the speed from curses), `HeroSquad` (Living Shadow), `MonstersOnFloor`
(Old Friends) and `GoblinSight` (Stolen Map). `Run.Achieve` counts what the goblin does on a floor toward a feat.

To add a trick: add it to `TrickId` and to its family in `TrickRules.All`, build it, give it words in `TrickText`, and draw its two pictures with
card-maker. One that has to be earned also takes a `FeatKey`, a place that counts it, and words in `TrickText.Feat` and `HowToEarn`. `TrickId` is saved by name, so a trick must not be renamed.
