"""The brushwork: stones and ironwork cut out of the art bible's painted dungeon corner, rosetta_02_world_ui.jpg."""
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
from skimage.color import deltaE_ciede2000, rgb2lab
from skimage.segmentation import watershed

ROOT = Path(__file__).resolve().parents[2]
SHEET = ROOT / "tools" / "icon-maker" / "reference" / "rosetta_02_world_ui.jpg"
SWATCHES = {
    name: np.array(list(bytes.fromhex(value[1:])), np.uint8)
    for name, value in json.loads((ROOT / "manifests" / "art" / "palette.json").read_text())["swatches"].items()
}
CORNER = (60, 60, 750, 760)  # where the painted corner is on the sheet
ANGLES = 180

# Things cut out whole, as outlines on the sheet.
CUTOUTS = {
    "sword": [(1061, 185), (1046, 224), (1032, 240), (1016, 251), (1009, 258), (988, 281), (970, 296), (948, 324), (944, 328), (958, 341),
              (965, 345), (962, 357), (953, 360), (946, 348), (927, 335), (889, 372), (887, 385), (873, 388), (861, 380), (860, 364),
              (875, 360), (909, 319), (904, 302), (889, 294), (896, 284), (903, 284), (920, 306), (954, 268), (961, 263), (988, 235),
              (998, 226), (1020, 203)],
    "skull": [(1019, 545), (1028, 520), (1040, 495), (1058, 482), (1072, 480), (1100, 482), (1120, 498), (1131, 520), (1130, 545),
              (1118, 567), (1101, 575), (1094, 565), (1073, 568), (1069, 581), (1050, 582), (1028, 573), (1029, 560)],
    "big gear": [(521 + 49.5 * float(np.cos(a)), 576 + 34 * float(np.sin(a))) for a in np.linspace(0, 6.1, 40)],
    "small gear": [(475 + 41.5 * float(np.cos(a)), 528 + 27 * float(np.sin(a))) for a in np.linspace(0, 6.1, 40)],
}

# One point inside each painted stone, sorted by the way its face looks. The watershed finds the rest of the stone.
# "right" is the wall on the right, which faces down-left. "left" is the wall on the left, which faces down-right.
SEEDS = {
    "right": [(370, 90), (425, 110), (480, 140), (535, 170), (355, 140), (395, 155), (450, 175), (505, 205), (362, 185),
              (420, 197), (475, 235), (545, 265), (372, 235), (445, 270), (505, 290), (565, 330), (355, 270), (400, 285),
              (465, 325), (530, 355), (440, 350), (480, 385), (545, 420), (570, 235), (600, 290), (585, 385), (610, 340)],
    "left": [(145, 165), (265, 110), (305, 145), (120, 215), (165, 200), (300, 195), (330, 180), (145, 260), (250, 248),
             (320, 230), (72, 245), (90, 290), (130, 310), (105, 380), (290, 285), (65, 395)],
    "end": [(28, 345), (28, 395), (28, 440), (25, 500), (180, 590), (260, 620)],
}
SKIP = {"right": {23, 24, 25, 26}, "left": {11, 15}, "end": set()}

# Faces that the watershed cannot tell apart, because no ink line runs between them.
OUTLINES = {
    "floor": [
        [(205, 406), (232, 404), (262, 420), (245, 442), (222, 450), (185, 432)],
        [(310, 410), (355, 404), (382, 422), (355, 447), (325, 445), (300, 425)],
        [(155, 452), (190, 440), (205, 452), (195, 467), (160, 475), (142, 465)],
        [(260, 436), (295, 432), (305, 447), (287, 465), (257, 467), (239, 452)],
        [(205, 462), (235, 459), (266, 475), (252, 492), (225, 500), (187, 487)],
        [(310, 462), (355, 457), (362, 472), (340, 481), (300, 477)],
        [(300, 481), (340, 484), (365, 500), (340, 512), (320, 507), (299, 492)],
        [(247, 512), (275, 496), (300, 495), (319, 510), (310, 530), (280, 539), (255, 530)],
        [(135, 515), (150, 500), (180, 500), (185, 520), (162, 540), (145, 540)],
        [(185, 530), (230, 526), (264, 547), (250, 567), (205, 570), (167, 550)],
        [(320, 530), (352, 525), (380, 542), (360, 556), (325, 557), (300, 547)],
        [(245, 565), (280, 560), (325, 577), (305, 595), (280, 595), (240, 580)],
        [(380, 560), (420, 560), (445, 577), (432, 595), (400, 600), (360, 581)],
        [(305, 595), (345, 585), (390, 602), (372, 622), (340, 635), (305, 617)],
    ],
    "brass": [
        [(349, 517), (366, 506), (389, 517), (386, 525), (461, 552), (480, 565), (459, 575)],
        [(362, 434), (447, 391), (456, 399), (400, 426), (401, 436), (380, 445)],
    ],
    "top": [
        [(352, 55), (378, 38), (392, 36), (428, 52), (430, 60), (400, 75), (365, 66)],
        [(405, 82), (425, 70), (447, 65), (476, 78), (470, 84), (445, 97), (420, 90)],
        [(452, 102), (470, 90), (488, 85), (540, 110), (538, 120), (512, 132), (480, 122)],
        [(518, 140), (540, 127), (558, 122), (590, 135), (590, 142), (560, 155), (540, 150)],
        [(90, 148), (125, 124), (165, 135), (160, 142), (120, 158)],
        [(145, 115), (205, 84), (236, 95), (230, 105), (180, 130)],
    ],
    "dark": [
        [(566, 165), (595, 142), (597, 172), (585, 185), (563, 198)],
        [(598, 222), (630, 205), (632, 232), (612, 248), (596, 260)],
        [(632, 292), (665, 275), (668, 310), (650, 322), (632, 330)],
        [(638, 340), (665, 325), (668, 350), (650, 362), (632, 372)],
        [(636, 385), (664, 372), (668, 395), (640, 418), (632, 418)],
        [(638, 432), (668, 418), (672, 452), (632, 478), (630, 460)],
        [(630, 492), (668, 468), (676, 478), (670, 508), (640, 522), (627, 520)],
    ],
    "end": [
        [(84, 148), (118, 162), (122, 190), (110, 196), (84, 186)],
        [(12, 228), (45, 240), (52, 268), (18, 260)],
        [(12, 280), (50, 300), (54, 325), (14, 308)],
    ],
}


