# Tile maker

Paints the floors, walls and room props in `game/assets/runtime/tiles-01/env/`. It works offline and never calls a paid
service. It needs Python 3 and `pip install pillow numpy scipy scikit-image`.

```
python tools/tile-maker/tiles.py             all 597 pictures, in under half a minute
python tools/tile-maker/tiles.py f1 prop     only these: f1 to f4, and prop for what looks the same on every floor
```

Then follow "Adding art" in the [main README](../../README.md).

- **The brushwork comes from the art bible.** `painting.py` finds the single stones, cogs, the skull and the sword in the
  painted dungeon corner on `tools/icon-maker/reference/rosetta_02_world_ui.jpg`.
- `brush.py` fits those stones into floors, walls and pillars at five times the game's size, then shrinks them. Every
  pixel becomes one of the 30 palette colours.
- `tiles.py` has one class per theme: its stone colours, how ragged its walls are, and what lies on its floor. Change a
  theme there.

| Theme | Floors | Look |
|---|---|---|
| `f1` | 1 to 3 | Wet, mossy field stone |
| `f2` | 4 to 6 | Square brown stone, brass bands, and cogs under the floor |
| `f3` | 7 to 9 | Cracked grey slabs, ash, bones, and rows of skulls in the walls |
| `f4` | 10 to 12 | Dark polished slabs with gold lines, pale marble walls with a gold band |

## The pieces

`game/scripts/Stonework.cs` lays them, and `src/LGS.Goblins/WallPlan.cs` decides how high each wall is. A tile is a diamond
of 64 x 32 px. "Left" walls stand on its upper left side and "right" walls on its upper right side.

| Key after `env.f1.` | What |
|---|---|
| `floor.0` to `35` | Rooms and corridors. The pattern repeats every 6 tiles, number = 6 × row + column |
| `vent`, `culvert`, `canal`, `rafters`, each `.0` to `8` | Tunnels and hidden passages. They repeat every 3 tiles |
| `wall.tall.left.0` to `3` | Walls, also `mid` and `low`, and `right`. They repeat every 4 tiles. `-start` is for a wall whose far end is free |
| `cap.tall.left` | The end of a wall that faces the viewer |
| `edge.left.0` to `3` | The front edge of a floor, where a wall would hide the room |
| `grate.left` | Over the mouth of a vent |
| `door.cracked.left`, `door.bolted.left` | Hidden doors in a wall. `slab.cracked` and `slab.bolted` lie in front of a floor without one |
| `pillar.0` to `2`, `stairs` | What stands or opens in a room |

`env.prop.` holds the dumbwaiter, the signs of a fight, and the shadow along walls, which is the only picture with
see-through pixels.

There is no fire in the walls on purpose: in the rules only the heroes' light gives the goblin away, so a painted torch
would mislead.
