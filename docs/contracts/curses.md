# Curses

Built in M1.11a. The numbers are in `data/items/items.json`, the code is `CurseRules` in `LGS.Core`.

A curse works while its item is in the sack or the secret pocket. It stops when the item is dropped, sold to
Barnaby, or when the Hex-Weaver lifts the curse. Its clock then stands still and is saved with the item.
Damage from a curse can get the goblin caught, but not with the Curse Lover [trick](tricks.md). Wrapping an item does not silence its curse.

| Item | Curse |
|---|---|
| 063 Weeping Idol | Gains 0.5 kg a minute, up to 8 kg. Dropping it does not reset that |
| 064 Chatter-Skull | Rattles every 25 s, heard 8 m away |
| 065 Blood-Thirsty Kris | Takes 3 health each time it is moved or turned in the sack |
| 066 Ring of Heavy Conscience | Weighs 4.5 kg |
| 067 Shrieking Coin | Screams once, when first picked up or bought, heard 14 m away |
| 068 Necrotic Hourglass | Takes 10 health unless flipped every 60 s. Flipping needs no room |
| 069 Hexed Mirror | Shows false warnings every 25 to 60 s. This only fools the player, nothing in the run changes |
| 070 Glutton's Goblet | Each minute it eats 5 gold from one coin pouch that shares a side with it, and sells for 10 more. A pouch with less than 5 is left alone |
| 071 Iron Gauntlet | Cannot be moved or dropped |
| 072 Banshee Lute | Sprinting is heard at least 10 m away |
| 073 Taxman's Abacus | Skeletons attack on sight, up to 15 m, even if the goblin carries a bone token. A bribe still works |
| 074 Doom-Sayer's Grimoire | Hero torches within 3 m and in view go out. They are lit again 10 s after the goblin is gone |
| 075 Phantom Shackle | The goblin cannot enter vents. If it is already in one, it can crawl out |
| 076 Crown of Thorns | Takes 1 health every 15 s |

Holy Water puts one item's curse to sleep for 60 s, and more of it starts the time over. The clock of that curse stands
still, the Iron Gauntlet can be moved or dropped, and the idol and the ring weigh what they look like. Buyers still count the item as
cursed. The time only runs while the goblin carries the item.

`CurseRules.IsActive` is the one place that says whether an item's curse works right now, and `CurseRules.IsCursed`
whether it is still to be lifted. `FloorPlay.Curses` tells
what curses did in the last step.