def linear(x):
    return np.where(x <= 0.04045, x / 12.92, ((x + 0.055) / 1.055) ** 2.4)


def reach(mask, middle):
    """How far a shape reaches from its middle, in every direction."""
    angles = np.arange(ANGLES) * 2 * np.pi / ANGLES
    steps = np.arange(0, max(mask.shape), 0.5)
    y = middle[1] + np.sin(angles)[:, None] * steps
    x = middle[0] + np.cos(angles)[:, None] * steps
    inside = nd.map_coordinates(mask.astype(float), [y, x], order=1) > 0.5
    found = np.where(inside.all(1), len(steps) - 1, np.argmin(inside, 1)) * 0.5
    return nd.gaussian_filter1d(np.maximum(found, 1), 1.5, mode="wrap")


class Stone:
    """One painted stone: where its middle is on the sheet, how far it reaches, and how light it is."""

    def __init__(self, picture, mask):
        y, x = np.nonzero(mask)
        self.middle = (x.mean(), y.mean())
        self.reach = reach(mask, self.middle)
        self.mean = picture[mask].mean(0)
        self.size = mask.sum()


class Painting:
    def __init__(self):
        whole = Image.open(SHEET).convert("RGB")
        self.cutouts = {}
        for name, outline in CUTOUTS.items():
            sheet = Image.new("L", whole.size)
            ImageDraw.Draw(sheet).polygon(outline, fill=255)
            box = sheet.getbbox()
            self.cutouts[name] = (np.asarray(whole.crop(box)).astype(np.float32) / 255, np.asarray(sheet.crop(box)) > 127)
        self.picture = np.asarray(Image.open(SHEET).convert("RGB").crop(CORNER)).astype(np.float32) / 255
        self.stones = {kind: [] for kind in ("right", "left", "end", "floor", "top", "dark", "brass")}
        labels, kinds = self._segment()
        counts = {}
        for number, kind in enumerate(kinds, 1):
            at = counts[kind] = counts.get(kind, -1) + 1
            mask = labels == number
            if at not in SKIP[kind] and mask.sum() > 60:
                self.stones[kind].append(Stone(self.picture, nd.binary_erosion(mask)))
        for kind, outlines in OUTLINES.items():
            for outline in outlines:
                sheet = Image.new("1", (self.picture.shape[1], self.picture.shape[0]))
                ImageDraw.Draw(sheet).polygon(outline, fill=1)
                self.stones[kind].append(Stone(self.picture, np.asarray(sheet)))

    def _segment(self):
        light = nd.gaussian_filter(self.picture @ np.array([0.3, 0.59, 0.11]), 1)
        lines = nd.black_tophat(light, size=(15, 15))
        marks, kinds = np.zeros(light.shape, int), []
        yy, xx = np.ogrid[: light.shape[0], : light.shape[1]]
        for kind, points in SEEDS.items():
            for x, y in points:
                kinds.append(kind)
                marks[(xx - x) ** 2 + (yy - y) ** 2 <= 16] = len(kinds)
        ink, _ = nd.label(((lines > 0.09) | (light < 0.10)) & (marks == 0))
        big = np.bincount(ink.ravel()) > 25
        big[0] = False
        marks[big[ink]] = len(kinds) + 1
        # Also a mark in the gaps between seeds that would otherwise leak: the torch, the grate and the moss corner.
        for x, y in [(233, 180), (205, 260), (195, 215), (200, 360), (345, 330), (320, 340), (100, 260), (105, 315)]:
            marks[(xx - x) ** 2 + (yy - y) ** 2 <= 30] = len(kinds) + 1
        found = watershed(lines + 0.5 * (light < 0.13), marks)
        labels = np.zeros_like(found)
        for number in range(1, len(kinds) + 1):
            parts, _ = nd.label(nd.binary_opening(found == number, iterations=2))
            if parts.any():
                largest = np.bincount(parts.ravel())[1:].argmax() + 1
                labels[nd.binary_fill_holes(parts == largest)] = number
        return labels, kinds

    def sample(self, x, y):
        return np.stack([nd.map_coordinates(self.picture[..., c], [y, x], order=1, mode="nearest") for c in range(3)], -1)


def snapper(names, steps=32):
    """A table from any colour to the nearest of the named palette colours."""
    grid = (np.arange(steps) + 0.5) / steps
    colours = np.stack(np.meshgrid(grid, grid, grid, indexing="ij"), -1).reshape(-1, 3)
    lab = rgb2lab(colours[None])[0]
    swatches = np.array([SWATCHES[name] for name in names])
    targets = rgb2lab(swatches[None] / 255.0)[0]
    away = np.stack([deltaE_ciede2000(lab, np.broadcast_to(t, lab.shape)) for t in targets], 1)
    table = swatches[away.argmin(1)].reshape(steps, steps, steps, 3)

    def snap(colour):
        at = (np.clip(colour, 0, 0.9999) * steps).astype(int)
        return table[at[..., 0], at[..., 1], at[..., 2]]

    return snap
