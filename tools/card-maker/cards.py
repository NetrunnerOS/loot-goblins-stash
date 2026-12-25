"""Draws the pictures on the cards at the stairs: tricks, squads, moods, prizes and danger marks.

  python cards.py                  writes every picture into game/assets/runtime/cards-01/
  python cards.py --sheet FILE     also draws them all on one sheet, to look at

Runs offline: it never calls an API or costs money. Every pixel is one of the 30 palette colours. Needs Pillow and numpy.
"""
import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "game" / "assets" / "runtime" / "cards-01"
SWATCHES = {
    name: tuple(bytes.fromhex(value[1:]))
    for name, value in json.loads((ROOT / "manifests" / "art" / "palette.json").read_text())["swatches"].items()
}
NAMES = list(SWATCHES)
FINE = 8  # shapes are drawn this many times larger, and each pixel takes the colour that covers most of it

INK, DARK, DEEP = "ink_primary", "ink_secondary", "slate_shadow_deep"
SLATE, STONE, STEEL, SILK = "slate_stone_mid", "slate_stone_light", "steel_highlight", "f3_spider_silk"
IVORY, BONE, MARBLE = "highlight_ivory", "f3_ossuary_bone", "f4_vault_marble"
BROWN, TAN, SAND, OAK = "burlap_dark", "burlap_mid", "burlap_highlight", "mimic_oak"
AMBER, GOLD, BRASS, HONEY = "torch_amber", "hoard_gold", "tarnished_brass", "alkahest_amber"
RED, RUST, OCHRE, COPPER = "royal_crimson", "hobgoblin_ochre_dark", "hobgoblin_ochre_mid", "f2_steam_copper"
SKIN, SKIN_DARK, ACID, MOSS = "goblin_olive_mid", "goblin_olive_dark", "alchemy_acid_green", "f1_cistern_moss"
VIOLET, VIOLET_DARK, TEAL = "curse_violet_glow", "curse_violet_dark", "f1_canal_teal"


class Emblem:
    """Shapes on a square of 48 units. Later ones cover earlier ones."""

    def __init__(self):
        self.layer = Image.new("L", (48 * FINE, 48 * FINE), 255)
        self.pen = ImageDraw.Draw(self.layer)

    @staticmethod
    def _at(points):
        return [(x * FINE, y * FINE) for x, y in points]

    def poly(self, colour, *points):
        self.pen.polygon(self._at(points), fill=NAMES.index(colour))
        return self

    def oval(self, colour, x, y, rx, ry=None):
        ry = rx if ry is None else ry
        self.pen.ellipse([(x - rx) * FINE, (y - ry) * FINE, (x + rx) * FINE, (y + ry) * FINE], fill=NAMES.index(colour))
        return self

    def box(self, colour, left, top, right, bottom, round=0):
        self.pen.rounded_rectangle([left * FINE, top * FINE, right * FINE, bottom * FINE], round * FINE, fill=NAMES.index(colour))
        return self

    def line(self, colour, width, *points):
        self.pen.line(self._at(points), fill=NAMES.index(colour), width=int(width * FINE), joint="curve")
        for x, y in (points[0], points[-1]):
            self.oval(colour, x, y, width / 2)
        return self

    def curve(self, colour, width, x, y, r, start, end, ry=None):
        """Part of a ring, from one angle to another. 0 is to the right, and 90 is down."""
        ry = r if ry is None else ry
        steps = np.radians(np.linspace(start, end, 24))
        return self.line(colour, width, *[(x + r * math.cos(a), y + ry * math.sin(a)) for a in steps])

    def star(self, colour, x, y, outer, inner, points=5, turn=-90):
        corners = []
        for i in range(points * 2):
            angle = math.radians(turn + i * 180 / points)
            size = outer if i % 2 == 0 else inner
            corners.append((x + size * math.cos(angle), y + size * math.sin(angle)))
        return self.poly(colour, *corners)

    def pixels(self, size):
        """The palette number of each pixel of a square, 255 for none."""
        big = np.asarray(self.layer.resize((size * FINE, size * FINE), Image.NEAREST))
        cells = big.reshape(size, FINE, size, FINE).transpose(0, 2, 1, 3).reshape(size, size, FINE * FINE)
        counts = np.stack([(cells == i).sum(-1) for i in range(len(NAMES))], -1)
        best = counts.argmax(-1).astype(np.uint8)
        return np.where(counts.sum(-1) * 2 >= FINE * FINE, best, 255)


# --- things that come up more than once -----------------------------------------------------------------------

def goblin(art, x=24, y=26, size=1.0, skin=SKIN, dark=SKIN_DARK, eyes=AMBER):
    """A head with long ears."""
    s = size
    for side in (-1, 1):
        art.poly(dark, (x + side * 6 * s, y - 6 * s), (x + side * 23 * s, y - 11 * s), (x + side * 9 * s, y + 5 * s))
        art.poly(skin, (x + side * 6 * s, y - 5 * s), (x + side * 21 * s, y - 10 * s), (x + side * 9 * s, y + 1 * s))
    art.oval(skin, x, y, 11 * s, 10 * s)
    art.poly(dark, (x - 9 * s, y + 5 * s), (x + 9 * s, y + 5 * s), (x + 4 * s, y + 11 * s), (x - 4 * s, y + 11 * s))
    if eyes:
        for side in (-1, 1):
            art.oval(eyes, x + side * 5 * s, y - 1 * s, 2.6 * s, 2.2 * s)
            art.oval(INK, x + side * 5 * s, y - 1 * s, 1.1 * s)
    return art


