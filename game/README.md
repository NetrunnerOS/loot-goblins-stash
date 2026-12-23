# The game

A first playable version (M1.10). Items, panels, buttons and bars have their art. Characters and rooms are still plain
shapes, and there is no sound yet.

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
| E | Pick up, open, call the dumbwaiter, leave. Leaving a floor asks for a second press. |
| Q | Choose something else in reach |
| Tab | The sack: drag items to move them, R turns them, drag them out to drop them, right-click to eat or drink. Drag wax, silk or Holy Water onto an item to use it there. |
| 1 to 5 | Use the item on that key: eat it, drink it, lay it, or throw it at the mouse. In the sack, point at an item and press a number to put it on that key. |
| R | Flip a cursed hourglass, also with the sack closed |
| Space | Stab |
| M | Mend the sack with a Sinew-and-Needle Kit |
| B | Bribe a monster, or trade with Barnaby |
| E | With Velvet Fingers: steal from a hero who is resting or fighting |
| F | With Snuff-Dart: put out the Mage's light |
| X | With Play Possum: play dead, for as long as you lie still |
| C | With Volatile Recycling: crush something shattered into dust. It takes what the mouse points at in the sack, or else the least valuable thing. |
| Mouse wheel | Zoom |
| Esc | Pause, or close an open panel |
| F1 | Show or hide the keys |

The ring around the goblin is how far it can be heard. The bar over a hero is their suspicion: "?" means they are
suspicious and "!" means they are after you. The small ring at the mouse is where something you throw lands. The game goes on while the sack is open. Red stitches around the sack mean that it can tear.

## Perks

Trips earn XP, which all goblins share. At home, **Perks** shows what the chosen goblin can buy and wear, and what each
perk does. A goblin takes up to five along, besides the one it starts with. The rules are in
[perks.md](../docs/contracts/perks.md).

## Saves and recordings

The game saves by itself. On Windows, saves are in `%APPDATA%\Godot\app_userdata\Loot Goblin's Stash`. Every run is
recorded in the `replays` folder there. To check a recording:

```
dotnet run --project src/LGS.Cli -c Release -- replay <file>
```

## For developers

All rules stay in the `LGS.*` projects under `src/`. This folder only reads keys, draws, and passes on actions.

- `Main` opens the save and switches between `HomeScreen` and `RunScreen`.
- `PerkScreen` buys and equips perks. `PerkText` says what each one does, with numbers from `data/`.
- `RunScreen` steps `HeadlessRun` 30 times a second, and `Walker` draws the moves in between. `RunScreen.Do` is the only way anything changes.
- `Belt` holds the keys 1 to 5. What the player puts on them is in `keys.json` next to the saves.
- `Skin` turns the `ui.*` pictures into a Godot theme, which every button, panel and scroll bar follows. `Look` has the
  colours and ready-made controls.
- `FloorDrawing`, `Hud`, `SackPanel` and `DealPanel` show the state. `Reach` lists what E can do.
- The game reads `data/` and `manifests/` from the folder above, or from next to an exported game.
