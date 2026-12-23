# Effect overlays (effects-01)

Transparent pictures drawn over an item or character while an effect is active, so the
sprite underneath never changes. They use only the game palette.

## Items: `fx/item`

`__WxH` is the size in sack squares (48 px each).

- `cursed-back-N` goes behind the item and `cursed-front-N` in front. Swap N between 1 and 2
  to make the fire flicker. Made for the five shapes cursed items come in.
- `shattered`, `battle-worn`, `blood-drip` and the `wrap-*` files go on top, centred, and must be
  clipped to the item's outline.
- `masterwork`, `grid-lock` and `royal` go on top, centred, unclipped.
- Use `2x2` when both sides of the item are at least two squares, otherwise `1x1`.

## Characters: `fx/actor`

96x96, lined up with the 96x96 goblin canvas. `haste`, `pinned`, `scalded` and `cleansed` go
behind the character and the rest in front.

## Overhead markers: `fx/marker`

48x48, floating above a head. `suspicious` and `hunting` match the hero alert levels.
