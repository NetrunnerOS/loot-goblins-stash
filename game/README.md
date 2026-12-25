# The game

A first playable version (M1.10). Items, rooms, goblins, monsters, panels, buttons and bars have their art.
Heroes are still plain shapes, and there is no sound yet.

## Play it

You need Godot 4.8 or later, .NET edition, and the .NET 10 SDK.

1. Open Godot, choose **Import**, and pick `game/project.godot`.
2. Press **F5**. The first start takes a little longer, because Godot builds the code.

## Keys

| Key | What it does |
|---|---|
| W A S D or arrows | Move |
| Hold Shift | Sprint, which uses stamina |
| Hold Ctrl | Crouch: slow, quiet and hard to see |
| E | Pick up, open, call the dumbwaiter, leave. With Second Basket: send loot home by the dumbwaiter (Q to choose it). Leaving a floor asks for a second press. In a raid: pull a rope, or set a new trap. |
| Q | Choose something else in reach |
| Tab | The sack: drag items to move them, R turns them, drag them out to drop them, right-click to eat or drink. Drag wax, silk or Holy Water onto an item to use it there. |
| 1 to 5 | Use the item on that key: eat it, drink it, lay it, throw it at the mouse, or slam with it. In the sack, point at an item and press a number to put it on that key. |
| R | Flip a cursed hourglass, also with the sack closed |
| Space | Stab. The Hobgoblin knocks out a hero who isn't after him, or parries a blow. |
| M | Mend the sack with a Sinew-and-Needle Kit |
| B | Bribe a monster, sell it something, or trade with Barnaby |
| E | Take what a knocked-out hero carries. With Velvet Fingers: steal from a hero who is resting or fighting |
| F | With Snuff-Dart: put out the Mage's light |
| X | With Play Possum: play dead, for as long as you lie still |
| C | With Volatile Recycling: crush something shattered into dust. It takes what the mouse points at in the sack, or else the least valuable thing. |
| T | With Junk Thrower: throw the least valuable thing in the sack at the mouse. In the open sack, point at something and press T to throw that first. |
| V | With Loud Mouth: your voice comes from where the mouse points, and heroes go to look |
| 1 to 5 at the stairs | Pick a trick or a way down, like a click on its card |
| Mouse wheel | Zoom |
| Esc | Pause, or close an open panel |
| F1 | Show or hide the keys |

The game explains things as they come up, in tips that show once and stop the clock. **No more tips** turns them off, and
the pause menu shows them all again. Rest the mouse on a perk, a goblin or something in Barnaby's shop for the details.

The ring around the goblin is how far it can be heard. The bar over a hero is their suspicion: "?" means they are
suspicious and "!" means they are after you. The load bar is full at the safe load, orange above it, and striped once
the sack can tear, which red stitches around the open sack show too. The small ring at the mouse is where something you
throw lands, and the double one is where your voice would come from. Arrows at the edge
of the screen point to the dumbwaiter, if you carry the compass, to your newest chalk mark, to a treasure you were promised, and to
the best loot left with the Gold Nose trick. The game goes on while the sack is open.

## Tricks

Before the first floor and at every staircase you pick one of three tricks, which last for that trip. Those you have
show below the health bars; rest the mouse on one for the details. Come home from a third floor and **Hot streak** on the
home screen lets you take one along on the next trip.

Eight of the 24 have to be earned before they can turn up. The **Trick Book** at home shows all of them and what is still missing. The
rules are in [tricks.md](../docs/contracts/tricks.md).

## Two ways down

From your second trip on, you also choose between two ways into each floor. A card shows who is down there, what is odd about the
floor, how dangerous it is in skulls, and what it pays. Rest the mouse on a picture for the details. The dangerous way is the one with a
prize. The rules are in [ways.md](../docs/contracts/ways.md).

## Perks

Trips earn XP, which all goblins share. At home, **Perks** shows what the chosen goblin can buy and wear, and what each
perk does. A goblin takes up to five along, besides the one it starts with. The rules are in
[perks.md](../docs/contracts/perks.md).

## The Hobgoblin

He fights with **Space**. A hero who isn't after him goes down for a while, and **E** takes what they carry. A hunter raises
their weapon before they hit him: press **Space** once it is gold, and the blow does nothing. Most heroes then stumble, and
**Space** knocks them out. He holds a weapon and a shield, shown below the sack, which make both moves better. The rules are
in [hobgoblin.md](../docs/contracts/hobgoblin.md).

## Raids

At 100 Heat heroes come for their loot, and no trip starts until you have defended your stash. **Defend** opens the
preparation, without a time limit:

- **Traps:** pick one for each place. Another click pays with gold instead of its part, and one more takes it away.
- **Bait** lies in the decoy vault. Raiders who find enough of it go home. **Lock** puts something in the lockbox, which
  they never open. **Pack** puts it in the goblin's sack.

