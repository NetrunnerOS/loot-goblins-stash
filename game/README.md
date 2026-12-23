# The game

A first playable version in plain shapes (M1.10). It has no sound, animation or final art yet.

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
| Tab | The sack: drag items to move them, R turns them, drag them out to drop them, right-click to eat or drink |
| R | Flip a cursed hourglass, also with the sack closed |
| Space | Stab |
| M | Mend the sack with a Sinew-and-Needle Kit |
| B | Bribe a monster, or trade with Barnaby |
| Mouse wheel | Zoom |
| Esc | Pause, or close an open panel |
| F1 | Show or hide the keys |

The ring around the goblin is how far it can be heard. The bar over a hero is their suspicion: "?" means they are
suspicious and "!" means they are after you. The game goes on while the sack is open.

## Saves and recordings

The game saves by itself. On Windows, saves are in `%APPDATA%\Godot\app_userdata\Loot Goblin's Stash`. Every run is
recorded in the `replays` folder there. To check a recording:

```
dotnet run --project src/LGS.Cli -c Release -- replay <file>
```

## For developers

All rules stay in the `LGS.*` projects under `src/`. This folder only reads keys, draws, and passes on actions.

- `Main` opens the save and switches between `HomeScreen` and `RunScreen`.
- `RunScreen` steps `HeadlessRun` 30 times a second, and `Walker` draws the moves in between. `RunScreen.Do` is the only way anything changes.
- `FloorDrawing`, `Hud`, `SackPanel` and `DealPanel` show the state. `Reach` lists what E can do.
- The game reads `data/` and `manifests/` from the folder above, or from next to an exported game.
