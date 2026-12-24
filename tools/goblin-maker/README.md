# Goblin maker

Makes the painted goblin in `game/assets/runtime/goblin-01/char/goblin/`. It works offline and never calls a paid service. It needs
Python 3.13 and `pip install bpy openexr pillow numpy scipy scikit-image`. `bpy` is Blender as a Python package, about 900 MB on disk. It needs
no window and no graphics card.

```
python tools/goblin-maker/goblin.py                all 197 pictures, in about two minutes on 4 cores
python tools/goblin-maker/goblin.py walk dead      only these moves
```

Then follow "Adding art" in the [main README](../../README.md). Which moves and views there are, and how pictures are named, is in the
[art contract](../../docs/contracts/art_manifest_contract.md#characters).

- **From the front he is the art bible's own painting**, `tools/icon-maker/reference/rosetta_01_actors.jpg`. `puppet.py` cuts it into parts
  and moves them.
- **From behind he is a 3D model** in the painting's shapes and brushwork, because the art bible only shows his front. `model.py` builds
  him out of the kit in `shapes.py`, `brushwork.py` cuts his materials out of the painting, `render.py` takes the picture and
  `finish.py` adds the ink lines and brings the colours down to the palette.
- `moves.py` says how he walks, runs, sneaks and carries. Both sides follow it, so change a move there. When a move covers other ground
  than before, change the same number in `game/scripts/BodySprite.cs`.
- `colours.py` has the palette and what both sides share.

## For the next character

- `moves.py`, `colours.py` and `shapes.py` fit anyone on two legs. `foot` says where a foot is, so that it never slides.
- `PARTS` and `COLOURS` in `finish.py` list the model's parts and which palette colours each may use. That keeps skin green and cloth
  brown.
- Walking left, his sack or his knife would hide behind his body. So `render.py` builds him walking to the right and mirrors him, but not
  the light.
