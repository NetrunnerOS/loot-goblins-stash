"""Paints the floor and wall tiles of Loot Goblin's Stash. Runs offline: it never calls an API or costs money.

  python tiles.py             writes the tiles of all four themes into game/assets/runtime/tiles-01/
  python tiles.py f1 prop     only these: f1 to f4, and prop for what looks the same on every floor

The brushwork is cut from the art bible's painted dungeon corner, see painting.py. Every pixel is one of the 30 palette
colours. Needs Pillow, numpy, scipy and scikit-image.
"""
import random
import sys
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image

import brush
from brush import WALL_REPEAT, Box, course, finish, stone_tone
from painting import ROOT, SWATCHES, Painting, snapper

OUT = ROOT / "game" / "assets" / "runtime" / "tiles-01" / "env"
FLOOR, SMALL = 6, 3  # after how many tiles the floor of rooms and of tunnels repeats
ROWS = {"tall": 5, "mid": 3, "low": 1}
ABOVE = 80  # pixels kept above a wall's foot
LIGHTS = {"right": 1.0, "left": 0.80, "top": 1.14, "dark": 0.52, "end": 0.72}  # the light comes from the top left

GREYS = ["ink_primary", "ink_secondary", "slate_shadow_deep", "slate_stone_mid", "slate_stone_light", "steel_highlight"]
BROWNS = ["rusted_iron", "burlap_dark", "burlap_mid", "burlap_highlight", "mimic_oak"]
GREENS = ["goblin_olive_dark", "goblin_olive_mid", "f1_cistern_moss", "f1_canal_teal"]
BRASSES = ["tarnished_brass", "hoard_gold", "hobgoblin_ochre_dark", "f2_steam_copper"]
BONES = ["f3_ossuary_bone", "f3_spider_silk", "highlight_ivory"]


def scaled(tints, light):
    return [(tuple(c * light for c in colour), weight) for colour, weight in tints]


