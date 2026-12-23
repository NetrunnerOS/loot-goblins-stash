# Effect overlays (effects-01)

Transparent pictures drawn over an item or character while an effect is active, so the
sprite underneath never changes. They use only the game palette.
Pixels are fully on or off, except in the wax coat, which is partly see-through.

## Items: `fx/item`

`__WxH` is the size in sack squares (48 px each).

- `cursed-back-N` goes behind the item and `cursed-front-N` in front. Swap N between 1 and 2
  to make the fire flicker. Made for the five shapes cursed items come in.
- `shattered`, `battle-worn*`, `blood-drip` and the `wrap-*` files go on top, centred, and must be
  clipped to the item's shape.
- `battle-worn` comes plain or with `-rust`, `-blood` or `-rust-blood`. For those three and for
  `wrap-wax`, also leave the item's own outline pixels (`#16141A`) uncovered.
- Wax is two layers. `wrap-wax__cover` is a thin 192x192 coat for every item size, clipped as above.
  `wrap-wax-pour` is the poured wax over it: `__1` for items one square wide, `__2` for wider ones,
  stretched to the item's width. Slide each column of pixels down until it starts at the item's
  own top edge, just inside the outline, so the wax follows the shape. Clip it to the item, keeping
  only the outer outline uncovered.
- `masterwork-1` to `masterwork-4` are a loop, about 190 ms each. They go on top, unclipped.
- `grid-lock` and `royal` go on top, centred, unclipped.
- For the rest, use `2x2` when both sides of the item are at least two squares, otherwise `1x1`.

## Characters: `fx/actor`

96x96, lined up with the 96x96 goblin canvas. `pinned`, `scalded` and `cleansed` go
behind the character and the rest in front.

Shadowed has no picture: tint the character with `#1D222B` at 50%, clipped to its shape.

## Overhead markers: `fx/marker`

48x48, floating above a head. `suspicious` and `hunting` match the hero alert levels.
`haste` marks a sped-up character.