def sack(art, x=24, y=28, size=1.0, light=SAND, middle=TAN, dark=BROWN):
    s = size
    art.poly(dark, (x - 6 * s, y - 13 * s), (x + 6 * s, y - 13 * s), (x + 9 * s, y - 19 * s), (x - 9 * s, y - 19 * s))
    art.oval(dark, x, y + 2 * s, 16 * s, 14 * s)
    art.oval(middle, x - 1 * s, y + 1 * s, 14 * s, 12.5 * s)
    art.oval(light, x - 5 * s, y - 3 * s, 6 * s, 5 * s)
    art.line(GOLD, 2.6 * s, (x - 6 * s, y - 12 * s), (x + 6 * s, y - 12 * s))
    return art


def coin(art, x, y, r=5):
    return art.oval(BRASS, x, y, r).oval(GOLD, x - 0.6, y - 0.6, r - 1).oval(AMBER, x - r * 0.25, y - r * 0.25, r * 0.4)


def candle(art, x, base, height, burning=True, wax=IVORY):
    art.box(BONE, x - 5, base - height, x + 5, base, 1)
    art.box(wax, x - 5, base - height, x + 1, base, 1)
    art.poly(wax, (x - 7, base), (x - 5, base - 6), (x + 5, base - 4), (x + 7, base))
    art.line(DARK, 1.6, (x, base - height), (x, base - height - 3))
    if burning:
        top = base - height - 3
        art.oval(HONEY, x, top - 4, 4, 5).poly(HONEY, (x - 3.4, top - 6), (x + 3.4, top - 6), (x, top - 14))
        art.oval(AMBER, x, top - 3, 2.4, 3.4).oval(IVORY, x, top - 2, 1.2, 1.8)
    return art


def cog(art, x, y, r, colour=BRASS, light=GOLD, hole=DARK):
    for i in range(8):
        a = math.radians(i * 45)
        across, along = (-math.sin(a), math.cos(a)), (math.cos(a), math.sin(a))
        art.poly(colour, *[(x + along[0] * d + across[0] * w, y + along[1] * d + across[1] * w) for d, w in
                           ((r * 0.6, -r * 0.24), (r * 1.25, -r * 0.18), (r * 1.25, r * 0.18), (r * 0.6, r * 0.24))])
    return art.oval(colour, x, y, r).oval(light, x - r * 0.12, y - r * 0.12, r * 0.72).oval(hole, x, y, r * 0.34)


def waves(art, colour, x, y, start, end, radii=(8, 13, 18), width=2.6):
    for r in radii:
        art.curve(colour, width, x, y, r, start, end)
    return art


# --- tricks ---------------------------------------------------------------------------------------------------

def paper_skin():
    art = goblin(Emblem(), 24, 25, 1.0, IVORY, BONE, None)
    art.line(INK, 1.8, (17, 23), (21, 25)).line(INK, 1.8, (27, 25), (31, 23))
    return art.poly(RED, (24, 13), (27, 20), (23, 24), (27, 30), (24, 37), (21, 30), (24, 25), (20, 20))


def stolen_map():
    art = Emblem().poly(BONE, (7, 11), (18, 8), (30, 12), (41, 8), (41, 37), (30, 41), (18, 37), (7, 40))
    art.poly(IVORY, (7, 11), (18, 8), (18, 37), (7, 40)).poly(IVORY, (30, 12), (41, 8), (41, 37), (30, 41))
    for x, y in ((11, 33), (15, 28), (20, 26), (25, 28), (29, 25)):
        art.oval(TAN, x, y, 1.6)
    return art.line(RED, 3, (31, 15), (38, 23)).line(RED, 3, (38, 14), (31, 24))


def play_possum():
    art = goblin(Emblem(), 24, 23, 1.0, eyes=None)
    for x in (19, 29):
        art.line(INK, 1.9, (x - 2.4, 19.6), (x + 2.4, 24.4)).line(INK, 1.9, (x + 2.4, 19.6), (x - 2.4, 24.4))
    return art.line(INK, 1.6, (18, 30), (29, 30)).box(RED, 24, 30, 29, 38, 2.4)


def living_shadow():
    art = Emblem().oval(BONE, 24, 22, 17).oval(IVORY, 22, 20, 14)
    goblin(art, 24, 30, 1.0, INK, INK, None)
    return art.poly(AMBER, (16, 27), (22, 30), (17, 31)).poly(AMBER, (32, 27), (26, 30), (31, 31))


def snuff_dart():
    art = candle(Emblem(), 24, 42, 17, burning=False)
    return art.curve(STEEL, 3, 27, 18, 4, 90, 270).curve(STEEL, 3, 25, 10, 4, 90, -90).curve(SILK, 2, 25, 10, 4, 60, -60)