class Theme:
    """How one theme looks. Tints are average colours of stones, with how often each comes up."""

    seed = 1
    colours = GREYS + BROWNS
    floor_colours = None  # when they differ from those of the walls
    line = "ink_secondary"
    floor: list
    wall: list
    vent = [((0.135, 0.14, 0.165), 4), ((0.185, 0.165, 0.16), 1)]
    water = (0.13, 0.25, 0.31)
    ragged = 0.35
    longest = 0.62
    special = {}
    brass = [((0.52, 0.41, 0.22), 1)]

    def __init__(self, painting):
        self.painting = painting
        self.chance = np.random.default_rng(self.seed)
        self.snap = snapper(self.colours)
        self.floor_snap = snapper(self.floor_colours or self.colours)
        self.tones = brush.wall_tones(self.wall, LIGHTS)
        self.tones["brass"] = brush.wall_tones(self.brass, dict(LIGHTS, left=0.85, dark=0.6))
        self.tones["skull"] = {"right": lambda c: c * 0.98, "left": lambda c: c * 0.80}

    # Each theme fills these in.
    def paint_floor(self):
        raise NotImplementedError

    def weather_floor(self, canvas, x, y):
        pass

    def weather_wall(self, canvas, along, up):
        pass

    def rows(self, height):
        """The rows of a wall that are not plain stone."""
        return {row: kind for row, kind in self.special.items() if row < ROWS[height] - (height != "tall")}

    def floors(self):
        floor = self.paint_floor()
        self.weather_floor(floor, *brush.world(floor))
        yield "floor", FLOOR, finish(floor, self.floor_snap, line=self.line, inky=0.55)
        vent = brush.paint_floor(self.painting, stone_tone(self.vent, 0.7), self.seed + 5, SMALL, 3)
        yield "vent", SMALL, finish(vent, snapper(GREYS + BROWNS))
        for name, strength, contrast in (("culvert", 0.55, 0.85), ("canal", 0.86, 0.6)):
            water = brush.paint_floor(self.painting, stone_tone(self.floor, contrast), self.seed + 6, SMALL)
            brush.flood(water, self.chance, SMALL, strength, self.water)
            yield name, SMALL, finish(water, snapper(GREYS + BROWNS + GREENS), line="slate_shadow_deep", smooth=0)
        planks = brush.paint_planks(self.painting, self.seed + 8, SMALL)
        yield "rafters", SMALL, finish(planks, snapper(["ink_primary", "ink_secondary", *BROWNS]))

    def wall_strip(self, side, height, seed):
        boxes = brush.build(random.Random(seed), ROWS[height], WALL_REPEAT, self.ragged * (1.7 if height == "mid" else 1),
                            self.rows(height), longest=self.longest)
        canvas = brush.paint_wall(self.painting, self.tones, side, boxes, WALL_REPEAT, ABOVE)
        self.weather_wall(canvas, *brush.on_wall(canvas, side))
        brush.shade_wall(canvas, side)
        return canvas

    def walls(self):
        """Gives (name, picture). A tile's piece of a wall is 32 px wide."""
        for number, side in enumerate(("left", "right")):
            for height, rows in ROWS.items():
                strip = finish(self.wall_strip(side, height, self.seed * 100 + 7 + number + 10 * rows), self.snap)
                for k in range(WALL_REPEAT):
                    piece = cut(strip, side, k, ABOVE - 80, 96)
                    yield f"wall.{height}.{side}.{k}", piece
                    yield f"wall.{height}.{side}.{k}-start", brush.cut_start(piece, side, rows)
                cap = brush.paint_cap(self.painting, self.tones, side, rows, 88, self.seed + rows, self.rows(height))
                yield f"cap.{height}.{side}", finish(cap, self.snap)
            yield from self.edges(number, side)
            grate = self.wall_strip(side, "mid", self.seed * 100 + 90 + number)
            brush.keep_tile(grate, side)
            brush.paint_grate(grate, self.painting, side)
            yield f"grate.{side}", finish(grate, snapper(self.colours + BROWNS + ["hobgoblin_ochre_dark"]))[-96:]

    def edges(self, number, side):
        """The front edge of a floor: a kerb, and its side dropping into the dark."""
        rng = random.Random(self.seed * 50 + number)
        tones = dict(self.tones, top=stone_tone(scaled(self.floor, 1.12), 0.9))
        tones[side] = stone_tone(scaled(self.wall, 0.62 if side == "right" else 0.5), 0.45)
        kerb = [Box(rng, a, b, -0.30, 0.05, 0, 0.2) for a, b in course(rng, WALL_REPEAT, 0.4, 0.7)]
        strip = finish(brush.paint_wall(self.painting, tones, side, kerb, WALL_REPEAT, 8, 16), self.snap)
        for k in range(WALL_REPEAT):
            yield f"edge.{side}.{k}", cut(strip, side, k, 0, 40)

    def openings(self):
        """Stairs, and the two kinds of hidden door: on a wall, and flat for a front edge, where there is no wall."""
        yield "stairs", finish(brush.paint_stairs(self.painting, self.tones, self.seed), self.snap)
        for number, side in enumerate(("left", "right")):
            for kind, paint in (("cracked", brush.crack), ("bolted", brush.bolt)):
                wall = self.wall_strip(side, "mid", self.seed * 100 + 70 + number)
                brush.keep_tile(wall, side)
                paint(wall, side, random.Random(self.seed + number))
                yield f"door.{kind}.{side}", finish(wall, snapper(self.colours + BROWNS))[-96:]
        for kind, paint in (("cracked", brush.crack), ("bolted", brush.bolt)):
            slab = brush.paint_slab(self.painting, stone_tone(self.floor, 0.6), self.seed)
            paint(slab, "flat", random.Random(self.seed + 5))
            yield f"slab.{kind}", finish(slab, snapper(self.colours + BROWNS))

    def pillars(self):
        tones = dict(brush.wall_tones(scaled(self.wall, 0.9), dict(LIGHTS, top=1.0, right=0.95)), brass=self.tones["brass"])
        for k in range(3):
            yield f"pillar.{k}", finish(brush.paint_pillar(self.painting, tones, self.seed * 40 + k, 2 + k % 2), self.snap)


def cut(strip, side, k, top, height):
    """One tile's piece of a wall. Along "right" walls the floor drops 16 px per tile to the right, along "left" ones to the left."""
    x = 32 * k if side == "right" else strip.shape[1] - 32 * (k + 1)
    return strip[top + 16 * k: top + 16 * k + height, x: x + 32]


