# UI maker

Draws the frames, buttons, bars and sack cloth in `game/assets/runtime/ui-01/ui/`. It works offline and never calls a
paid service. It needs Python 3, Pillow and numpy (`pip install pillow numpy`).

```
python tools/ui-maker/ui.py
```

It writes all 24 pictures. Then follow "Adding art" in the [main README](../../README.md).

- The border of the sack is cut from the burlap on `tools/icon-maker/reference/rosetta_02_world_ui.jpg`. The rest is
  drawn by the script.
- Every pixel is one of the 30 palette colours. The lists at the top of `ui.py` say which colours make up each material.
- Most pictures are frames that fit any size: their edges stay as they are and their middle repeats. How wide the edges
  are is `slice` in `manifests/art/art-classes.json`: left, top, right, bottom. When you change an edge in `ui.py`,
  change it there too.
- A sack square is 48 px. The middle of `squares`, `pocket` and `potions` is exactly one square, so that one picture
  covers a grid of any size.
- `sack/strain` holds only the red stitches. The game lays it over `sack/panel` when the sack can tear.

A picture painted by hand or by another tool can replace any of these: give it the same name and keep the `slice`.