def nobody_home():
    art = Emblem().box(DARK, 9, 7, 35, 43, 3).box(BROWN, 11, 9, 33, 43, 2).box(INK, 14, 12, 33, 43)
    art.poly(TAN, (14, 12), (25, 16), (25, 47), (14, 43)).poly(SAND, (14, 12), (17, 13), (17, 44), (14, 43)).oval(GOLD, 22, 30, 1.8)
    return art.curve(AMBER, 3.4, 36, 15, 6, 190, 400).line(AMBER, 3.4, (39, 20), (36, 25)).oval(AMBER, 36, 31, 2.2)


def quick_feet():
    art = Emblem()
    for y, x in ((14, 5), (22, 3), (30, 6)):
        art.line(IVORY, 2.4, (x, y), (x + 9, y))
    art.poly(BROWN, (18, 7), (30, 7), (30, 26), (43, 32), (43, 41), (18, 41))
    art.poly(TAN, (18, 7), (28, 7), (28, 27), (40, 33), (40, 36), (18, 36)).poly(SAND, (18, 7), (22, 7), (22, 30), (18, 32))
    return art.box(DARK, 17, 37, 44, 41, 1).box(GOLD, 17, 12, 31, 16, 1)


def junk_thrower():
    art = Emblem().curve(IVORY, 2.4, 30, 42, 28, 190, 236).curve(IVORY, 2.4, 32, 44, 22, 196, 236)
    art.poly(OCHRE, (20, 14), (30, 7), (42, 21), (39, 31), (29, 34), (19, 26)).poly(COPPER, (22, 15), (29, 10), (34, 16), (26, 28), (21, 24))
    return art.curve(OCHRE, 3.2, 35, 13, 6, 230, 380).line(INK, 1.6, (29, 12), (33, 20), (29, 24), (34, 32)).line(GOLD, 2, (22, 18), (31, 11))


def shoulder_charge():
    art = Emblem().star(AMBER, 31, 22, 17, 8, 8).star(IVORY, 31, 22, 11, 5, 8)
    art.poly(SKIN_DARK, (3, 18), (15, 11), (28, 18), (30, 28), (18, 41), (3, 41))
    art.poly(SKIN, (3, 19), (14, 13), (25, 19), (27, 26), (15, 35), (3, 34))
    return art.poly(STEEL, (13, 11), (26, 12), (30, 24), (20, 25), (11, 17)).poly(SILK, (14, 12), (23, 13), (24, 17), (15, 16)).oval(GOLD, 24, 20, 1.8)


def loud_mouth():
    art = goblin(Emblem(), 17, 23, 0.95, eyes=None)
    art.line(INK, 1.8, (10, 18), (14, 20)).line(INK, 1.8, (20, 20), (24, 18)).oval(INK, 17, 29, 6, 6.5).oval(RED, 17, 32, 3.6, 2.8)
    return waves(art, IVORY, 22, 29, -34, 34, (12, 17, 22))


def volatile_recycling():
    art = Emblem()
    for x, y, r in ((12, 32, 8), (24, 34, 9), (36, 32, 8), (18, 25, 7), (31, 25, 7)):
        art.oval(BONE, x, y, r)
    for x, y, r in ((11, 30, 5.5), (23, 32, 6), (35, 30, 5.5), (18, 23, 4.5), (30, 23, 4.5)):
        art.oval(IVORY, x, y, r)
    art.poly(OCHRE, (10, 6), (19, 4), (21, 13), (13, 16)).poly(COPPER, (27, 3), (36, 8), (31, 16), (25, 12)).poly(GOLD, (38, 14), (44, 18), (39, 22))
    return art


def one_goblin_riot():
    art = Emblem().star(RED, 24, 24, 23, 14, 10).star(AMBER, 24, 24, 20, 11, 10)
    art.box(SKIN_DARK, 18, 28, 31, 46, 2).box(SKIN, 18, 28, 27, 46, 2).box(SKIN_DARK, 13, 12, 35, 31, 5)
    for x in (14, 19.5, 25, 30.5):
        art.box(SKIN, x, 12, x + 4.4, 24, 2)
    return art.box(SKIN, 13, 23, 28, 30, 3).line(SKIN_DARK, 1.4, (15, 24.5), (26, 24.5))


def strong_back():
    art = sack(Emblem(), 24, 25, 1.15)
    art.poly(DARK, (13, 30), (35, 30), (32, 45), (16, 45)).poly(STEEL, (14, 31), (34, 31), (31, 44), (17, 44)).poly(SILK, (14, 31), (20, 31), (21, 44), (17, 44))
    return art.box(DARK, 21, 34, 28, 41, 1).box(AMBER, 22.5, 35, 26.5, 40, 1)


def gold_nose():
    art = goblin(Emblem(), 21, 21, 1.0)
    art.poly(BRASS, (17, 22), (27, 22), (43, 35), (39, 41), (31, 39)).poly(GOLD, (18, 22), (25, 22), (41, 35), (37, 38), (28, 33))
    return art.oval(IVORY, 34, 32, 2).star(IVORY, 41, 14, 6, 1.6, 4).star(IVORY, 10, 38, 4.5, 1.2, 4)


