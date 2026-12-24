# Monster maker

Makes the pictures of the monsters and the Hobgoblin in `game/assets/runtime/monsters-01/`. It works offline.
It needs Python 3 and `pip install numpy scipy scikit-image pillow opencv-python-headless`.

`python make.py` makes everyone in about a minute, `python make.py barnaby` just one. It writes the pictures and an overview per monster to `out/`,
which is not committed. Then follow "Adding art" in the [main README](../../README.md).

Each monster is a painting that is cut into parts and moved like a puppet:

- `kit.py` cuts, moves and stacks the parts, and turns the result into a sprite in the 30 palette colours. `made_of` holds a part of
  the painting to a few of those colours, so that iron stays grey and skin stays skin. `Pull` moves a limb that is not cut loose, as if
  the painting were rubber.
- `biped.py` has the steps of everyone on two legs. The front foot always moves over the floor at the speed of the walk, so feet
  do not slide.
- `crawler.py` does the same for Vespera and Murk, whose legs move whole.
- One file per monster has its cuts, as polygons in the pixels of the painting. The Ooze swells and leans instead, and the Rooks beat
  their wings.

Barnaby and the front of the Hobgoblin come from the art bible's sheet (`../icon-maker/reference/rosetta_01_actors.jpg`). The others and
his back are in `paintings/`, made in the free Gemini app. Each shows the front and the back of one character on flat magenta, which
`kit.py` cuts away. Some backs were painted facing right. `view(..., mirrored=True)` turns those around.

The Hex-Weaver's purple smoke is left out, because effects are never part of a sprite.

The Hobgoblin is made twice, with the shield and without it (`hobgoblin-bare`), because the game shows a shield only when he holds one.
The arm behind the shield is not in the painting, so it is his other arm, mirrored. He always has his club, whatever weapon he holds.

Names: `<who>.<move>.<view>.<number>`. Views are `sw`, `w`, `s`, `nw` and `n`, drawn facing left or straight on. The game mirrors them
for the right. `walk` has 8 pictures for 1.8 m of floor, `stand` has 4 of breathing, and `dead` is one picture for beaten and asleep.
`make.py` warns when a picture touches the edge of its canvas.