def tiles_of(name, repeat, picture):
    """Cuts a repeating floor into diamonds of 64 x 32."""
    h, w = picture.shape[:2]
    i, j = np.meshgrid(np.arange(64) + 0.5, np.arange(32) + 0.5)
    # One pixel wider on each side, so that no gap can show between two tiles when the game is scaled up.
    inside = np.abs(i - 32) / 32 + np.abs(j - 16) / 16 < 1 + 1 / 32
    for y in range(repeat):
        for x in range(repeat):
            rows, columns = (np.arange(32) + (x + y) * 16) % h, (np.arange(64) + (x - y) * 32 - 32) % w
            tile = picture[np.ix_(rows, columns)].copy()
            tile[~inside] = 0
            yield f"{name}.{y * repeat + x}", tile


# --- the four themes --------------------------------------------------------------------------------------------

class Cistern(Theme):
    """Floors 1 to 3: wet, mossy field stone."""

    seed = 1
    colours = GREYS + BROWNS[:4] + GREENS
    floor = [((0.225, 0.255, 0.30), 6), ((0.275, 0.305, 0.355), 2.2), ((0.285, 0.245, 0.23), 1.0), ((0.20, 0.255, 0.24), 1.6)]
    wall = [((0.36, 0.39, 0.44), 6), ((0.42, 0.45, 0.49), 2), ((0.37, 0.32, 0.29), 1.6), ((0.31, 0.37, 0.34), 1.0)]

    def paint_floor(self):
        return brush.paint_floor(self.painting, stone_tone(self.floor), 5, FLOOR)

    def weather_floor(self, canvas, x, y):
        brush.puddles(canvas, x, y, self.chance, 0.07, FLOOR)
        brush.moss(canvas, x, y, self.chance, 0.10, FLOOR)

    def weather_wall(self, canvas, along, up):
        brush.moss(canvas, along, up, self.chance, 0.07, WALL_REPEAT, where=-0.13 * np.clip(up, 0, 3))


class Reliquary(Theme):
    """Floors 4 to 6: square-cut brown stone, brass bands, and gears turning under the floor."""

    seed = 2
    colours = GREYS[:5] + BROWNS + BRASSES
    floor = [((0.235, 0.205, 0.205), 5), ((0.285, 0.235, 0.215), 3), ((0.215, 0.225, 0.255), 3), ((0.31, 0.245, 0.19), 1.2)]
    wall = [((0.36, 0.295, 0.265), 5), ((0.33, 0.255, 0.20), 3), ((0.42, 0.335, 0.265), 1.5), ((0.32, 0.335, 0.37), 1.5)]
    brass = [((0.60, 0.46, 0.22), 1)]
    ragged = 0.10
    longest = 0.85
    special = {2: "brass"}

    def paint_floor(self):
        rng = random.Random(self.seed)
        canvas = brush.blank_floor(FLOOR)
        pits = {(1, 1), (4, 3), (2, 5)}
        for tile in ((x, y) for y in range(FLOOR) for x in range(FLOOR)):
            if tile in pits:
                brush.gear_pit(canvas, self.painting, tile, FLOOR, stone_tone(self.brass), rng)
            else:
                brush.slabs(canvas, self.painting, tile, FLOOR, stone_tone(self.floor, 0.55, 0.018), rng)
        brush.inlay(canvas, self.painting, FLOOR, 3, 0.045, SWATCHES["tarnished_brass"] / 255)
        return canvas


class Ossuary(Theme):
    """Floors 7 to 9: cracked ash-grey slabs, drifts of ash, and rows of skulls in the walls."""

    seed = 3
    colours = GREYS + ["rusted_iron", "burlap_dark", "f3_ossuary_bone", "f4_vault_marble", "highlight_ivory"]
    floor = [((0.255, 0.25, 0.265), 5), ((0.31, 0.30, 0.31), 2.5), ((0.21, 0.205, 0.225), 3), ((0.315, 0.26, 0.24), 1.6)]
    wall = [((0.40, 0.385, 0.39), 5), ((0.48, 0.46, 0.45), 2), ((0.33, 0.27, 0.25), 2.5), ((0.62, 0.59, 0.53), 0.8)]
    water = (0.15, 0.17, 0.21)
    ragged = 0.55
    special = {2: "skulls"}

    def paint_floor(self):
        canvas = brush.paint_floor(self.painting, stone_tone(self.floor, 0.7), 33, FLOOR, missing=0.4)
        return canvas

    def weather_floor(self, canvas, x, y):
        brush.ash(canvas, x, y, self.chance, 0.13, FLOOR)
        brush.bones(canvas, self.painting, FLOOR, random.Random(self.seed), 9)

    def weather_wall(self, canvas, along, up):
        brush.ash(canvas, along, up, self.chance, 0.05, WALL_REPEAT, where=-0.13 * np.clip(up, 0, 3))


