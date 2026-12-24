# Monster maker

Makes the pictures of the monsters and the Hobgoblin in `game/assets/runtime/monsters-01/`. It works offline.
It needs Python 3 and `pip install numpy scipy scikit-image pillow opencv-python-headless`.

`python make.py` makes everyone, `python make.py barnaby` just one. It writes the pictures and an overview per monster to `out/`,
which is not committed. Then follow "Adding art" in the [main README](../../README.md).

Each monster is a painting that is cut into parts and moved like a puppet:

- `kit.py` cuts, moves and stacks the parts, and turns the result into a sprite in the 30 palette colours. `made_of` holds a part of
  the painting to a few of those colours, so that iron stays grey and skin stays skin.
- `biped.py` has the steps of everyone on two legs. The front foot always moves over the floor at the speed of the walk, so feet
  do not slide.
- One file per monster has its cuts, as polygons in the pixels of the painting.

Barnaby and the Hobgoblin come from the art bible's sheet (`../icon-maker/reference/rosetta_01_actors.jpg`).

The Hobgoblin is made twice, with the shield and without it (`hobgoblin-bare`), because the game shows a shield only when he holds one.
The arm behind the shield is not in the painting, so it is his other arm, mirrored. He always has his club, whatever weapon he holds.

Names: `<who>.<move>.<view>.<number>`. Views are `sw`, `w`, `s`, `nw` and `n`, drawn facing left or straight on. The game mirrors them
for the right. `walk` has 8 pictures for 1.8 m of floor, `stand` has 4 of breathing.