def greed_momentum():
    art = Emblem()
    for y, x in ((14, 4), (24, 2), (34, 4)):
        art.line(IVORY, 2.6, (x, y), (x + 11, y))
    coin(art, 30, 24, 15)
    return art.poly(IVORY, (24, 15), (32, 24), (24, 33), (28, 33), (37, 24), (28, 15)).poly(BRASS, (24, 32), (28, 33), (37, 24), (32, 24))


def second_basket():
    art = Emblem().line(BONE, 2.2, (24, 2), (24, 10)).line(BONE, 2.2, (24, 10), (9, 24)).line(BONE, 2.2, (24, 10), (39, 24))
    for x, y in ((17, 22), (30, 22), (23.5, 19)):
        coin(art, x, y, 5.6)
    art.poly(BROWN, (6, 25), (42, 25), (37, 43), (11, 43)).poly(TAN, (7, 26), (41, 26), (36, 41), (12, 41))
    for x in (13, 20, 27, 34):
        art.poly(SAND, (x - 1.6, 28), (x + 2, 28), (x + 1.4, 40), (x - 1, 40))
    return art.box(BROWN, 5, 24, 43, 28, 2).line(BROWN, 1.8, (10, 34), (38, 34))


def dumbwaiter_overdrive():
    art = Emblem().line(BRASS, 3, (24, 4), (24, 9)).oval(BRASS, 24, 20, 13, 12).box(BRASS, 11, 20, 37, 31).box(BRASS, 8, 30, 40, 34, 2)
    art.oval(GOLD, 22, 19, 10, 9.6).box(GOLD, 12, 20, 32, 30).oval(AMBER, 18, 16, 3.4, 4.4).oval(DARK, 24, 36, 3.4)
    return art.poly(RED, (13, 38), (18, 38), (24, 43), (30, 38), (35, 38), (24, 47))


def bottomless():
    art = Emblem().poly(BROWN, (6, 14), (42, 14), (45, 38), (36, 45), (12, 45), (3, 38)).poly(TAN, (8, 16), (38, 16), (41, 36), (33, 42), (13, 42), (6, 36))
    art.oval(SAND, 24, 14, 20, 8).oval(INK, 24, 14, 16.5, 5.8).curve(VIOLET, 2, 24, 14, 11, 20, 330, 3.6).oval(VIOLET_DARK, 24, 14, 5, 1.6)
    return art.line(GOLD, 2.4, (10, 26), (38, 26)).oval(IVORY, 14, 34, 1.5).oval(GOLD, 30, 34, 1.5)


def swamp_stink():
    art = Emblem()
    for x in (13, 24, 35):
        for a, b, side in ((26, 19, 1), (19, 12, -1), (12, 5, 1)):
            art.curve(ACID, 3, x, (a + b) / 2, 3.4, 90, 90 - side * 180 if side > 0 else 270, 3.5)
    art.oval(MOSS, 24, 37, 19, 7.6).oval(SKIN, 23, 36, 15, 5).oval(ACID, 17, 35, 3.6, 1.8)
    return art.oval(ACID, 33, 38, 2.4, 1.4)


def slippery():
    art = Emblem().poly(TEAL, (30, 24), (45, 12), (43, 24), (45, 37)).poly(STEEL, (31, 24), (42, 15), (40, 24), (42, 34))
    art.oval(TEAL, 20, 24, 17, 11).oval(STEEL, 19, 22, 15, 8.4).oval(SILK, 15, 19, 8, 3.4).oval(IVORY, 9, 21, 2.8).oval(INK, 9, 21, 1.3)
    art.curve(TEAL, 1.8, 18, 24, 6, -60, 60)
    for x, y in ((10, 40), (24, 42), (36, 6), (24, 6)):
        art.oval(SILK, x, y, 2.2, 2.8)
    return art


def vent_gremlin():
    art = Emblem().box(STONE, 5, 7, 43, 41, 3).box(STEEL, 5, 7, 41, 38, 3).box(INK, 9, 11, 39, 37, 1)
    art.poly(SKIN_DARK, (9, 24), (16, 21), (33, 21), (39, 24), (39, 37), (9, 37)).oval(AMBER, 18, 28, 4, 3.4).oval(AMBER, 31, 28, 4, 3.4).oval(INK, 18, 28, 1.5).oval(INK, 31, 28, 1.5)
    for y in (14.6, 22, 34):
        art.box(STONE, 9, y - 1.6, 39, y + 1.6)
    for x, y in ((7.4, 9.4), (40.6, 9.4), (7.4, 38.6), (40.6, 38.6)):
        art.oval(DARK, x, y, 1.3)
    return art


def curse_lover():
    art = Emblem().oval(VIOLET_DARK, 14, 17, 11).oval(VIOLET_DARK, 34, 17, 11).poly(VIOLET_DARK, (4, 21), (44, 21), (24, 45))
    art.oval(VIOLET, 14, 16, 9).oval(VIOLET, 33, 16, 9).poly(VIOLET, (6, 20), (41, 20), (24, 41))
    art.oval(IVORY, 24, 21, 9.5, 8.6).box(IVORY, 19, 26, 29, 33, 1.5).box(BONE, 26, 26, 29, 33, 1)
    return art.oval(INK, 20, 21, 2.8).oval(INK, 28, 21, 2.8).poly(INK, (24, 24), (25.6, 27), (22.4, 27)).line(INK, 1, (22.4, 30), (22.4, 33)).line(INK, 1, (25.8, 30), (25.8, 33))