class Vault(Theme):
    """Floors 10 to 12: polished dark slabs with gold lines, and pale marble walls with a gold band."""

    seed = 4
    colours = GREYS + BONES + ["f4_vault_marble", "tarnished_brass", "hoard_gold"]
    floor_colours = GREYS + ["rusted_iron", "tarnished_brass", "curse_violet_dark"]
    floor = [((0.185, 0.175, 0.225), 1)]
    pale = [((0.32, 0.335, 0.375), 1)]
    wall = [((0.74, 0.70, 0.63), 5), ((0.66, 0.64, 0.61), 3), ((0.80, 0.76, 0.69), 1.5)]
    water = (0.20, 0.15, 0.28)
    brass = [((0.72, 0.54, 0.22), 1)]
    ragged = 0.0
    longest = 0.95
    special = {3: "brass"}

    def paint_floor(self):
        rng = random.Random(self.seed)
        canvas = brush.blank_floor(FLOOR)
        for tile in ((x, y) for y in range(FLOOR) for x in range(FLOOR)):
            tints = self.pale if sum(tile) % 2 else self.floor
            brush.slabs(canvas, self.painting, tile, FLOOR, stone_tone(tints, 0.32, 0.01), rng, whole=1.0)
        brush.inlay(canvas, self.painting, FLOOR, 1, 0.03, SWATCHES["tarnished_brass"] / 255, 0.10)
        return canvas

    def weather_floor(self, canvas, x, y):
        brush.veins(canvas, x, y, self.chance, FLOOR)


THEMES = {"f1": Cistern, "f2": Reliquary, "f3": Ossuary, "f4": Vault}


def pictures(name):
    """Every picture of a theme, by the last part of its key."""
    theme = THEMES[name](Painting())
    found = {}
    for kind, repeat, picture in theme.floors():
        found.update(tiles_of(kind, repeat, picture))
    found.update(theme.walls())
    found.update(theme.openings())
    found.update(theme.pillars())
    return found


def shadow(side, darkest, fade):
    """The dark that gathers on the floor along a wall. It gets lighter with every step away from it."""
    i, j = np.meshgrid(np.arange(64) + 0.5, np.arange(32) + 0.5)
    x, y = ((i - 32) / 32 + j / 16) / 2, (j / 16 - (i - 32) / 32) / 2
    inside = (np.minimum(x, y) > 0) & (np.maximum(x, y) < 1)
    dark = np.clip(darkest - fade * (x if side == "left" else y), 0, 1) * inside
    out = np.zeros((32, 64, 4), np.uint8)
    out[..., :3] = SWATCHES["ink_primary"]
    out[..., 3] = np.round(dark * 255)
    return out


def props():
    """Things that look the same on every floor."""
    painting = Painting()
    colours = snapper(GREYS + BROWNS + BONES + BRASSES + ["torch_amber"])
    for name, here in (("dumbwaiter", False), ("dumbwaiter-here", True)):
        yield name, finish(brush.paint_dumbwaiter(painting, here), colours)
    for k in range(3):
        rng = random.Random(60 + k)
        yield f"body.{k}", finish(brush.paint_body(painting, rng), colours)
        yield f"broken-gear.{k}", finish(brush.paint_broken_gear(painting, rng), colours)
        yield f"scorch-mark.{k}", brush.scorch(rng)
    yield "shadow.left", shadow("left", 0.45, 1.1)
    yield "shadow.right", shadow("right", 0.38, 1.0)


def write(name):
    folder = OUT / name
    folder.mkdir(parents=True, exist_ok=True)
    found = dict(props()) if name == "prop" else pictures(name)
    for old in folder.glob("*.png"):
        old.unlink()
    for key, picture in found.items():
        Image.fromarray(picture).save(folder / f"{key}@1x.png")
    return f"{name}: {len(found)} pictures"


if __name__ == "__main__":
    with ProcessPoolExecutor() as pool:
        print(*pool.map(write, sys.argv[1:] or [*THEMES, "prop"]), sep="\n")
