"""Lays painted stones into floors, walls and pillars, and shrinks them to the game's size and colours."""
import math
import random

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
from scipy.spatial import Voronoi

from painting import ANGLES, SWATCHES, reach

FINE = 5            # painted at 5 times the game's size, which is the size of the reference sheet
WALL_REPEAT = 4
UP = 64 / math.sqrt(2) * math.cos(math.radians(30))  # pixels for a height of one tile edge
COURSE = 0.29       # height of one row of wall stones
THICK = 0.34
INK = SWATCHES["ink_primary"] / 255.0


def screen(x, y, z=0.0):
    return np.array([(x - y) * 32, (x + y) * 16 - z * UP])


class Canvas:
    """A picture at fine size. origin is the game pixel at its top left corner."""

    def __init__(self, width, height, origin):
        self.origin = np.array(origin, float)
        self.colour = np.zeros((height * FINE, width * FINE, 3), np.float32)
        self.solid = np.zeros((height * FINE, width * FINE), bool)

    def points(self, places):
        return [tuple((np.asarray(p) - self.origin) * FINE) for p in places]

    def region(self, polygon, grow):
        """The part of the picture around a polygon, and which of its pixels are inside."""
        p = np.array(self.points(polygon))
        x0, y0 = np.floor(p.min(0) - grow - 2).astype(int)
        x1, y1 = np.ceil(p.max(0) + grow + 3).astype(int)
        sheet = Image.new("L", (x1 - x0, y1 - y0))
        ImageDraw.Draw(sheet).polygon([(x - x0, y - y0) for x, y in p], fill=255)
        return x0, y0, np.asarray(sheet) > 127

    def put(self, x0, y0, mask, colour):
        """Writes the part that lies on the canvas."""
        h, w = mask.shape
        a, b = max(0, -y0), max(0, -x0)
        c, d = min(h, self.solid.shape[0] - y0), min(w, self.solid.shape[1] - x0)
        if c <= a or d <= b:
            return
        part = mask[a:c, b:d]
        here = np.s_[y0 + a:y0 + c, x0 + b:x0 + d]
        self.solid[here] |= part
        self.colour[here][part] = colour if np.ndim(colour) == 1 else colour[a:c, b:d][part]

    def ink(self, polygon, grow=3.0):
        x0, y0, mask = self.region(polygon, grow)
        self.put(x0, y0, nd.distance_transform_edt(~mask) <= grow, INK)

    def picture(self, middle, size, cutout, tone=lambda colour: colour, mirror=False, ink=3.0, turn=0.0):
        """Pastes something cut out of the painting, as wide as size in game pixels, with an ink line around it."""
        colour, mask = cutout
        if mirror:
            colour, mask = colour[:, ::-1], mask[:, ::-1]
        scale = size * FINE / mask.shape[1]
        reach_ = int(math.hypot(*mask.shape) * scale / 2 + ink + 3)
        mx, my = self.points([middle])[0]
        x0, y0 = int(round(mx)) - reach_, int(round(my)) - reach_
        yy, xx = np.mgrid[: 2 * reach_, : 2 * reach_] - reach_ + 0.5
        cos, sin = math.cos(turn), math.sin(turn)
        u = (xx * cos + yy * sin) / scale + mask.shape[1] / 2 - 0.5
        v = (yy * cos - xx * sin) / scale + mask.shape[0] / 2 - 0.5
        shape = nd.map_coordinates(mask.astype(np.float32), [v, u], order=1) > 0.5
        self.put(x0, y0, nd.distance_transform_edt(~shape) <= ink, INK)
        found = np.stack([nd.map_coordinates(colour[..., c], [v, u], order=1, mode="nearest") for c in range(3)], -1)
        self.put(x0, y0, shape, np.clip(tone(found), 0, 1).astype(np.float32))

    def stone(self, polygon, stone, painting, tone, gap=3.0, rounding=5.0, ink=3.0, mirror=False):
        """Fits a painted stone into a polygon, with rounded corners and an ink line around it."""
        x0, y0, mask = self.region(polygon, ink)
        if ink >= 0:
            self.put(x0, y0, nd.distance_transform_edt(~mask) <= ink, INK)
        inner = nd.distance_transform_edt(mask) > gap + rounding * 0.35
        inner = nd.gaussian_filter(inner.astype(float), rounding * 0.6) > 0.5
        if inner.sum() < 12:
            return
        yy, xx = np.nonzero(inner)
        middle = (xx.mean(), yy.mean())
        mine = reach(inner, middle)
        dx, dy = xx - middle[0], yy - middle[1]
        angle = (np.arctan2(dy, dx) / (2 * np.pi) * ANGLES) % ANGLES
        low = angle.astype(int) % ANGLES
        part = angle - np.floor(angle)
        source, side = (np.roll(stone.reach[::-1], ANGLES // 2 + 1), -1) if mirror else (stone.reach, 1)
        there = lambda r: r[low] * (1 - part) + r[(low + 1) % ANGLES] * part
        scale = np.minimum(there(source) / there(mine), 4)
        colour = np.zeros((*mask.shape, 3), np.float32)
        colour[yy, xx] = tone(painting.sample(stone.middle[0] + side * dx * scale, stone.middle[1] + dy * scale), stone)
        self.put(x0, y0, inner, colour)


def calm(colour, solid, strength=0.055):
    """Evens out neighbours of nearly the same colour, so that brushwork does not turn into speckles."""
    total, weight = np.zeros_like(colour), np.zeros(solid.shape, np.float32)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            other = np.roll(colour, (dy, dx), (0, 1))
            share = np.exp(-((other - colour) ** 2).sum(-1) / (2 * strength**2)) * np.roll(solid, (dy, dx), (0, 1))
            total += other * share[..., None]
            weight += share
    return total / np.maximum(weight, 1e-6)[..., None]


def finish(canvas, snap, sharpen=0.45, line="ink_primary", inky=0.5, smooth=2):
    """Shrinks a picture to the game's size: ink lines stay lines, the rest becomes palette colours."""
    h, w = canvas.solid.shape
    small = lambda a: a.reshape(h // FINE, FINE, w // FINE, FINE, -1).mean((1, 3))
    solid = small(canvas.solid[..., None].astype(np.float32))[..., 0]
    is_ink = (np.abs(canvas.colour - INK).max(-1) < 0.004) & canvas.solid
    painted = (canvas.solid & ~is_ink).astype(np.float32)[..., None]
    share = small(painted)
    colour = small(canvas.colour * painted) / np.maximum(share, 1e-3)
    known = share[..., 0] > 0.05
    for _ in range(smooth):
        colour = calm(colour, known)
    soft = nd.gaussian_filter(colour * known[..., None], (1, 1, 0)) / np.maximum(nd.gaussian_filter(known.astype(float), 1), 0.05)[..., None]
    colour = np.clip(colour + sharpen * (colour - soft), 0, 1)
    out = np.zeros((*solid.shape, 4), np.uint8)
    out[..., :3] = snap(colour)
    out[1 - share[..., 0] / np.maximum(solid, 1e-3) > inky, :3] = SWATCHES[line]
    out[solid >= 0.5, 3] = 255
    out[solid < 0.5] = 0
    return out


def noise(rng, period, cells):
    """Smooth noise that repeats: a function of tile coordinates."""
    grid = rng.random((cells, cells))

    def at(x, y):
        u, v = x / period * cells, y / period * cells
        i, j = np.floor(u).astype(int), np.floor(v).astype(int)
        f, g = u - i, v - j
        f, g = f * f * (3 - 2 * f), g * g * (3 - 2 * g)
        pick = lambda a, b: grid[a % cells, b % cells]
        return (pick(i, j) * (1 - f) + pick(i + 1, j) * f) * (1 - g) + (pick(i, j + 1) * (1 - f) + pick(i + 1, j + 1) * f) * g

    return at


# --- floor ------------------------------------------------------------------------------------------------------

def cobbles(rng, repeat, per_tile=2, wobble=0.17, missing=0.14):
    """Irregular paving that repeats, as polygons in tile coordinates. Where a stone is missing, its neighbours grow."""
    n = repeat * per_tile
    shift = lambda: 0.5 + rng.uniform(-wobble, wobble) * per_tile
    spots = {(i, j): ((i + shift()) / per_tile, (j + shift()) / per_tile) for i in range(n) for j in range(n)}
    for spot in sorted(spots):
        around = [((spot[0] + a) % n, (spot[1] + b) % n) for a in (-1, 0, 1) for b in (-1, 0, 1)]
        if rng.random() < missing and all(place in spots for place in around):
            del spots[spot]
    wide = [(i, j) for i in range(-3, n + 3) for j in range(-3, n + 3) if (i % n, j % n) in spots]
    points = [(spots[i % n, j % n][0] + (i // n) * repeat, spots[i % n, j % n][1] + (j // n) * repeat) for i, j in wide]
    cells = Voronoi(points)
    return [cells.vertices[cells.regions[cells.point_region[k]]] for k, (i, j) in enumerate(wide) if 0 <= i < n and 0 <= j < n]


def over(canvas, mask, colour):
    """Lays a colour over part of the picture. mask is how much of it shows, from 0 to 1."""
    canvas.colour[:] = canvas.colour * (1 - mask[..., None]) + colour * mask[..., None]


def moss(canvas, x, y, chance, cover, period, where=0.0):
    """Clumps of moss with ragged edges that creep along the gaps between stones, dark below and light on top."""
    big, ragged, blades = (noise(chance, period, period * k) for k in (1, 5, 13))
    gaps = nd.gaussian_filter((np.abs(canvas.colour - INK).max(-1) < 0.004).astype(np.float32), 5, mode="wrap")
    height = 0.60 * big(x, y) + 0.24 * ragged(x, y) + 0.16 * blades(x, y) + 0.22 * gaps + where
    limit = np.quantile(height[canvas.solid], 1 - cover)
    lift = np.clip((height - limit) * 5, 0, 1) * 0.5 + 0.5 * blades(x + 0.02, y + 0.02)
    light = np.select([lift > 0.74, lift > 0.42], [np.array([0.392, 0.49, 0.243])[:, None, None]] * 1 + [np.array([0.231, 0.302, 0.169])[:, None, None]], np.array([0.184, 0.322, 0.255])[:, None, None])
    over(canvas, ((height > limit) & canvas.solid).astype(np.float32), np.moveaxis(light, 0, -1))


def puddles(canvas, x, y, chance, cover, period):
    """Shallow water: the stones show through, with a light rim where it catches the light."""
    big, small = noise(chance, period, period), noise(chance, period, period * 4)
    height = 0.8 * big(x, y) + 0.2 * small(x, y)
    limit = np.quantile(height, 1 - cover)
    wet = height > limit
    over(canvas, wet * 0.62, np.array([0.13, 0.25, 0.30]))
    deep = np.clip((height - limit) * 30, 0, 1)
    glint = wet & (deep < 0.16) & (small(x * 1.0 + 0.3, y) > 0.55)
    over(canvas, glint * 0.8, np.array([0.61, 0.65, 0.69]))
    streak = wet & (deep > 0.5) & (np.abs(small(x, y) - 0.5) < 0.025)
    over(canvas, streak * 0.55, np.array([0.39, 0.45, 0.50]))
    return wet


def blank_floor(repeat):
    canvas = Canvas(64 * repeat, 32 * repeat, (0, 0))
    canvas.solid[:] = True
    canvas.colour[:] = INK
    return canvas


def copies(polygon, repeat):
    """The places where a shape on a repeating floor shows, in game pixels."""
    for a in range(-2, 4):
        for b in range(-3, 3):
            shifted = [screen(x + a * repeat, y + b * repeat) for x, y in polygon]
            p = np.array(shifted)
            if (p.max(0) > -4).all() and (p.min(0) < (64 * repeat + 4, 32 * repeat + 4)).all():
                yield shifted


def slabs(canvas, painting, tile, repeat, tone, rng, whole=0.45):
    """One tile of square-cut paving: a whole slab, or two or four smaller ones."""
    x, y = tile
    kind = "whole" if rng.random() < whole else rng.choice(["along", "across", "four"])
    a, b = (0.5 if kind in ("along", "four") else 1), (0.5 if kind in ("across", "four") else 1)
    for i in range(round(1 / a)):
        for j in range(round(1 / b)):
            corner = (x + i * a, y + j * b)
            polygon = [corner, (corner[0] + a, corner[1]), (corner[0] + a, corner[1] + b), (corner[0], corner[1] + b)]
            stone, mirror, paint = rng.choice(painting.stones["floor"]), rng.random() < 0.5, tone(rng)
            for shifted in copies(polygon, repeat):
                canvas.stone(shifted, stone, painting, paint, gap=1.6, rounding=4, ink=-1, mirror=mirror)


def inlay(canvas, painting, repeat, every, wide, colour, shine=0.0):
    """Thin strips of metal along every so many tile edges."""
    x, y = world(canvas)
    for along, other in ((x, y), (y, x)):
        away = np.abs((along + every / 2) % every - every / 2)
        canvas.colour[(away < wide + 0.02)] = INK
        strip = away < wide
        light = 0.85 + shine + 0.25 * (np.sin(other * 9 + along * 3) > 0.3)
        canvas.colour[strip] = np.clip(colour * light[strip][:, None], 0, 1)


def gear_pit(canvas, painting, tile, repeat, tone, rng):
    """A brass frame around a dark pit with two gears from the sheet in it."""
    x, y = tile
    rim = 0.13
    outer = [(x, y), (x + 1, y), (x + 1, y + 1), (x, y + 1)]
    inner = [(x + rim, y + rim), (x + 1 - rim, y + rim), (x + 1 - rim, y + 1 - rim), (x + rim, y + 1 - rim)]
    bars = [[outer[k], outer[(k + 1) % 4], inner[(k + 1) % 4], inner[k]] for k in range(4)]
    paints = [tone(rng) for _ in bars]
    for frame in copies(outer, repeat):
        middle = sum(frame) / 4
        canvas.ink(frame, 0)
        canvas.picture(middle + (-9.5, -1.5), 19, painting.cutouts["small gear"], lambda c: c * 0.72, ink=2)
        canvas.picture(middle + (7.5, 1.5), 26, painting.cutouts["big gear"], lambda c: c * 0.95, ink=2)
        shift = frame[0] - screen(x, y)
        for bar, paint in zip(bars, paints):
            canvas.stone([screen(*p) + shift for p in bar], painting.stones["brass"][0], painting, paint, gap=0.8, rounding=2, ink=0)
        for p, q in zip(outer, inner):
            rivet(canvas, (screen(*p) + screen(*q)) / 2 + shift, 0.7)


def ash(canvas, x, y, chance, cover, period, where=0.0):
    """Pale drifts that thin out at the edges."""
    big, fine = noise(chance, period, period), noise(chance, period, period * 9)
    height = 0.7 * big(x, y) + 0.3 * fine(x, y) + where
    limit = np.quantile(height[canvas.solid], 1 - cover)
    deep = np.clip((height - limit) * 9, 0, 1)
    over(canvas, (deep > 0.02) * canvas.solid * (0.35 + 0.4 * deep), np.array([0.47, 0.46, 0.46]))


def bones(canvas, painting, repeat, rng, count):
    """Skulls and long bones, half sunk into the floor."""
    for _ in range(count):
        spot = (rng.uniform(0, repeat), rng.uniform(0, repeat))
        kind, mirror, turn = rng.random(), rng.random() < 0.5, rng.uniform(-0.5, 0.5)
        long, angle = rng.uniform(0.10, 0.16), rng.uniform(0, math.pi)
        for (place,) in copies([spot], repeat):
            for k in range(3 if kind < 0.6 else 2):
                lean = angle + k * 1.1
                off = np.array([math.cos(k * 2.3) * 5, math.sin(k * 2.3) * 2.5])
                bone(canvas, place + off, long * 45, lean)
            if kind < 0.6:
                canvas.picture(place, 9.5, painting.cutouts["skull"], lambda c: c * 0.9, mirror=mirror, ink=2, turn=turn)


def bone(canvas, middle, long, angle):
    ends = [middle + np.array([math.cos(angle), math.sin(angle) * 0.6]) * long * s / 2 for s in (-1, 1)]
    a, b = (np.array(p) for p in canvas.points(ends))
    reach_ = int(np.abs(b - a).max() / 2 + 12)
    x0, y0 = (int(round(v)) - reach_ for v in (a + b) / 2)
    yy, xx = np.mgrid[y0: y0 + 2 * reach_, x0: x0 + 2 * reach_] + 0.5
    d = b - a
    t = np.clip(((xx - a[0]) * d[0] + (yy - a[1]) * d[1]) / max(d @ d, 1e-6), 0, 1)
    away = np.hypot(xx - a[0] - t * d[0], yy - a[1] - t * d[1])
    knobs = np.minimum(np.hypot(xx - a[0], yy - a[1]), np.hypot(xx - b[0], yy - b[1])) - 1.6
    shape = np.minimum(away, knobs)
    canvas.put(x0, y0, shape < 5.5, INK)
    canvas.put(x0, y0, shape < 3.2, np.array([0.62, 0.58, 0.50]))
    canvas.put(x0, y0, (shape < 2.8) & (yy < a[1] + t * d[1] - 0.6), np.array([0.80, 0.76, 0.67]))


def veins(canvas, x, y, chance, period):
    """Fine pale lines in polished stone."""
    a, b = noise(chance, period, period * 2), noise(chance, period, period * 7)
    wave = 0.8 * a(x, y) + 0.2 * b(x, y)
    ink = np.abs(canvas.colour - INK).max(-1) < 0.004
    for level in (0.38, 0.55):
        line = (np.abs(wave - level) < 0.007) & (b(x + 0.3, y + 0.2) > 0.42) & ~ink
        over(canvas, line * 0.6, np.array([0.60, 0.58, 0.58]))


def paint_floor(painting, tone, seed, repeat, per_tile=2, missing=0.14):
    rng = random.Random(seed)
    canvas = blank_floor(repeat)
    for polygon in cobbles(rng, repeat, per_tile, missing=missing):
        stone, mirror, paint = rng.choice(painting.stones["floor"]), rng.random() < 0.5, tone(rng)
        for shifted in copies(polygon, repeat):
            canvas.stone(shifted, stone, painting, paint, gap=1.7, rounding=8, ink=-1, mirror=mirror)
    return canvas


def world(canvas):
    """The floor point under every fine pixel."""
    h, w = canvas.solid.shape
    sx = (np.arange(w) + 0.5) / FINE + canvas.origin[0]
    sy = ((np.arange(h) + 0.5) / FINE + canvas.origin[1])[:, None]
    return (sx / 32 + sy / 16) / 2, (sy / 16 - sx / 32) / 2


# --- walls ------------------------------------------------------------------------------------------------------

def clear_of_edge(cut, room=0.14):
    """Moves a gap between two stones away from the edge of a tile, where a wall can end."""
    near = cut - round(cut)
    return round(cut) + math.copysign(room, near) if abs(near) < room else cut


def course(rng, length, shortest=0.30, longest=0.62):
    """Splits a row of stones over a length, which repeats. Gives where each one starts and ends."""
    cuts = [rng.uniform(0, 0.3)]
    while cuts[-1] < length + cuts[0] - longest - shortest:
        cuts.append(cuts[-1] + rng.uniform(shortest, longest))
    rest = length + cuts[0] - cuts[-1]
    if rest > longest:
        cuts.append(cuts[-1] + rest / 2)
    cuts = [clear_of_edge(cut) for cut in cuts]
    return list(zip(cuts, [*cuts[1:], length + cuts[0]]))


class Box:
    """A block of stone. from_ and to are along the wall, out is how far it sticks out, and deep how far it goes in."""

    def __init__(self, rng, from_, to, low, high, out=0.0, deep=THICK, kind="stone"):
        self.from_, self.to, self.low, self.high, self.out, self.deep, self.kind = from_, to, low, high, out, deep, kind
        self.seed = rng.random()


def build(rng, rows, period, ragged=0.35, special=None, shortest=0.30, longest=0.62):
    """
    The stones of a wall that repeats. Some stones of the top row are missing, but never at the edge of a tile.
    special names the rows that are not stone, such as {2: "brass"}.
    """
    boxes = []
    for row in range(rows):
        kind = (special or {}).get(row, "stone")
        low, high = row * COURSE, (row + 1) * COURSE
        if kind != "stone":
            step = {"brass": 1.0, "skulls": 0.25}[kind]
            boxes += [Box(rng, k * step, (k + 1) * step, low, high, 0.04 if kind == "brass" else -0.03, kind=kind)
                      for k in range(round(period / step))]
            continue
        for a, b in course(rng, period, shortest, longest):
            top = row == rows - 1
            crosses = math.floor(b - 1e-6) > math.floor(a) or min(a % 1, -b % 1) < 0.06
            if top and rows > 1 and not crosses and rng.random() < ragged * 1.6:
                continue
            uneven = rng.uniform(-0.05, 0.03) * min(1, ragged * 3) if top and not crosses else 0
            boxes.append(Box(rng, a, b, low, high + uneven, rng.uniform(0, 0.035)))
    return boxes


def paint_box(canvas, painting, side, line, box, tones, shift=0.0, wobble=0.022, rounding=9, ink=2.5):
    """Paints the three faces of a block that the player sees. side "right" is a wall along x, "left" one along y."""
    rng = random.Random(box.seed)
    a, b, z0, z1 = box.from_ + shift, box.to + shift, box.low, box.high
    near, far = line + box.out, line - box.deep
    at = (lambda u, d, z: screen(u, d, z)) if side == "right" else (lambda u, d, z: screen(d, u, z))
    faces = [
        (side, [at(a, near, z0), at(b, near, z0), at(b, near, z1), at(a, near, z1)]),
        ("top", [at(a, near, z1), at(b, near, z1), at(b, far, z1), at(a, far, z1)]),
        ("dark" if side == "right" else "end", [at(b, near, z0), at(b, far, z0), at(b, far, z1), at(b, near, z1)]),
    ]
    for _, polygon in faces:
        canvas.ink(polygon, ink)
    if box.kind == "skulls":
        grow = rng.uniform(0.92, 1.08)
        canvas.picture(at((a + b) / 2, near, (z0 + z1) / 2 - 0.01), 9.6 * grow, painting.cutouts["skull"], tones["skull"][side],
                       mirror=side == "left", ink=1.5, turn=rng.uniform(-0.12, 0.12))
        return
    metal = box.kind == "brass"
    for kind, polygon in faces:
        paint = tones["brass"][kind](rng) if metal else tones[kind](rng)
        loose = 0 if metal else wobble
        polygon = [p + np.array([rng.uniform(-loose, loose) * 32, rng.uniform(-loose, loose) * UP]) for p in polygon]
        canvas.stone(polygon, rng.choice(painting.stones["brass" if metal else kind]), painting, paint, gap=min(1.0, ink * 0.4),
                     rounding=3 if metal else rounding, ink=-1, mirror=(kind == "top" or metal) and rng.random() < 0.5)
    if metal:
        for u in (0.08, 0.5, 0.92):
            rivet(canvas, at(a + (b - a) * u, near, (z0 + z1) / 2))


def rivet(canvas, middle, size=1.0):
    x, y = canvas.points([middle])[0]
    for reach_, colour, off in ((5.5, INK, 0), (4.2, SWATCHES["tarnished_brass"] / 255, 0), (2.4, SWATCHES["burlap_highlight"] / 255, -0.8)):
        r = reach_ * size
        yy, xx = np.mgrid[-8:9, -8:9]
        canvas.put(int(round(x)) - 8, int(round(y)) - 8, (xx - off) ** 2 + (yy - off) ** 2 <= r * r, colour)


def paint_wall(painting, tones, side, boxes, period, above, below=0):
    """One period of a wall, with the start of the next ones on both sides."""
    canvas = Canvas(32 * period, 16 * period + above + below, (0 if side == "right" else -32 * period, -above))
    for low in sorted({box.low for box in boxes}):
        row = sorted((box for box in boxes if box.low == low), key=lambda box: box.from_)
        for turn in (-1, 0, 1):
            for box in row:
                paint_box(canvas, painting, side, 0.0, box, tones, shift=turn * period)
    return canvas


def on_wall(canvas, side):
    """Where every fine pixel is on a wall: how far along it, and how high."""
    h, w = canvas.solid.shape
    sx = (np.arange(w) + 0.5) / FINE + canvas.origin[0]
    sy = ((np.arange(h) + 0.5) / FINE + canvas.origin[1])[:, None]
    along = (sx if side == "right" else -sx) / 32 * np.ones_like(sy)
    return along, (along * 16 - sy) / UP


def paint_cap(painting, tones, side, rows, above, seed, special=None):
    """The end of a wall that the player looks at, 16 px wide."""
    rng = random.Random(seed)
    canvas = Canvas(16, above + 8, (0 if side == "right" else -16, -above))
    for row in range(rows):
        paint_box(canvas, painting, side, 0.0, Box(rng, -0.5, 0, row * COURSE, (row + 1) * COURSE, 0.015, kind="brass" if (special or {}).get(row) == "brass" else "stone"), tones)
    return canvas


def stone_tone(tints, contrast=0.85, spread=0.03):
    """Recolours a painted stone: its brushwork stays, its average colour becomes one of the tints."""
    colours, weights = zip(*tints)

    def choose(rng):
        target = np.array(rng.choices(colours, weights)[0]) + rng.gauss(0, spread)

        def paint(colour, stone):
            change = (colour - stone.mean) * contrast
            grey = change.mean(-1, keepdims=True)
            return np.clip(target + 0.45 * change + 0.55 * grey, 0, 1)

        return paint

    return choose


def wall_tones(tints, lights):
    """The same tints on every face, lit from the top left."""
    return {
        face: stone_tone([(tuple(c * light for c in colour), weight) for colour, weight in tints], 0.95, 0.025)
        for face, light in lights.items()
    }


def paint_pillar(painting, tones, seed, rows=3):
    """A broken pillar on the middle of its tile. The origin is the tile's top corner."""
    rng = random.Random(seed)
    canvas = Canvas(64, 80, (-32, -44))
    half = 0.44
    layers = [(half, 0.0, 0.16)] + [(0.34, 0.16 + k * 0.27, 0.16 + (k + 1) * 0.27) for k in range(rows)]
    for number, (size, low, high) in enumerate(layers):
        split = 0.5 + rng.uniform(-0.12, 0.12)
        last = number == len(layers) - 1
        for a, b in ((0.5 - size, split), (split, 0.5 + size)):
            top = high - (rng.uniform(0.08, 0.2) if last and a > 0.4 else 0)
            paint_box(canvas, painting, "right", 0.5 + size, Box(rng, a, b, low, top, 0, 2 * size), tones, rounding=8)
    return canvas


def shade_wall(canvas, side):
    """A little darker towards the floor. Ink lines stay ink."""
    _, high = on_wall(canvas, side)
    light = np.clip(0.80 + 0.17 * high, 0.75, 1.0)[..., None]
    ink = (np.abs(canvas.colour - INK).max(-1) < 0.004)[..., None]
    canvas.colour[:] = np.where(ink, canvas.colour, canvas.colour * light)


def paint_planks(painting, seed, repeat):
    """Old beams over a dark drop, for the rafters."""
    rng, chance = random.Random(seed), np.random.default_rng(seed)
    canvas = Canvas(64 * repeat, 32 * repeat, (0, 0))
    canvas.solid[:] = True
    x, y = world(canvas)
    grain = noise(chance, repeat, repeat * 24)
    wide = noise(chance, repeat, repeat * 3)
    canvas.colour[:] = INK
    boards = 5
    board = np.floor((x % repeat) * boards).astype(int)
    across = (x * boards) % 1
    tint = np.array([rng.uniform(-0.05, 0.05) for _ in range(boards * repeat)])[board]
    light = 0.30 + tint + 0.16 * (grain(x * 1.0, y * 0.12 * 1.0) - 0.5) + 0.10 * (wide(x, y) - 0.5) + 0.10 * (across < 0.22) - 0.08 * (across > 0.8)
    joint = np.array([rng.uniform(0, repeat) for _ in range(boards * repeat)])[board]
    gap = (across < 0.10) | (np.abs((y - joint + repeat / 2) % repeat - repeat / 2) < 0.03)
    colour = np.array([1.18, 0.86, 0.62]) * light[..., None]
    canvas.colour[:] = np.where(gap[..., None], INK, np.clip(colour, 0, 1))
    return canvas


def flood(canvas, chance, repeat, strength, tint=(0.13, 0.25, 0.31)):
    """Covers a floor with water. The ripples are light broken lines."""
    x, y = world(canvas)
    a, b = noise(chance, repeat, repeat * 3), noise(chance, repeat, repeat * 9)
    over(canvas, np.full(x.shape, strength), np.array(tint))
    wave = 0.75 * a(x, y) + 0.25 * b(x, y)
    for level, colour, show in ((0.5, (0.30, 0.44, 0.50), 0.85), (0.62, (0.55, 0.62, 0.66), 0.7)):
        line = (np.abs(wave - level) < 0.012) & (b(x + 0.4, y) > 0.48)
        over(canvas, line * show, np.array(colour))
    over(canvas, (wave < 0.36) * 0.35, np.array([0.09, 0.11, 0.15]))


# --- the painted grate ------------------------------------------------------------------------------------------

GRATE = [(122, 346), (277, 266), (277, 374), (122, 454)]  # on the sheet: top left, top right, bottom right, bottom left


def keep_tile(canvas, side):
    """Cuts a wall down to its first tile."""
    if side == "right":
        columns = np.s_[:, : 32 * FINE]
    else:
        columns = np.s_[:, -32 * FINE:]
        canvas.origin = np.array([-32.0, canvas.origin[1]])
    rows = int(-canvas.origin[1] + 16) * FINE
    canvas.colour, canvas.solid = canvas.colour[columns][:rows], canvas.solid[columns][:rows]


def paint_grate(canvas, painting, side, low=0.02, high=0.78):
    """The crawl-vent from the sheet, exactly one tile wide, on a wall that starts at the canvas origin's tile."""
    along, up = on_wall(canvas, side)
    u = (1 - along) if side == "left" else along
    v = (high - up) / (high - low)
    inside = (u > 0.02) & (u < 0.98) & (v > 0) & (v < 1)
    p = [np.array(q, float) for q in GRATE]
    u2 = np.clip((u - 0.02) / 0.96, 0, 1)
    x = p[0][0] + (p[1][0] - p[0][0]) * u2
    y = (p[0][1] + (p[1][1] - p[0][1]) * u2) * (1 - v) + (p[3][1] + (p[2][1] - p[3][1]) * u2) * v
    picture = np.clip(painting.sample(x, y) * 1.05, 0, 1)
    canvas.colour[inside] = picture[inside]
    canvas.solid |= inside


def cut_start(sprite, side, rows):
    """Squares off the top of a wall that starts here. A strip that carries on has a slanted end instead."""
    h, w = sprite.shape[:2]
    from_start = (np.arange(w) + 0.5) if side == "right" else (w - np.arange(w) - 0.5)
    edge = h - 16 - rows * COURSE * UP - from_start / 2
    y = np.arange(h)[:, None] + 0.5
    out = sprite.copy()
    out[(y < edge) & (sprite[..., 3] > 0)] = 0
    rim = (y >= edge) & (y < edge + 1.2) & (sprite[..., 3] > 0) & (from_start < 12)
    out[rim] = (*SWATCHES["ink_primary"], 255)
    return out


# --- doors, stairs and other things -----------------------------------------------------------------------------

OAK = np.array([0.36, 0.25, 0.165])
IRON = np.array([0.36, 0.33, 0.33])


def face(canvas, quad, paint, ink=2.5):
    """Fills a slanted rectangle. paint gets how far along (0 to 1) and how far up (0 to 1) every pixel is."""
    if ink >= 0:
        canvas.ink(quad, ink)
    x0, y0, mask = canvas.region(quad, 0)
    p = np.array(canvas.points(quad))
    yy, xx = np.nonzero(mask)
    inverse = np.linalg.inv(np.stack([p[1] - p[0], p[3] - p[0]], 1))
    u, v = inverse @ (np.stack([xx + x0 + 0.5, yy + y0 + 0.5]) - p[0][:, None])
    colour = np.zeros((*mask.shape, 3), np.float32)
    colour[yy, xx] = np.clip(paint(u, v), 0, 1)
    canvas.put(x0, y0, mask, colour)


def wood(boards, tint, rng, light=1.0, gap=0.09):
    """Upright boards with grain. The gaps between them are ink."""
    shades = np.array([rng.uniform(0.88, 1.12) for _ in range(boards + 1)])
    start = rng.uniform(0, 9)

    def paint(u, v):
        board = np.clip((u * boards).astype(int), 0, boards)
        across = u * boards - board
        grain = 0.05 * np.sin(across * 17 + np.sin(v * 5 + board * 2 + start) * 1.5) + 0.05 * np.sin(v * 3 + board)
        shine = 0.08 * (across < 0.25) - 0.07 * (across > 0.8)
        colour = np.asarray(tint) * (light * shades[board] + grain + shine)[:, None]
        return np.where((across < gap)[:, None], INK, colour)

    return paint


def plain(tint, light=1.0):
    return lambda u, v: np.asarray(tint) * (light * (0.94 + 0.12 * v))[:, None]


def place(side):
    """From how far along and how high (or how deep) to game pixels, on a wall or flat on the floor."""
    if side == "right":
        return lambda u, v: screen(u, 0.036, v)
    if side == "left":
        return lambda u, v: screen(0.036, 1 - u, v)
    return lambda u, v: screen(u, 1 - v)


def crack(canvas, side, rng):
    """A jagged crack that forks, with a light edge on one side."""
    at, high = place(side), 0.80 if side != "flat" else 0.92
    paths = []
    points = [(0.5 + rng.uniform(-0.08, 0.08), high * 0.02)]
    while points[-1][1] < high:
        u, v = points[-1]
        points.append((min(0.82, max(0.18, u + rng.uniform(-0.17, 0.17))), v + rng.uniform(0.08, 0.15)))
    paths.append((points, 1.0))
    for _ in range(4):
        u, v = rng.choice(points[1:-1])
        way = rng.choice((-1, 1))
        branch = [(u, v)]
        for _ in range(3):
            u, v = u + way * rng.uniform(0.07, 0.14), v + rng.uniform(-0.05, 0.10)
            branch.append((min(0.95, max(0.05, u)), min(high, max(0.02, v))))
        paths.append((branch, 0.6))
    h, w = canvas.solid.shape
    for shift, colour, wide in (((1.4, 1.2), np.array([0.61, 0.62, 0.62]), 1.6), ((0, 0), INK, 2.4)):
        sheet = Image.new("L", (w, h))
        draw = ImageDraw.Draw(sheet)
        for path, size in paths:
            line = [tuple((np.array(p) + np.array(shift) * FINE * 0.5)) for p in canvas.points([at(*p) for p in path])]
            draw.line(line, fill=255, width=max(1, round(wide * size * FINE)), joint="curve")
        if wide > 2:
            middle = canvas.points([at(*points[len(points) // 2])])[0]
            draw.regular_polygon((*middle, 3.4 * FINE), 7, rotation=rng.uniform(0, 50), fill=255)
        shape = (np.asarray(sheet) > 127) & canvas.solid
        canvas.colour[shape] = colour


def bolt(canvas, side, rng):
    """An oak door, or a hatch in the floor, with iron bands and a bolt."""
    at, high = place(side), 0.80 if side != "flat" else 0.94
    low = 0.0 if side != "flat" else 0.06
    light = {"right": 1.0, "left": 0.85, "flat": 0.95}[side]
    quad = lambda a, b, c, d: [at(a, c), at(b, c), at(b, d), at(a, d)]
    face(canvas, quad(0.07, 0.93, low, high), wood(5, OAK, rng, light))
    for v in (0.2, 0.75):
        v = low + v * (high - low)
        face(canvas, quad(0.07, 0.93, v - 0.045, v + 0.045), plain(IRON, light), ink=1)
        for u in (0.16, 0.5, 0.84):
            rivet(canvas, at(u, v), 0.7)
    middle = (low + high) / 2
    face(canvas, quad(0.52, 0.97, middle - 0.035, middle + 0.035), plain(np.array([0.60, 0.63, 0.67]), light), ink=2)
    face(canvas, quad(0.62, 0.70, middle - 0.08, middle + 0.08), plain(IRON, light), ink=1)


def paint_slab(painting, tone, seed):
    """One tile of flat stone, lying on the floor."""
    rng = random.Random(seed)
    canvas = Canvas(64, 32, (-32, 0))
    corners = [screen(0, 0), screen(1, 0), screen(1, 1), screen(0, 1)]
    canvas.ink(corners, 0)
    canvas.stone(corners, rng.choice(painting.stones["floor"]), painting, tone(rng), gap=1.5, rounding=4, ink=-1)
    return canvas


def dimmed(tones, light):
    """The same stones with less light on them."""
    def dim(choose):
        def chosen(rng):
            paint = choose(rng)
            return lambda colour, stone: paint(colour, stone) * light
        return chosen

    return {kind: dim(choose) for kind, choose in tones.items() if callable(choose)}


def paint_stairs(painting, tones, seed, steps=5):
    """Steps that go down into the dark, towards the player, inside a rim of stones."""
    rng = random.Random(seed)
    canvas = Canvas(64, 40, (-32, -6))
    rim = 0.13
    hole = [screen(rim, rim), screen(1 - rim, rim), screen(1 - rim, 1 - rim), screen(rim, 1 - rim)]
    canvas.ink([screen(0, 0), screen(1, 0), screen(1, 1), screen(0, 1)], 0)
    deep = Canvas(64, 40, (-32, -6))
    size, drop = (1 - 2 * rim) / steps, 0.085
    for k in range(steps):
        block = Box(rng, rim, 1 - rim, -(k + 1) * drop, -k * drop, 0, size)
        paint_box(deep, painting, "right", rim + (k + 1) * size, block, dimmed(tones, max(0.1, 1 - 0.21 * k)), wobble=0, rounding=2, ink=1)
    x0, y0, mask = canvas.region(hole, 0)
    window = np.zeros(canvas.solid.shape, bool)
    window[y0: y0 + mask.shape[0], x0: x0 + mask.shape[1]] = mask
    show = window & deep.solid
    canvas.colour[show] = deep.colour[show]
    for side, line, deepness in (("right", rim, rim), ("left", rim, rim), ("left", 1.0, rim), ("right", 1.0, rim)):
        cuts = [0, 0.33 + rng.uniform(-0.05, 0.05), 0.67 + rng.uniform(-0.05, 0.05), 1]
        for a, b in zip(cuts, cuts[1:]):
            paint_box(canvas, painting, side, line, Box(rng, a, b, -0.02, 0.09, 0, deepness), tones, wobble=0.008, rounding=4)
    return canvas


def paint_dumbwaiter(painting, here):
    """An oak lift shaft with a pulley on top. When the lift is up, its light shows."""
    rng = random.Random(9)
    canvas = Canvas(64, 96, (-32, -72))
    x0, x1, y0, y1, top = 0.16, 0.84, 0.26, 0.82, 1.32
    quad = lambda p, q, a, b: [screen(*p, a), screen(*q, a), screen(*q, b), screen(*p, b)]
    front, back, corner = (x0, y1), (x1, y0), (x1, y1)
    face(canvas, quad(corner, back, 0, top), wood(3, OAK, rng, 0.72, 0.2))
    face(canvas, quad(front, corner, 0, top), wood(5, OAK, rng, 1.0))
    face(canvas, [screen(x0, y1, top), screen(x1, y1, top), screen(x1, y0, top), screen(x0, y0, top)], wood(5, OAK, rng, 1.22))
    along = lambda a, b, c, d: quad((x0 + a * (x1 - x0), y1), (x0 + b * (x1 - x0), y1), c, d)

    def inside(u, v):
        if not here:
            return np.where((v > 0.9)[:, None], np.array([0.15, 0.13, 0.16]), np.array([0.095, 0.086, 0.11]))
        glow = np.clip(1.15 - 1.1 * np.hypot((u - 0.5) * 1.2, v - 0.45), 0.2, 1)[:, None]
        return np.array([0.95, 0.66, 0.27]) * glow

    face(canvas, along(0.14, 0.86, 0.16, 0.98), inside, ink=3)
    if here:
        face(canvas, along(0.16, 0.84, 0.18, 0.28), plain(OAK, 1.35), ink=1.5)
    else:
        for u in (0.36, 0.5, 0.64):
            face(canvas, along(u - 0.02, u + 0.02, 0.16, 0.98), plain(np.array([0.48, 0.36, 0.25])), ink=0.8)
    for low in (0.02, 1.10):
        face(canvas, along(0, 1, low, low + 0.11), plain(IRON), ink=1.5)
        face(canvas, quad(corner, back, low, low + 0.11), plain(IRON, 0.62), ink=1.5)
        for u in (0.08, 0.5, 0.92):
            rivet(canvas, screen(x0 + u * (x1 - x0), y1, low + 0.055), 0.7)
    canvas.picture(screen(0.5, 0.54, top + 0.17), 17, painting.cutouts["small gear"], ink=2.5)
    return canvas


def paint_body(painting, rng):
    """What is left of someone: a skull and bones."""
    canvas = Canvas(48, 32, (-24, -16))
    for k in range(5):
        angle = rng.uniform(0, math.pi)
        bone(canvas, np.array([rng.uniform(-11, 11), rng.uniform(-4, 5)]), rng.uniform(6, 10), angle)
    canvas.picture((rng.uniform(-7, 7), rng.uniform(-3, 1)), 11.5, painting.cutouts["skull"], lambda c: c * 0.95,
                   mirror=rng.random() < 0.5, ink=3, turn=rng.uniform(-0.6, 0.6))
    return canvas


def paint_broken_gear(painting, rng):
    """A rusty sword, a snapped blade and loose cogs."""
    canvas = Canvas(48, 32, (-24, -16))
    colour, mask = painting.cutouts["sword"]
    h, w = mask.shape
    yy, xx = np.mgrid[:h, :w]
    stump = mask & (xx / w - yy / h < rng.uniform(-0.15, 0.05))
    canvas.picture((rng.uniform(-3, 9), rng.uniform(-6, -3)), 8, painting.cutouts["small gear"], ink=2.5)
    canvas.picture((rng.uniform(-10, -6), rng.uniform(-2, 3)), 17, (colour, stump), ink=2.5, turn=rng.uniform(-0.3, 0.6))
    canvas.picture((rng.uniform(5, 9), rng.uniform(1, 5)), 19, (colour, mask), mirror=rng.random() < 0.5, ink=2.5, turn=rng.uniform(0.35, 0.7))
    return canvas


def scorch(rng):
    """A burnt patch: ink in the middle, thinning out in dots. Already at the game's size."""
    chance = np.random.default_rng(rng.randrange(10**6))
    yy, xx = np.mgrid[:32, :48] + 0.5
    away = np.hypot((xx - 24) / 22, (yy - 16) / 13)
    spikes = 0.16 * np.sin(np.arctan2(yy - 16, (xx - 24) * 0.6) * 7 + rng.uniform(0, 6)) + 0.10 * noise(chance, 48, 12)(xx, yy)
    strength = 1 - away - spikes
    out = np.zeros((32, 48, 4), np.uint8)
    out[(strength > 0.42) | ((strength > 0.12) & (chance.random((32, 48)) < strength * 1.6))] = (*SWATCHES["ink_primary"], 255)
    return out