def old_friends():
    art = Emblem()
    for side in (-1, 1):
        x = 24 + side * 11
        art.curve(BRASS, 3, x + side * 7, 28, 5, -90 if side > 0 else 90, 90 if side > 0 else 270, 7)
        art.poly(OAK, (x - 8, 17), (x + 8, 17), (x + 7, 42), (x - 7, 42)).poly(TAN, (x - 7, 18), (x + 3, 18), (x + 3, 41), (x - 6, 41))
        art.box(BRASS, x - 8, 22, x + 8, 24.6).box(BRASS, x - 7.6, 35, x + 7.6, 37.6)
        art.oval(IVORY, x - 5, 16, 4.4).oval(IVORY, x + 1, 14, 5).oval(IVORY, x + 6, 16.6, 3.6)
    return art.line(AMBER, 2, (24, 2), (24, 7)).line(AMBER, 2, (17, 4), (19, 8)).line(AMBER, 2, (31, 4), (29, 8))


def king_of_the_dump():
    art = Emblem().poly(BROWN, (2, 44), (10, 31), (22, 27), (36, 30), (46, 44)).poly(TAN, (6, 43), (13, 33), (22, 30), (28, 43))
    art.poly(STEEL, (27, 34), (36, 32), (39, 39), (30, 41)).oval(OCHRE, 15, 39, 3.4).line(BONE, 2.4, (18, 34), (25, 37))
    art.poly(BRASS, (9, 9), (17, 17), (24, 4), (31, 17), (39, 9), (36, 28), (12, 28)).poly(GOLD, (11, 13), (17, 19), (24, 8), (30, 19), (32, 26), (13, 26))
    return art.oval(RED, 24, 22, 2.6).oval(AMBER, 9, 9, 2.4).oval(AMBER, 24, 4, 2.4).oval(AMBER, 39, 9, 2.4)


# --- heroes, moods and prizes -----------------------------------------------------------------------------------

def vanguard():
    art = Emblem().poly(RED, (22, 3), (30, 5), (38, 15), (30, 14), (24, 10)).box(STONE, 10, 9, 38, 43, 9).box(STEEL, 10, 9, 34, 41, 9)
    art.box(INK, 14, 21, 34, 26, 1).box(INK, 22, 25, 26, 38, 1).box(SILK, 14, 12, 18, 19, 2)
    return art.oval(BRASS, 13, 32, 1.6).oval(BRASS, 35, 32, 1.6).box(BRASS, 9, 41, 39, 45, 1)


def rogue():
    art = Emblem().poly(MOSS, (24, 2), (39, 15), (42, 45), (6, 45), (9, 15)).poly(SKIN_DARK, (24, 5), (34, 15), (36, 43), (9, 43), (12, 16))
    art.oval(INK, 24, 24, 10, 11).oval(MARBLE, 24, 23, 7.4, 6).box(OCHRE, 15, 26, 33, 35, 3)
    return art.oval(INK, 21, 23, 1.4).oval(INK, 27, 23, 1.4).line(BROWN, 1.8, (18, 19), (22, 20.4)).line(BROWN, 1.8, (30, 19), (26, 20.4))


def mage():
    art = Emblem().oval(MARBLE, 24, 30, 9, 9).poly(SILK, (14, 32), (34, 32), (30, 45), (24, 47), (18, 45)).poly(IVORY, (16, 33), (26, 33), (24, 45), (19, 43))
    art.poly(TEAL, (27, 1), (35, 23), (12, 23)).poly(VIOLET, (26, 4), (28, 22), (14, 22)).oval(TEAL, 24, 23, 20, 4.4).oval(VIOLET, 23, 22, 17, 2.6)
    return art.star(AMBER, 24, 14, 4, 1.7).oval(INK, 20.6, 29, 1.4).oval(INK, 27.4, 29, 1.4)


def cleric():
    art = Emblem().poly(BONE, (24, 2), (36, 14), (35, 24), (13, 24), (12, 14)).poly(IVORY, (24, 4), (30, 13), (29, 23), (14, 23), (14, 14))
    art.box(GOLD, 22.4, 8, 25.6, 20).box(GOLD, 18.4, 12, 29.6, 15).box(GOLD, 12, 22, 36, 25.4, 1)
    art.oval(MARBLE, 24, 31, 9, 8).poly(IVORY, (9, 46), (13, 38), (24, 42), (35, 38), (39, 46))
    return art.oval(INK, 20.6, 30, 1.4).oval(INK, 27.4, 30, 1.4).line(COPPER, 1.4, (21, 35), (27, 35))


def hound():
    art = Emblem().poly(OAK, (8, 10), (17, 8), (16, 32), (6, 34)).poly(OAK, (40, 10), (31, 8), (32, 32), (42, 34))
    art.poly(TAN, (14, 8), (34, 8), (36, 22), (32, 41), (24, 45), (16, 41), (12, 22)).poly(SAND, (16, 10), (25, 10), (24, 41), (18, 38), (14, 22))
    art.oval(IVORY, 24, 34, 7, 6).oval(INK, 24, 30.6, 4, 3).oval(RED, 18.6, 20, 2.6).oval(RED, 29.4, 20, 2.6).oval(INK, 18.6, 20, 1.1).oval(INK, 29.4, 20, 1.1)
    return art.line(BROWN, 1.6, (15, 15.6), (21, 17)).line(BROWN, 1.6, (33, 15.6), (27, 17)).line(INK, 1.4, (24, 33), (24, 38))


