# Art contract, v0.1

What pictures promise to the game, and what the game promises to pictures. Written in M2.3c, when the goblin was painted. `ArtValidator`
checks single pictures, and `RepoArtTests` checks that none are missing.

## Pictures and keys

The game never names a file. It asks `ArtRegistry` for a key, and `manifests/art/art_manifest.json` says where that picture is. A
picture's path inside its batch is its key: `char/goblin/sneak.walk.sw.0@1x.png` is `char.goblin.sneak.walk.sw.0`. How to add one is in
the [main README](../../README.md#adding-art).

| Field of an entry | What |
|---|---|
| `atlas`, `x`, `y`, `width`, `height` | Which sheet, relative to `game/`, and where on it |
| `pivot` | The spot that is put on the floor or under the mouse, as a share of the width and height from the top left |
| `slice` | For frames of any size: the pixels at the left, top, right and bottom that never repeat |
| `placeholder` | True for a numbered block that stands in for missing art |
| `source`, `sha256` | The finished picture this came from, and its fingerprint |
| `quantizedFrom`, `sourceSha256` | The raw picture, when `art-validate --fix` made the finished one |

- The manifest is version 1 and always has an entry called `missing`, which is shown for a key that does not exist.
- `atlas-pack` writes the manifest and the sheets, and the same pictures always give the same files. Sheets are at most 2048 x 2048 px.
  Nothing is turned, trimmed or scaled. Pictures are 4 px apart, and their edges are copied 2 px outward.
- Sizes, pivots and tolerances for each kind of key are in `manifests/art/art-classes.json`.

## Rules for every picture

- Only `@1x` is used. Pictures are drawn without smoothing.
- Colours come from the 30 in `palette.json`. Pure black and pure white are never allowed.
- Light falls from the top left.
- Effects on items, characters and loot are separate pictures on top (`fx.*`), never painted in.
- `art-validate` warns about colour and outline drift. With `--profile SWAP_FINAL`, the release check, it fails.

## The floor

A tile is 2 m wide on the floor and a diamond of 64 x 32 px on the screen: `x = (gx - gy) * 32`, `y = (gx + gy) * 16`. Walking one metre
moves a body 22.6 px to the side, 11.3 px up or down, or 16 and 8 px along the edges of the tiles.

## Characters

`<who>.<move>.<view>.<number>`, such as `char.goblin.sneak.walk.sw.0`. `game/scripts/BodySprite.cs` picks the picture, and
`FloorDrawing.DrawSprite` puts it on the floor with a shadow under it.

| Who | Canvas | Pivot |
|---|---|---|
| `char.goblin.sneak` | 96 x 96 | 0.5, 0.9, between the feet |
| `char.goblin.hobgoblin`, with a shield in his hand | 128 x 128 | the same |
| `char.goblin.hobgoblin-bare`, without one | 128 x 128 | the same |
| `char.denizen.<name>` | 96 x 96 or 128 x 128 | the same |
| `char.denizen.skitter-queen-vespera` and `char.denizen.sump-warden-murk` | 128 x 128 | 0.5, 0.75, in the middle of all their feet |

**Views.** Pictures show a body that walks to the left of the screen, and the game mirrors them for the right. Someone who walks straight
up or down keeps the side they had before.

| View | Walks | Shows |
|---|---|---|
| `sw` | Down and to the left, along the tiles | Front |
| `w` | Straight left | Front |
| `s` | Straight down | Front |
| `nw` | Up and to the left, along the tiles | Back |
| `n` | Straight up | Back |

**Moves.**

| Move | Pictures | Views | Metres per round | When |
|---|---|---|---|---|
| `walk` | 8 | all 5 | 1.8 | |
| `run` | 8 | all 5 | 2.8 | Sprinting |
| `sneak` | 8 | all 5 | 1.2 | Crouched |
| `heavy` | 8 | all 5 | 1.2 | Carrying more than is safe |
| `stand` | 4 | `sw`, `nw`, `n` | | One breath, 2 seconds |
| `crouch` | 4 | `sw`, `nw`, `n` | | Crouched and still |
| `strain` | 4 | `sw`, `nw`, `n` | | Too heavy and still |
| `dead` | 1 | `sw` | | Playing dead, out of health, or a monster that is beaten or asleep |
| `sap` | 6 | `sw`, `nw` | | The Hobgoblin swings his club. 0 and 1 are the wind-up, which the game skips because the hit counts at once |
| `parry` | 4 | `sw`, `nw` | | The Hobgoblin wards off a blow. 0 raises the shield or arm, 1 holds it there, 2 and 3 take the blow |
| `perch` | 1 | `sw` | | The chandelier of the Carrion Rooks while they are away from it |

- Every body with pictures needs `walk` and `stand`, at least in `sw`. The game shows those when another move is missing, and `sw` when
  another view is missing. A body without any pictures is drawn as a plain shape, so art can come in one body at a time.
- The game picks the number by the metres walked, not by time. That keeps feet from sliding at any speed, as long as the pictures cover
  the metres in the table. The numbers are in `BodySprite.cs` and in `tools/goblin-maker/moves.py`.
- The Carrion Rooks fly. Their `walk` runs by time, one round in 0.6 seconds, also while they hang over one spot. Their `stand` shows
  them on their chandelier.

## Where this differs from the design

- The design has 2 px of ink around characters. The goblin has 1 px, which the `STANDARD` profile allows, because more ink hides
  its hands and feet at this size.
- The Hobgoblin shows his club whatever weapon he holds.
- A monster that is asleep looks the same as one that is beaten. The game writes "asleep" above it.
- All small goblins share the Sneak's pictures until they get their own.
- The sack on the goblin's back always looks full.
