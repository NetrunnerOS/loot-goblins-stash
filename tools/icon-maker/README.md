# Icon maker

Makes the item icons in `game/assets/runtime/batch-*/item/icon/`. It works offline and never calls a paid service.
It needs Python 3 and Pillow (`pip install pillow`).

1. Describe the item in `DETAILS` in `icons.py`, then run `python icons.py prompts` to write its prompt to `prompts/`.
2. Paste the prompt into the Gemini app with `reference/rosetta_02b_icons_crop.png` attached. Save the picture as
   `raw/NNN.png`, named after the item number.
3. Run `python icons.py finish`. It cuts out the background, scales the picture to 48 px per sack square, snaps it to the
   palette, draws the 2 px outline and writes the icon to `finished/`. That folder is not committed.
4. If a background-coloured patch inside the item turns see-through, add the item to `SOLID` and run step 3 again.
5. Copy the icon into a batch folder and follow "Adding art" in the [main README](../../README.md).

`python review_sheet.py . sheet.png 001,002` puts up to ten finished icons next to their raw pictures. It uses the Arial
font, so it needs Windows or another system that has it.

`raw/` and `prompts/` hold the 101 icons of batches 01 to 05. The pictures are screen captures of Gemini's results, not
original downloads, so they do not belong in `game/assets/source/`. `DETAILS` can be ahead of them while new icons are made.