def calm():
    art = Emblem().oval(BONE, 22, 24, 17).oval(IVORY, 20, 23, 14.6)
    art.oval(SLATE, 30, 19, 14)
    return art.star(AMBER, 34, 14, 5, 1.6, 4).star(AMBER, 40, 28, 3.6, 1.2, 4).star(AMBER, 27, 25, 3, 1, 4)


def rat_warren():
    art = Emblem().curve(COPPER, 2.4, 36, 30, 9, 100, -60).oval(BROWN, 25, 32, 16, 10).oval(TAN, 24, 30, 13, 7.4)
    art.poly(TAN, (18, 24), (3, 34), (8, 38), (18, 39)).oval(BROWN, 16, 21, 5.4).oval(COPPER, 16, 21, 3)
    art.oval(INK, 11, 31, 1.6).oval(COPPER, 4, 35, 2)
    for y in (33, 37, 41):
        art.line(BONE, 0.9, (7, 36), (1, y))
    return art.oval(COPPER, 17, 42, 3.4, 1.6).oval(COPPER, 33, 42, 3.4, 1.6)


def bright_lights():
    art = Emblem()
    for i in range(12):
        a = math.radians(i * 30)
        art.line(AMBER, 2.4, (24 + 15 * math.cos(a), 25 + 15 * math.sin(a)), (24 + 21 * math.cos(a), 25 + 21 * math.sin(a)))
    art.curve(STONE, 2.4, 24, 13, 6, 180, 360).box(STONE, 15, 13, 33, 17, 1).box(HONEY, 16, 17, 32, 34, 1).oval(IVORY, 24, 26, 5.4, 7)
    return art.oval(AMBER, 24, 27, 2.6, 4).box(STONE, 15, 33, 33, 37, 1).box(STONE, 15, 16, 17.4, 35).box(STONE, 30.6, 16, 33, 35)


def haul_day():
    art = Emblem().poly(OCHRE, (24, 3), (45, 31), (3, 31)).poly(RED, (24, 3), (30, 31), (18, 31)).poly(INK, (24, 14), (28, 31), (20, 31))
    art.poly(SAND, (24, 3), (18, 31), (12, 31)).box(OAK, 5, 29, 22, 44, 1).box(TAN, 6, 30, 21, 43, 1).line(BROWN, 1.8, (7, 31), (20, 42)).box(BROWN, 5, 35, 22, 37)
    for x, y in ((28, 40), (37, 40), (32.5, 34)):
        coin(art, x, y, 5.4)
    return art


def short_candle():
    art = candle(Emblem(), 24, 38, 7).box(BRASS, 12, 37, 36, 41, 2).curve(BRASS, 2.6, 37, 36, 4, -90, 120)
    return art.oval(IVORY, 15, 36, 3, 2).oval(BONE, 33, 36.4, 3, 1.6)


def echo():
    art = Emblem().oval(IVORY, 24, 24, 4.6)
    for r, colour in ((10, BONE), (15.5, STEEL), (21, STONE)):
        for start, end in ((-60, 60), (120, 240)):
            art.curve(colour, 3, 24, 24, r, start, end)
    return art


def flooded():
    art = Emblem()
    for y, dark, light in ((14, STEEL, SILK), (25, STONE, STEEL), (36, TEAL, STONE)):
        for x in (8, 24, 40):
            art.curve(dark, 4.6, x, y, 8, 180, 360, 6)
            art.curve(light, 1.6, x, y - 1, 7.6, 190, 330, 6)
    return art


def full_house():
    art = Emblem()
    for x, y, r, colour, dark in ((13, 17, 10, SKIN, SKIN_DARK), (35, 17, 10, VIOLET, VIOLET_DARK), (24, 31, 13, OCHRE, RUST)):
        art.oval(dark, x, y, r).oval(colour, x - 0.8, y - 1.2, r - 1.6)
        for side in (-1, 1):
            art.oval(AMBER, x + side * r * 0.4, y - r * 0.2, r * 0.22).oval(INK, x + side * r * 0.4, y - r * 0.2, r * 0.1)
    art.poly(INK, (15, 34), (33, 34), (29, 40), (19, 40))
    for x in (17, 22, 27):
        art.poly(IVORY, (x, 34), (x + 4, 34), (x + 2, 38))
    return art


def no_way_home():
    art = Emblem().line(BONE, 2.6, (24, 2), (24, 12)).line(BONE, 1.8, (24, 12), (20, 16)).line(BONE, 1.8, (24, 12), (27, 16))
    art.poly(BROWN, (9, 25), (37, 20), (42, 40), (13, 45)).poly(TAN, (11, 27), (35, 22), (39, 38), (15, 42)).line(BONE, 1.8, (24, 22), (22, 18))
    return art.line(RED, 4.6, (13, 20), (37, 44)).line(RED, 4.6, (37, 18), (12, 45))


