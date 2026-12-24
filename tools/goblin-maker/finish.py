"""Turns a render of the model into a finished picture: ink lines, 96 x 96, and the painting's own browns."""
import numpy as np
import OpenEXR
from scipy import ndimage as nd

from colours import EVERYDAY, INK, SWATCHES, calm, outlined, sharpen, snap

FINE = 4  # the render is this many times the game's size

PARTS = ["trousers", "wraps", "foot", "torso", "belt", "buckle", "pouch", "skirt", "head", "nose", "eye", "mouth", "teeth", "ear",
         "inner ear", "hood", "cape", "cloak", "arm", "sleeve", "arm wraps", "hand", "blade", "guard", "grip", "strap", "sack", "rope",
         "hoard", "sword", "sword guard", "sword grip", "sack rim", "coins"]

# Which palette colours each part may use. Other parts may use all but the magic ones.
DARK_CLOTH = ("ink_primary", "ink_secondary", "burlap_dark", "burlap_mid", "mimic_oak", "rusted_iron")
BURLAP = ("ink_primary", "ink_secondary", "burlap_dark", "burlap_mid", "burlap_highlight", "mimic_oak", "tarnished_brass")
METAL = ("slate_stone_light", "steel_highlight", "f3_spider_silk", "highlight_ivory", "burlap_highlight")
GOLD = ("mimic_oak", "tarnished_brass", "hoard_gold", "torch_amber", "highlight_ivory", "alkahest_amber")
SKIN = ("ink_primary", "goblin_olive_dark", "goblin_olive_mid")
COLOURS = {
    **dict.fromkeys(("head", "ear", "foot", "arm", "hand"), SKIN),
    **dict.fromkeys(("trousers", "torso", "belt", "pouch", "sleeve", "grip"), DARK_CLOTH),
    **dict.fromkeys(("hood", "cape"), (*DARK_CLOTH, "burlap_highlight")),
    **dict.fromkeys(("strap", "sack", "sack rim", "wraps", "arm wraps"), BURLAP),
    **dict.fromkeys(("blade", "sword", "buckle"), METAL),
    **dict.fromkeys(("hoard", "coins"), GOLD),
    "skirt": ("ink_primary", "ink_secondary", "burlap_dark", "mimic_oak", "rusted_iron"),
    "cloak": ("ink_primary", "ink_secondary", "slate_shadow_deep", "slate_stone_mid"),
    "inner ear": (*SKIN, "hobgoblin_ochre_mid", "hobgoblin_ochre_dark", "alkahest_amber"),
    "nose": ("hobgoblin_ochre_mid", "alkahest_amber", "tarnished_brass", "hobgoblin_ochre_dark"),
    "eye": ("torch_amber", "hoard_gold"),
    "teeth": ("f3_ossuary_bone", "burlap_highlight"),
}

# The painting is darker from behind than the model's light makes it.
DARKER = {"hood": 0.80, "cape": 0.72, "cloak": 0.62, "strap": 0.74, "sack": 0.74, "sack rim": 0.72, "trousers": 0.78, "sleeve": 0.8}

FACE = ("eye", "mouth", "teeth")
EDGE = "highlight_ivory"
LEATHER = "mimic_oak"


def number(part, side=0):
    """What the render calls a part. side is -1 or 1 for parts that come in pairs."""
    return PARTS.index(part) * 3 + side + 2


def is_part(numbers, *parts):
    return np.isin(numbers, [number(part, side) for part in parts for side in (-1, 0, 1)])


def read(path):
    """The render's colour, what is solid, which part each pixel is, and how far away it is."""
    layers = {name.split(".", 1)[1]: np.asarray(channel.pixels, np.float32)
              for part in OpenEXR.File(str(path), separate_channels=True).parts for name, channel in part.channels.items()}
    alpha = layers["Combined.A"]
    solid = alpha > 0.5
    colour = np.stack([layers[f"Combined.{c}"] for c in "RGB"], -1) / np.maximum(alpha, 1e-3)[..., None]
    colour = np.clip(colour / (1 + 0.22 * colour.max(-1, keepdims=True)), 0, None)  # a soft shoulder for bright spots
    colour = np.where(colour <= 0.0031308, 12.92 * colour, 1.055 * np.maximum(colour, 1e-9) ** (1 / 2.4) - 0.055)
    distance = layers["Depth.Z"] if "Depth.Z" in layers else layers["Depth.V"]
    numbers = layers["Object Index.X"] if "Object Index.X" in layers else layers["IndexOB.X"]
    return colour, solid, np.round(numbers).astype(int), np.where(solid, distance, 99)


def ink_lines(solid, numbers, distance):
    """Where one part ends in front of another, or in front of itself."""
    line = np.zeros(solid.shape, bool)
    for axis in (0, 1):
        beside, behind = np.roll(numbers, 1, axis), np.roll(distance, 1, axis)
        gap = np.abs(distance - behind)
        skip = is_part(numbers, *FACE) | is_part(beside, *FACE) | (is_part(numbers, "blade") & is_part(beside, "blade"))
        line |= solid & np.roll(solid, 1, axis) & ~skip & (((numbers != beside) & (gap > 0.02)) | (gap > 0.07))
    return line


def blocks(fine):
    """The fine pixels that make up each pixel of the picture."""
    size = len(fine) // FINE
    return fine.reshape(size, FINE, size, FINE, -1).transpose(0, 2, 1, 3, 4).reshape(size, size, FINE * FINE, -1)


def main_part(numbers, solid):
    """The part that fills most of each pixel. Eyes count for more, because they are small."""
    fine = blocks(numbers)[..., 0]
    best, most = np.zeros(fine.shape[:2], int), np.zeros(fine.shape[:2])
    for n in np.unique(numbers[solid]):
        count = (fine == n).sum(-1) * (1.6 if is_part(n, "eye") else 1)
        best = np.where(count > most, n, best)
        most = np.maximum(most, count)
    return best


def finish(path, knife_on_left):
    colour, solid, numbers, distance = read(path)
    for part, much in DARKER.items():
        colour[is_part(numbers, part)] *= much
    line = ink_lines(solid, numbers, distance)
    wide = nd.binary_dilation(line)
    colour[wide] = colour[wide] * 0.22 + INK / 255 * 0.78

    count = blocks(solid)[..., 0].sum(-1)
    small = (blocks(colour) * blocks(solid)).sum(2) / np.maximum(count, 1)[..., None]
    inside = count >= FINE * FINE * 0.45
    small = calm(sharpen(small * inside[..., None], inside, 0.9, 0.6), inside)

    main = main_part(numbers, solid)
    out = snap(small)
    for part in PARTS:
        here = inside & is_part(main, part)
        out[here] = snap(small[here], COLOURS.get(part, EVERYDAY))
    out[inside & (blocks(line)[..., 0].sum(-1) >= FINE * FINE * 0.55)] = INK

    # A bright edge on the knife, and brown leather on the sword, as painted.
    blade = inside & (is_part(blocks(numbers)[..., 0], "blade").sum(-1) >= 6) & (out.max(-1) > 60)
    out[blade & ~np.roll(blade, 1 if knife_on_left else -1, 1)] = SWATCHES[EDGE]
    red = (out[..., 0] > 120) & (out[..., 1] < 60) & (out[..., 2] < 70)
    out[red] = SWATCHES[LEATHER]
    return outlined(out, inside)
