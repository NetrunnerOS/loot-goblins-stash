"""Draws the frames, buttons and bars of Loot Goblin's Stash. Runs offline: it never calls an API or costs money.

  python ui.py    writes every picture into game/assets/runtime/ui-01/

The burlap comes from the right half of the reference sheet, rosetta_02_world_ui.jpg. Everything else is drawn
here. Every pixel is one of the 30 palette colours. Needs Pillow and numpy.
"""
import json
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game" / "assets" / "runtime" / "ui-01"
SHEET = ROOT / "tools" / "icon-maker" / "reference" / "rosetta_02_world_ui.jpg"
SWATCHES = {
    name: tuple(bytes.fromhex(value[1:]))
    for name, value in json.loads((ROOT / "manifests" / "art" / "palette.json").read_text())["swatches"].items()
}

SQUARE = 48  # one sack square, as big as the item icons

# From dark to light: a colour, and the lightness from which it is used. Materials are around 50.
BURLAP = [("ink_secondary", 0), ("burlap_dark", 24), ("burlap_mid", 40), ("burlap_highlight", 58)]
OAK = [("ink_secondary", 0), ("burlap_dark", 28), ("mimic_oak", 42), ("burlap_mid", 64), ("burlap_highlight", 80)]
LIGHT_OAK = [("burlap_dark", 0), ("mimic_oak", 26), ("burlap_mid", 42), ("burlap_highlight", 64), ("torch_amber", 86)]
DARK_OAK = [("ink_primary", 0), ("ink_secondary", 28), ("burlap_dark", 42), ("mimic_oak", 66)]
BRASS = [("burlap_dark", 0), ("tarnished_brass", 34), ("hoard_gold", 62), ("highlight_ivory", 88)]
IRON = [("ink_secondary", 0), ("rusted_iron", 28), ("slate_stone_light", 48), ("steel_highlight", 72)]
SLATE = [("ink_secondary", 0), ("slate_stone_mid", 34), ("slate_stone_light", 74)]
TEAL = [("slate_shadow_deep", 0), ("f1_canal_teal", 38), ("f1_cistern_moss", 72)]
OLIVE = [("ink_secondary", 0), ("goblin_olive_dark", 36), ("goblin_olive_mid", 70)]


# --- painting ---------------------------------------------------------------------------------------------------

def blank(height, width):
    return np.zeros((height, width, 4), np.uint8)


def paint(picture, where, colour):
    picture[where] = (*SWATCHES[colour], 255)


def shade(light, ramp):
    """Turns a field of lightness into palette colours."""
    picture = blank(*light.shape)
    for colour, start in ramp:
        paint(picture, light >= start if start else np.ones(light.shape, bool), colour)
    return picture


def blur(field, across, along):
    """Blurs by a different amount down and sideways. The edges wrap around, so tiles stay tiles."""
    for axis, amount in ((0, across), (1, along)):
        if amount > 0:
            size = field.shape[axis]
            offsets = np.minimum(np.arange(size), size - np.arange(size))
            kernel = np.exp(-0.5 * (offsets / amount) ** 2)
            spectrum = np.fft.fft(kernel / kernel.sum())
            shape = (-1, 1) if axis == 0 else (1, -1)
            field = np.real(np.fft.ifft(np.fft.fft(field, axis=axis) * spectrum.reshape(shape), axis=axis))
    return field


def noise(height, width, across, along, seed):
    field = blur(np.random.default_rng(seed).normal(size=(height, width)), across, along)
    return (field - field.mean()) / field.std()


def grain(height, width, seed):
    """Wood, with the grain running sideways."""
    return 51 + noise(height, width, 0.6, 9, seed) * 7 + noise(height, width, 2.5, 20, seed + 1) * 4


def tiled_grain(height, width, side, seed):
    """Wood whose middle repeats, for a picture whose outer pixels at the left and right never do."""
    middle = width - 2 * side
    return grain(height, middle, seed)[:, (np.arange(width) - side) % middle]