def two_parties():
    art = Emblem()
    for side, colour, light in ((1, RUST, RED), (-1, TEAL, STEEL)):
        x = 24 - side * 14
        art.line(BONE, 2.4, (24 + side * 15, 44), (x, 4))
        end = x + side * 1.5
        art.poly(colour, (x, 5), (x - side * -17, 9), (x - side * -13, 16), (x - side * -20, 22), (end + side * 5, 21))
        art.poly(light, (x + side * 1, 7), (x + side * 13, 10), (x + side * 9, 15), (x + side * 14, 19), (end + side * 5, 18))
    return art


def rich_floor():
    art = Emblem()
    for x, y in ((9, 38), (19, 39), (29, 39), (39, 38), (14, 31), (24, 32), (34, 31), (19, 24), (29, 24), (24, 17)):
        coin(art, x, y, 6)
    return art.star(IVORY, 37, 12, 6, 1.7, 4).star(IVORY, 11, 17, 4.4, 1.3, 4)


def spare_trick():
    art = Emblem().poly(VIOLET_DARK, (5, 11), (25, 6), (31, 32), (11, 37)).poly(VIOLET, (8, 13), (23, 9), (28, 30), (13, 34)).star(IVORY, 18, 21, 6, 2.6)
    return art.box(ACID, 31, 25, 37, 45, 1).box(ACID, 24, 32, 44, 38, 1)


def treasure():
    art = Emblem().box(OAK, 5, 12, 43, 42, 3).box(TAN, 7, 14, 41, 23, 2).box(TAN, 7, 26, 41, 40, 1).box(BRASS, 5, 22, 43, 26)
    for x in (10, 34):
        art.box(GOLD, x, 12, x + 4, 42)
    return art.box(BRASS, 19, 19, 29, 31, 1.6).box(GOLD, 20, 20, 27, 29, 1.6).oval(INK, 24, 24, 1.8).box(INK, 23.2, 24, 24.8, 28).star(IVORY, 38, 8, 6, 1.7, 4)


def cogs():
    return cog(cog(Emblem(), 18, 20, 11), 34, 34, 8, RUST, COPPER)


def cold_trail():
    art = Emblem()
    for i in range(6):
        a = math.radians(i * 60 - 90)
        tip = (24 + 19 * math.cos(a), 24 + 19 * math.sin(a))
        art.line(SILK, 3, (24, 24), tip)
        for turn in (-0.7, 0.7):
            near = (24 + 11 * math.cos(a), 24 + 11 * math.sin(a))
            art.line(STEEL, 2.4, near, (near[0] + 6.4 * math.cos(a + turn), near[1] + 6.4 * math.sin(a + turn)))
    return art.oval(IVORY, 24, 24, 3.4)


def fame():
    art = Emblem().poly(RED, (14, 26), (23, 28), (18, 46), (14, 41), (8, 43)).poly(RED, (34, 26), (25, 28), (30, 46), (34, 41), (40, 43))
    return art.star(BRASS, 24, 19, 18, 13, 10).oval(GOLD, 24, 19, 12).star(IVORY, 24, 19, 8, 3.4)


def skull(bone=IVORY, shade=BONE, hollow=INK):
    art = Emblem().oval(shade, 24, 20, 18, 16).box(shade, 14, 28, 34, 43, 3).oval(bone, 22, 18, 15, 13).box(bone, 14, 28, 29, 41, 3)
    art.oval(hollow, 16.6, 21, 5).oval(hollow, 31.4, 21, 5).poly(hollow, (24, 26), (27, 32), (21, 32))
    return art.line(hollow, 2, (20, 36), (20, 43)).line(hollow, 2, (27, 36), (27, 43))


# --- what they are sewn or carved on ----------------------------------------------------------------------------

def blur(field, amount):
    size = field.shape[0]
    offsets = np.minimum(np.arange(size), size - np.arange(size))
    kernel = np.fft.fft(np.exp(-0.5 * (offsets / amount) ** 2) / np.exp(-0.5 * (offsets / amount) ** 2).sum())
    for axis, shape in ((0, (-1, 1)), (1, (1, -1))):
        field = np.real(np.fft.ifft(np.fft.fft(field, axis=axis) * kernel.reshape(shape), axis=axis))
    return field


def ground(size, ramp, corner, woven, seed):
    """A square with round corners, in up to three shades. Cloth is woven, and stone is spotted."""
    y, x = np.mgrid[:size, :size]
    away = np.maximum(np.abs(x - (size - 1) / 2), np.abs(y - (size - 1) / 2))
    into = np.hypot(np.maximum(np.abs(x - (size - 1) / 2) - (size / 2 - corner), 0), np.maximum(np.abs(y - (size - 1) / 2) - (size / 2 - corner), 0))
    solid = into <= corner - 0.3
    spots = blur(np.random.default_rng(seed).normal(size=(size, size)), 0.7 if woven else 2.2)
    light = spots / spots.std() * (0.35 if woven else 0.7) + (0.5 * np.where((x % 4 < 2) ^ (y % 4 < 2), 1, -1) if woven else 0)
    light = light + (size - x - y) / size * 0.5
    picture = np.where(light > 0.75, NAMES.index(ramp[2]), np.where(light > -0.6, NAMES.index(ramp[1]), NAMES.index(ramp[0])))
    return np.where(solid, picture, 255).astype(np.uint8), away


