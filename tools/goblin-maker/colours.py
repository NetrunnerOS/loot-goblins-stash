"""The 30 palette colours, and how a small picture is brought down to them."""
import json
from functools import lru_cache
from pathlib import Path

import numpy as np
from scipy import ndimage as nd
from skimage.color import deltaE_ciede2000, rgb2lab

ROOT = Path(__file__).resolve().parents[2]
SWATCHES = {
    name: np.array(list(bytes.fromhex(value[1:])), np.uint8)
    for name, value in json.loads((ROOT / "manifests" / "art" / "palette.json").read_text())["swatches"].items()
}
INK = SWATCHES["ink_primary"]

# Curses and alchemy have their own colours, so nothing on the goblin may use them.
EVERYDAY = tuple(name for name in SWATCHES if name not in ("curse_violet_dark", "curse_violet_glow", "alchemy_acid_green"))
STEPS = 32
PLUS = nd.generate_binary_structure(2, 1)


@lru_cache(None)
def table(names):
    """The nearest of these colours for a grid of all colours."""
    grid = (np.arange(STEPS) + 0.5) / STEPS
    every = rgb2lab(np.stack(np.meshgrid(grid, grid, grid, indexing="ij"), -1).reshape(1, -1, 3))[0]
    allowed = np.array([value for name, value in SWATCHES.items() if name in names])
    apart = [deltaE_ciede2000(every, np.broadcast_to(lab, every.shape)) for lab in rgb2lab(allowed[None] / 255.0)[0]]
    return allowed[np.argmin(apart, 0)].reshape(STEPS, STEPS, STEPS, 3)


def snap(colour, names=EVERYDAY):
    red, green, blue = np.moveaxis((np.clip(colour, 0, 0.9999) * STEPS).astype(int), -1, 0)
    return table(tuple(names))[red, green, blue]


def calm(picture, solid):
    """Evens out neighbours of nearly the same colour, so that cloth does not turn to noise."""
    total, weight = np.zeros_like(picture), np.zeros(solid.shape)
    for shift in np.ndindex(3, 3):
        by = (shift[0] - 1, shift[1] - 1)
        near = np.roll(picture, by, (0, 1))
        alike = np.exp(-((near - picture) ** 2).sum(-1) / (2 * 0.055 ** 2)) * np.roll(solid, by, (0, 1))
        total += near * alike[..., None]
        weight += alike
    return total / np.maximum(weight, 1e-6)[..., None]


def sharpen(picture, solid, blur, amount):
    soft = nd.gaussian_filter(picture, (blur, blur, 0))
    soft /= np.maximum(nd.gaussian_filter(solid.astype(float), blur), 0.01)[..., None]
    return np.clip(picture + amount * (picture - soft), 0, 1) * solid[..., None]


def outlined(colour, solid):
    """The finished picture, with an ink line around it."""
    out = np.zeros((*solid.shape, 4), np.uint8)
    out[solid] = np.dstack([colour, np.full(solid.shape, 255, np.uint8)])[solid]
    out[nd.binary_dilation(solid, PLUS) & ~solid] = (*INK, 255)
    return out