def weave(height, width, seed):
    """Coarse cloth: threads going over and under each other."""
    y, x = np.mgrid[:height, :width]
    threads = np.where((x % 4 < 2) ^ (y % 4 < 2), 1.0, -1.0)
    return 50 + threads * 2.5 + noise(height, width, 9, 9, seed) * 2.2 + noise(height, width, 0.6, 0.6, seed + 1) * 2


def grow(mask, by):
    for _ in range(by):
        wide = np.pad(mask, 1)
        mask = wide[1:-1, 1:-1] | wide[:-2, 1:-1] | wide[2:, 1:-1] | wide[1:-1, :-2] | wide[1:-1, 2:]
    return mask


def depth(height, width):
    """How many pixels each pixel is from the nearest side."""
    y, x = np.mgrid[:height, :width]
    return np.minimum(np.minimum(y, height - 1 - y), np.minimum(x, width - 1 - x))


def lit(height, width):
    """+1 on the half that faces the torch at the top left, -1 on the other half."""
    y, x = np.mgrid[:height, :width]
    return np.where(np.minimum(y, x) <= np.minimum(height - 1 - y, width - 1 - x), 1, -1)


def cut_corners(picture, size):
    """Takes a small step off each corner, so that nothing looks like a plain rectangle."""
    height, width = picture.shape[:2]
    y, x = np.mgrid[:height, :width]
    away = np.minimum(y, height - 1 - y) + np.minimum(x, width - 1 - x)
    picture[away < size] = 0
    edge = (away >= size) & (away < size + 2)
    paint(picture, edge, "ink_primary")


def stamp(picture, top, left, part):
    height, width = part.shape[:2]
    under = picture[top:top + height, left:left + width]
    seen = part[..., 3] > 0
    under[seen] = part[seen]


def nail(ramp=BRASS):
    head = shade(np.array([[0, 90, 60, 0], [90, 70, 50, 20], [60, 50, 40, 10], [0, 20, 10, 0]]), ramp)
    head[[0, 0, 3, 3], [0, 3, 0, 3]] = 0
    return head


