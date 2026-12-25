# Card maker

Draws the pictures at the stairs in `game/assets/runtime/cards-01/ui/`: tricks, hero heads, moods, prizes and danger marks. It
works offline and never calls a paid service. It needs Python 3, Pillow and numpy (`pip install pillow numpy`).

```
python tools/card-maker/cards.py --sheet cards.png
```

It writes every picture, and with `--sheet` all of them on one sheet to look at. Then follow "Adding art" in the
[main README](../../README.md).

- Each picture is a few simple shapes on a square of 48 units, drawn by a function with the picture's name. Every pixel is one of
  the 30 palette colours.
- Tricks are patches of cloth in the colour of their family: violet for Shadow, red for Racket, brass for Greed and green for Filth.
  `trick-small` has the same ones at half the size, for the screen of a run. Moods are carved in stone, and prizes are medals.
- A new trick, mood or prize needs a function here, and its name in the list below the functions. The game finds the picture by the
  name of the enum: `TrickId.PAPER_SKIN` is `ui.trick.paper-skin`.

A picture painted by hand or by another tool can replace any of these: give it the same name and size.