In the raid, E at a rope in the wall tunnels sets off its trap. At an empty place, E sets a new trap and Q picks another
kind, while the raiders carry on. The panel at the top shows their morale, the traps, and where everyone is. A raid can be
left and goes on later.

**Practice raid** plays one on a copy of your stash, at any level and with any upgrades. Nothing is lost or won. With little
of your own you borrow some loot for it.

**Cogs** come from clockwork, which **Break down** takes apart for good, and from loose piles in the dungeon. **Burrow** at
home turns them into four upgrades. The rules are in [raid_contracts.md](../docs/contracts/raid_contracts.md).

## Earning goblins

The Sneak, the Hoarder and the Alchemist can go from the start. The Pry-Rat joins after 15 different tunnels, crawled from
one end to the other with any goblin. The home screen counts them. The Hobgoblin joins after the first raid on the
stash, won or lost. The rules are in [unlocks.md](../docs/contracts/unlocks.md).

## Saves and recordings

The game saves by itself. On Windows, saves are in `%APPDATA%\Godot\app_userdata\Loot Goblin's Stash`.

- `game.save` is the current game, and `game.save.bak` the moment before its last change.
- **New game** renames the current game to `game-old.save`. To play it again, close the game, give `game.save` another name, and
  rename `game-old.save` to `game.save`.
- A save from an older version is converted by itself. The file as it was stays beside it, as `game-version-1.save`.

Every run and raid is recorded in the `replays` folder there. To check a recording:

```
dotnet run --project src/LGS.Cli -c Release -- replay <file>
```

## For developers

All rules stay in the `LGS.*` projects under `src/`. This folder only reads keys, draws, and passes on actions.

- `Main` opens the save and switches between `HomeScreen`, `RunScreen`, `RaidSetupScreen` and `RaidScreen`.
- `PerkScreen` buys and equips perks. `PerkText` says what each one does, with numbers from `data/`.
- `StairsPanel` shows the cards to choose from at the stairs: in `StairsScreen` before the first floor, and over the floor just left in
  `RunScreen`. While the player chooses, `StageScreen.Waits` stops the clock. `TrickBook` shows all tricks at home. `TrickText` has the words about tricks,
  and `WayText` those about squads, moods and prizes.
- `StageScreen` is what trips and raids share: keys, camera, tips and the pause menu. It steps a `HeadlessStage` 30 times a second, and
  `Walker` draws the moves in between. `StageScreen.Do` is the only way anything changes. `RunScreen` adds deals and leaving a floor,
  and `RaidScreen` adds `RaidPanel` and `RaidResultPanel`.
- `RaidSetupScreen` changes a `RaidPreparation`, which checks every choice. `BurrowScreen` builds upgrades. `TrapText` has the words about traps.
- `TipBook` has the tips and when each one fits, `TipWindow` shows one, and `SeenTips` remembers in `tips.json`, next to
  the saves, which ones were read.
- `Belt` holds the keys 1 to 5. What the player puts on them is in `keys.json` next to the saves.
- `Skin` turns the `ui.*` pictures into a Godot theme, which every button, panel and scroll bar follows. `Look` has the
  colours and ready-made controls.
- `Stonework` lays the floors and walls from the painted tiles in [tools/tile-maker](../tools/tile-maker/README.md).
- `BodySprite` picks a character's picture by where they go, how, and how far they have walked. `FloorDrawing` draws it, or a plain shape
  for who has no pictures yet. The names are in the [art contract](../docs/contracts/art_manifest_contract.md#characters).
- `FloorDrawing`, `EdgeArrows`, `Hud`, `SackPanel` and `DealPanel` show the state, and `HexPanel` asks which hex to cast. `BurrowDrawing` adds
  ropes, traps and the hoard for raids. `RunReach` and `RaidReach` list what E can do.
- `ItemText` says what items do, with numbers from `data/`.
- The game reads `data/` and `manifests/` from the folder above, or from next to an exported game.

### Words and tips

Keep the words on a screen short: names, numbers and what a key does. Everything else goes in one of three places.

- **A tip**, for something the player has to know once. Add a line to a list in `TipBook`: an id, a title, one or two short
  sentences, and when it fits. Tips in `_atOnce` show right away. Tips in `_whenCalm` wait until nobody hunts the goblin
  and the last tip is at least 8 seconds ago. Tips in `_inRaid` show right away during a raid. Put stars around a key, as in `*Tab*`, to make it stand out.
- **An entry in `ItemText.Use`**, for what an item does. It gives the item its label in the sack and its own tip.
- **`Look.Hint`**, for details that show when the mouse rests on a button or a row.