def grow(mask, by):
    for _ in range(by):
        wide = np.pad(mask, 1)
        mask = wide[1:-1, 1:-1] | wide[:-2, 1:-1] | wide[2:, 1:-1] | wide[1:-1, :-2] | wide[1:-1, 2:]
    return mask


def outline(picture, by):
    solid = picture != 255
    picture[grow(solid, by) & ~solid] = NAMES.index(INK)
    return picture


def on(emblem, size, ramp, rim, corner=10, woven=True, seed=1, inner=48):
    """The emblem on a patch of cloth or a plaque of stone, with a rim that is sewn or carved."""
    back, away = ground(size - 4, ramp, corner, woven, seed)
    y, x = np.mgrid[:size - 4, :size - 4]
    solid = back != 255
    edge = solid & ~(lambda m: np.pad(m, 1)[2:, 1:-1] & np.pad(m, 1)[:-2, 1:-1] & np.pad(m, 1)[1:-1, 2:] & np.pad(m, 1)[1:-1, :-2])(solid)
    band = solid & grow(edge, 2 if size > 40 else 1) & ~edge
    if woven:
        band &= ((x + y) % 6 < 4) if size > 40 else ((x + y) % 4 < 2)
    back[band] = NAMES.index(rim)
    picture = outline(np.pad(back, 2, constant_values=255), 2)
    front = np.pad(emblem.pixels(inner), (size - inner) // 2, constant_values=255)
    front = outline(front, 1 if size <= 40 else 2)
    inside = np.pad(solid, 2)
    seen = (front != 255) & (inside | (front != NAMES.index(INK)))
    picture[seen] = front[seen]
    return picture


def alone(emblem, size, inner):
    return outline(np.pad(emblem.pixels(inner), (size - inner) // 2, constant_values=255), 2)


SHADOW = ((DARK, VIOLET_DARK, VIOLET_DARK), VIOLET)
RACKET = ((RUST, RED, RED), AMBER)
GREED = ((BROWN, BRASS, BRASS), GOLD)
FILTH = ((SKIN_DARK, MOSS, SKIN_DARK), ACID)
TRICKS = {
    SHADOW: (paper_skin, stolen_map, play_possum, living_shadow, snuff_dart, nobody_home),
    RACKET: (quick_feet, junk_thrower, shoulder_charge, loud_mouth, volatile_recycling, one_goblin_riot),
    GREED: (strong_back, gold_nose, greed_momentum, second_basket, dumbwaiter_overdrive, bottomless),
    FILTH: (swamp_stink, slippery, vent_gremlin, curse_lover, old_friends, king_of_the_dump),
}
MOODS = (calm, rat_warren, bright_lights, haul_day, short_candle, echo, flooded, full_house, no_way_home, two_parties)
PRIZES = (rich_floor, spare_trick, treasure, cogs, cold_trail, fame)
HEADS = (vanguard, rogue, mage, cleric, hound)
STONES = ((DARK, SLATE, SLATE), STONE)
CLOTH = ((BROWN, OAK, OAK), GOLD)


def name(function):
    return function.__name__.replace("_", "-")


def pictures():
    for (ramp, rim), tricks in TRICKS.items():
        for i, trick in enumerate(tricks):
            yield f"trick/{name(trick)}", on(trick(), 64, ramp, rim, seed=i)
            yield f"trick-small/{name(trick)}", on(trick(), 32, ramp, rim, corner=6, seed=i, inner=24)
    for i, mood in enumerate(MOODS):
        yield f"mood/{name(mood)}", on(mood(), 64, *STONES, corner=5, woven=False, seed=i)
    for i, prize in enumerate(PRIZES):
        yield f"prize/{name(prize)}", on(prize(), 64, *CLOTH, corner=30, woven=False, seed=i, inner=40)
    for head in HEADS:
        yield f"head/{name(head)}", alone(head(), 48, 40)
    yield "mark/on", alone(skull(), 24, 20)
    yield "mark/off", alone(skull(SLATE, SLATE, DARK), 24, 20)


def image(picture):
    colours = np.array([(*SWATCHES[swatch], 255) for swatch in NAMES], np.uint8)
    pixels = colours[np.minimum(picture, len(NAMES) - 1)]
    pixels[picture == 255] = 0
    return Image.fromarray(pixels)


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--sheet")
    sheet = options.parse_args().sheet
    done = {key: image(picture) for key, picture in pictures()}
    for key, picture in done.items():
        path = OUT / "ui" / f"{key}@1x.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        picture.save(path)
    (OUT / ".gdignore").touch()
    print(f"{len(done)} pictures in {OUT.relative_to(ROOT)}")
    if sheet:
        page = Image.new("RGB", (12 * 72, 72 * math.ceil(len(done) / 12)), SWATCHES[SLATE])
        for i, picture in enumerate(sorted(done.items())):
            page.paste(picture[1], (i % 12 * 72 + 4, i // 12 * 72 + 4), picture[1])
        page.resize((page.width * 2, page.height * 2), Image.NEAREST).save(sheet)


if __name__ == "__main__":
    main()