def thread(length, colour="burlap_highlight", dash=8, gap=4):
    """A row of stitches with a shadow under it, 3 px high."""
    x = np.arange(length)
    sewn = (x + gap // 2) % (dash + gap) >= gap
    row = blank(3, length)
    paint(row[0:1], sewn[None], colour)
    paint(row[1:2], sewn[None], "burlap_mid" if colour == "burlap_highlight" else colour)
    paint(row[2:3], sewn[None], "ink_secondary")
    return row


# --- the sack ---------------------------------------------------------------------------------------------------

RIM = 24    # the wavy border of the burlap, without its outline
REPEAT = 96  # the border repeats every two squares
SEAM = 16   # how far in the border is sewn


def lightness(rgb):
    part = rgb / 255
    part = np.where(part <= 0.04045, part / 12.92, ((part + 0.055) / 1.055) ** 2.4)
    luminance = part @ np.array([0.2126729, 0.7151522, 0.0721750])
    return np.where(luminance > 0.008856, 116 * np.cbrt(luminance) - 16, 903.3 * luminance)


def reference_burlap():
    """Lightness of the burlap on the reference sheet at game size, 0 outside it."""
    sheet = Image.open(SHEET).convert("RGB").crop((784, 110, 1384, 700)).resize((240, 236), Image.LANCZOS)
    rgb = np.asarray(sheet, float)
    cloth = (lightness(rgb) > 16) & (rgb[..., 0] > rgb[..., 2] + 6)
    solid = blur(cloth.astype(float), 1, 1) > 0.5
    rows, columns = np.where(solid.any(1))[0], np.where(solid.any(0))[0]
    return np.where(cloth, lightness(rgb), 0)[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1]


def blend_end(strip, end, profile, over=8):
    """Fades one end of a strip into a profile, so that any two ends fit together."""
    for i in range(over):
        share = (over - i) / (over + 1)
        column = i if end == "start" else -1 - i
        strip[:, column] = strip[:, column] * (1 - share) + profile * share


def burlap_panel():
    """The border is cut from the reference sheet and made to repeat. The middle is woven here."""
    cloth = reference_burlap()

    # Each side is turned so that the rows go from the outside in. Items on the sheet limit which parts are usable.
    turns = {
        "top": (cloth, (34, 120), slice(60, 100)),
        "bottom": (cloth[::-1], (40, 120), slice(80, 150)),
        "left": (cloth.T, (44, 130), slice(90, 150)),
        "right": (cloth[:, ::-1].T, (36, 110), slice(90, 150)),
    }
    ends = {side: np.median(turned[:RIM, plain], 1) for side, (turned, _, plain) in turns.items()}
    size = REPEAT + 2 * RIM
    light = np.zeros((size, size))
    light[RIM:-RIM, RIM:-RIM] = weave(REPEAT, REPEAT, 1)
    for side, (turned, starts, _) in turns.items():
        parts = []
        for start in starts:
            part = turned[:RIM, start:start + REPEAT // 2].copy()
            blend_end(part, "start", ends[side])
            blend_end(part, "end", ends[side])
            parts.append(part)
        strip = np.concatenate(parts, 1)
        view = {"top": light, "bottom": light[::-1], "left": light.T, "right": light[:, ::-1].T}[side]
        view[:RIM, RIM:-RIM] = strip
    for vertical in ("top", "bottom"):
        for sideways in ("left", "right"):
            flip = (slice(None, None, 1 if vertical == "top" else -1), slice(None, None, 1 if sideways == "left" else -1))
            corner = cloth[flip][:RIM, :RIM].copy()
            blend_end(corner, "end", ends[vertical])
            blend_end(corner.T, "end", ends[sideways])
            light[flip][:RIM, :RIM] = corner

    solid = light > 18
    inside = depth(size, size)

    # Folds stay at the edge. Further in, the border takes on the lightness of the middle.
    local = blur(np.where(solid, light, 48), 6, 6)
    share = np.clip((inside - 7) / 12, 0, 1) * (inside < RIM)
    light = np.where(solid, light - (local - 50) * share, 0)
    light = np.where(solid & (inside < RIM), np.maximum(light, 26), light)

    # The thread pulls the cloth down into a groove.
    light = np.where(solid, light - 16 * np.exp(-(((inside - SEAM) / 2.5) ** 2)), 0)

    picture = np.pad(shade(light, BURLAP), ((2, 2), (2, 2), (0, 0)))
    solid = np.pad(solid, 2)
    picture[~solid] = 0
    paint(picture, grow(solid, 2) & ~solid, "ink_primary")
    sew_around(picture, SEAM, "burlap_highlight")
    return picture


def sew_around(picture, inset, colour):
    """Stitches along all four sides. Only between the corners, so they meet when the picture repeats."""
    size = picture.shape[0]
    start, length = RIM + 2, size - 2 * (RIM + 2)
    row = thread(length, colour)
    column = row.transpose(1, 0, 2)
    stamp(picture, inset, start, row)
    stamp(picture, size - inset - 3, start, row)
    stamp(picture, start, inset, column)
    stamp(picture, start, size - inset - 3, column)
    knot = shade(np.full((3, start - inset - 2), 60.0), [(colour, 0)])
    paint(knot[2:], np.ones(knot[2:].shape[:2], bool), "ink_secondary")
    for turned in (picture, picture.transpose(1, 0, 2)):
        for top in (inset, size - inset - 3):
            stamp(turned, top, inset, knot)
            stamp(turned, top, size - inset - knot.shape[1], knot)


def strained_seam():
    """Lies over the burlap when the sack is close to tearing."""
    picture = blank(*burlap_panel().shape[:2])
    sew_around(picture, SEAM, "royal_crimson")
    sew_around(picture, SEAM - 7, "royal_crimson")
    return picture


def squares(ramp, seed, line, rim):
    """A piece of cloth divided into sack squares. The middle is exactly one square, so it repeats."""
    size = SQUARE + 2 * rim
    middle = shade(weave(SQUARE, SQUARE, seed), ramp)
    picture = blank(size, size)
    at = np.arange(size) - rim
    picture[:] = middle[np.ix_(at % SQUARE, at % SQUARE)]
    dashes = (np.arange(size) - rim + 1) % 6 < 4
    for i in np.where((at % SQUARE == 0) & (at >= 0) & (at < SQUARE + 1))[0]:
        paint(picture[i:i + 1], dashes[None], line)
        paint(picture[:, i:i + 1], dashes[:, None], line)
    return picture


def sack_squares():
    picture = squares(BURLAP, 5, "burlap_dark", 4)
    far = depth(*picture.shape[:2])
    paint(picture, far < 2, "burlap_dark")
    paint(picture, (far == 2) & (lit(*far.shape) > 0), "ink_secondary")
    return picture


def patch(ramp, seed, line, stitches):
    """A piece of other cloth, sewn onto the sack."""
    picture = squares(ramp, seed, line, 8)
    size = picture.shape[0]
    far = depth(size, size)
    paint(picture, far < 2, "ink_primary")
    across = (np.arange(size) - 8) % 8 < 3
    for turned in (picture, picture.transpose(1, 0, 2)):
        for rows in (slice(1, 5), slice(size - 5, size - 1)):
            paint(turned[rows], np.repeat(across[None], 4, 0), stitches)
    corner = np.minimum(np.arange(size), size - 1 - np.arange(size))
    picture[(corner[:, None] < 6) & (corner[None] < 6)] = (*SWATCHES[ramp[1][0]], 255)
    paint(picture, far < 1, "ink_primary")
    return picture


# --- panels, buttons and bars -----------------------------------------------------------------------------------

def board(size, side, wood, corner):
    """A dark lining in an oak frame. With a corner size, brass brackets hold the frame together."""
    far = depth(size, size)
    y, x = np.mgrid[:size, :size]
    picture = blank(size, size)
    paint(picture, far >= 0, "ink_secondary")
    sideways = np.minimum(y, size - 1 - y) <= np.minimum(x, size - 1 - x)
    planks = tiled_grain(size, size, side, 21)
    light = np.where(sideways, planks, planks.T)
    light = light + np.where(far == 2, 22, 0) * lit(size, size) - np.where(far == wood + 1, 18, 0) * lit(size, size)
    frame = (far >= 2) & (far < wood + 2)
    picture[frame] = shade(light, OAK)[frame]
    paint(picture, (far < 2) | (far == wood + 2) | (far == wood + 3), "ink_primary")
    paint(picture, (far == wood + 4) & (lit(size, size) > 0), "ink_primary")
    cut_corners(picture, 3)
    if corner:
        bracket = brass_bracket(corner, wood + 4)
        for down in (1, -1):
            for right in (1, -1):
                shape = bracket[::down, ::right, 3] > 0
                part = shade(bracket_light(corner, wood + 4, down, right), BRASS)
                part[~shape] = 0
                paint(part, bracket[::down, ::right, 0] == 1, "ink_primary")
                stamp(picture, 0 if down == 1 else size - corner, 0 if right == 1 else size - corner, part)
                near = wood // 2
                stamp(picture, near if down == 1 else size - near - 4, near if right == 1 else size - near - 4, nail(IRON))
    return picture


def brass_bracket(corner, width):
    """Which pixels belong to a bracket at the top left (alpha), and which of them are its outline (1 in red)."""
    y, x = np.mgrid[:corner, :corner]
    shape = ((y < width) | (x < width)) & (y + x >= 3)
    wide = np.pad(shape, 1)
    inner = shape & wide[:-2, 1:-1] & wide[2:, 1:-1] & wide[1:-1, :-2] & wide[1:-1, 2:]
    outline = shape & (~inner | (np.minimum(y, x) < 2) | (y + x < 5))
    picture = blank(corner, corner)
    picture[..., 3] = shape * 255
    picture[..., 0] = outline
    return picture


def bracket_light(corner, width, down, right):
    y, x = np.mgrid[:corner, :corner]
    rim = np.minimum(y, x)
    facing = {(1, 1): 1, (-1, -1): -1}.get((down, right), 0)
    light = 48 + noise(corner, corner, 1.5, 1.5, 30) * 8 + np.where(rim == 2, 22, 0) * (facing if facing else 0.4)
    light = light - np.where(rim >= width - 3, 14, 0) * (facing if facing else 1)
    return light[::down, ::right]


def button(ramp, rim=None, pressed=False, nails=True):
    height, width = 32, 64
    far = depth(height, width)
    planks = tiled_grain(height, width, 8, 41)
    y = np.mgrid[:height, :width][0]
    light = planks + np.where(far == 2, -20 if pressed else 24, 0) * lit(height, width)
    light = light + (np.where(y < 6, -18, 0) if pressed else np.where(y > height - 6, -12, 0))
    picture = shade(light, ramp)
    paint(picture, far < 2, "ink_primary")
    if rim:
        paint(picture, (far == 2) & (lit(height, width) > 0), rim[0])
        paint(picture, (far == 2) & (lit(height, width) < 0), rim[1])
        paint(picture, far == 3, rim[1])
    cut_corners(picture, 2)
    if nails:
        # In the corners, because the middle repeats when a button is higher.
        for top in (4, height - 7):
            for left in (4, width - 7):
                stamp(picture, top, left, shade(np.array([[90, 65, 0], [65, 45, 0], [0, 0, 0]]), BRASS))
                paint(picture[top:top + 3, left:left + 3], np.array([[0, 0, 0], [0, 0, 1], [0, 1, 1]], bool), "ink_secondary")
    return picture


def bar_frame():
    height, width = 20, 48
    far = depth(height, width)
    light = 50 + (tiled_grain(height, width, 8, 51) - 50) * 0.4 + lit(height, width) * 16
    picture = shade(light, IRON)
    paint(picture, far < 1, "ink_primary")
    paint(picture, far >= 3, "ink_primary")
    x = np.mgrid[:height, :width][1]
    trough = far >= 4
    paint(picture, trough, "slate_shadow_deep")
    caps = (np.minimum(x, width - 1 - x) < 7) & (far >= 1)
    picture[caps] = shade(50 + np.where(far == 1, 26, 0) * lit(height, width), BRASS)[caps]
    paint(picture, (np.minimum(x, width - 1 - x) == 7), "ink_primary")
    stamp(picture, 8, 2, nail(IRON))
    stamp(picture, 8, width - 6, nail(IRON))
    cut_corners(picture, 1)
    return picture


def woven_fill():
    y = np.mgrid[:12, :48][0]
    return shade(weave(12, 48, 60) + np.where(y < 2, 12, 0) - np.where(y > 9, 16, 0), BURLAP)


def bar_fill(dark, middle, light):
    height, width = 12, 48
    y = np.mgrid[:height, :width][0]
    picture = blank(height, width)
    paint(picture, y >= 0, middle)
    paint(picture, y >= 9, dark)
    paint(picture, y == 1, light)
    return picture


def striped_fill():
    """For a load that can tear the sack."""
    picture = bar_fill("hobgoblin_ochre_dark", "royal_crimson", "hobgoblin_ochre_mid")
    y, x = np.mgrid[:12, :48]
    paint(picture, ((x + y) % 12 < 5) & (y > 1) & (y < 9), "torch_amber")
    return picture


def belt_slot(filled):
    size = 56
    far = depth(size, size)
    picture = blank(size, size)
    paint(picture, far >= 0, "ink_secondary")
    planks = grain(size, size, 71)
    y, x = np.mgrid[:size, :size]
    leather = np.where(np.minimum(y, size - 1 - y) <= np.minimum(x, size - 1 - x), planks, planks.T)
    leather = leather + np.where(far == 2, 22, 0) * lit(size, size)
    frame = (far >= 2) & (far < 6)
    picture[frame] = shade(leather, OAK if filled else DARK_OAK)[frame]
    paint(picture, (far < 2) | (far == 6), "ink_primary")
    paint(picture, (far == 7) & (lit(size, size) > 0), "ink_primary")
    cut_corners(picture, 3)
    tag = shade(50 + np.where(depth(18, 18) == 2, 22, 0) * lit(18, 18), BRASS if filled else SLATE)
    paint(tag, depth(18, 18) < 2, "ink_primary")
    paint(tag, depth(18, 18) >= 3, "ink_secondary")
    cut_corners(tag, 1)
    stamp(picture, 0, 0, tag)
    return picture


def scroll_track():
    far = depth(32, 12)
    picture = shade(np.where(far < 1, 0, 60.0), [("ink_primary", 0), ("slate_shadow_deep", 30)])
    cut_corners(picture, 1)
    return picture


def scroll_grabber(ramp):
    height, width = 32, 12
    far = depth(height, width)
    light = tiled_grain(width, height, 4, 81).T + np.where(far == 2, 22, 0) * lit(height, width)
    picture = shade(light, ramp)
    paint(picture, far < 2, "ink_primary")
    cut_corners(picture, 1)
    return picture


def stitched_rule():
    return np.pad(thread(SQUARE), ((0, 1), (0, 0), (0, 0)))


PICTURES = {
    "sack/panel": burlap_panel,
    "sack/strain": strained_seam,
    "sack/squares": sack_squares,
    "sack/pocket": lambda: patch(TEAL, 6, "slate_shadow_deep", "f3_ossuary_bone"),
    "sack/potions": lambda: patch(OLIVE, 7, "ink_secondary", "f3_ossuary_bone"),
    "panel/board": lambda: board(104, 20, 8, 20),
    "panel/slim": lambda: board(72, 12, 4, 0),
    "button/normal": lambda: button(OAK),
    "button/hover": lambda: button(LIGHT_OAK, ("torch_amber", "alkahest_amber")),
    "button/pressed": lambda: button(DARK_OAK, pressed=True),
    "button/chosen": lambda: button(OAK, ("hoard_gold", "tarnished_brass")),
    "button/disabled": lambda: button(SLATE, nails=False),
    "bar/frame": bar_frame,
    "bar/health": lambda: bar_fill("hobgoblin_ochre_dark", "royal_crimson", "hobgoblin_ochre_mid"),
    "bar/poison": lambda: bar_fill("curse_violet_dark", "curse_violet_glow", "steel_highlight"),
    "bar/stamina": lambda: bar_fill("goblin_olive_mid", "alchemy_acid_green", "f3_ossuary_bone"),
    "bar/breathless": lambda: bar_fill("slate_shadow_deep", "slate_stone_mid", "slate_stone_light"),
    "bar/sack": woven_fill,
    "bar/load": lambda: bar_fill("slate_stone_mid", "slate_stone_light", "steel_highlight"),
    "bar/load-heavy": lambda: bar_fill("rusted_iron", "alkahest_amber", "torch_amber"),
    "bar/load-tearing": striped_fill,
    "belt/slot": lambda: belt_slot(True),
    "belt/slot-empty": lambda: belt_slot(False),
    "scroll/track": scroll_track,
    "scroll/grabber": lambda: scroll_grabber(OAK),
    "scroll/grabber-hover": lambda: scroll_grabber(LIGHT_OAK),
    "rule/stitch": stitched_rule,
}


def main():
    for name, draw in PICTURES.items():
        path = OUT / "ui" / f"{name}@1x.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(draw()).save(path)
    (OUT / ".gdignore").touch()
    print(f"{len(PICTURES)} pictures in {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
