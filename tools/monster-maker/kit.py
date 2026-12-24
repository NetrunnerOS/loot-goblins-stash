"""Turns a painting of a character into a puppet and its moves into finished sprites.

A painting is cut into parts with polygons, in the pixels of the picture that was used for tracing. Each part can turn, move or
stretch. The moves are worked out at four times the size of the sprite and finished in the 30 colours of the palette."""
import functools, json, math, pathlib
import cv2, numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
from skimage.color import deltaE_ciede2000, rgb2lab

HERE = pathlib.Path(__file__).resolve().parent
SS = 4


REPO = HERE.parents[1]


def _palette():
    found = {}

    def walk(node, name=''):
        if isinstance(node, dict):
            for k, v in node.items():
                walk(v, k)
        elif isinstance(node, list):
            for v in node:
                walk(v, name)
        elif isinstance(node, str) and len(node) == 7 and node[0] == '#':
            found.setdefault(node[1:].upper(), name)
    walk(json.loads((REPO / 'manifests/art/palette.json').read_text()))
    return found


NAMES = _palette()
HEX = [h for h in NAMES if h not in ('000000', 'FFFFFF')]
PAL = np.array([[int(h[i:i + 2], 16) for i in (0, 2, 4)] for h in HEX], np.uint8)
INK = np.array([0x16, 0x14, 0x1A], np.uint8)
GREENS = ('58B847', '647D3E', '3B4D2B', '2F5241', '264653')
VIOLETS = ('472254', '9D4EDD')
_tables = {}


def snap(rgb, ban=()):
    """The nearest palette colour, by how different it looks. ban: colours this character does without."""
    ban = tuple(sorted(ban))
    if ban not in _tables:
        n = 32
        g = (np.arange(n) + .5) / n
        lab = rgb2lab(np.stack(np.meshgrid(g, g, g, indexing='ij'), -1).reshape(1, -1, 3))[0]
        keep = [i for i, h in enumerate(HEX) if h not in ban]
        pal = rgb2lab(PAL[None] / 255.)[0]
        d = np.stack([deltaE_ciede2000(lab, np.broadcast_to(pal[i], lab.shape)) for i in keep], 1)
        _tables[ban] = PAL[np.array(keep)[d.argmin(1)]].reshape(n, n, n, 3)
    q = (np.clip(rgb, 0, .9999) * 32).astype(int)
    return _tables[ban][q[..., 0], q[..., 1], q[..., 2]]


class Layer:
    """rgba: colour already multiplied by how solid it is. stuff: which material each pixel is made of, see Painting.stuff."""

    def __init__(self, rgba, stuff=None):
        self.rgba = rgba
        self.stuff = np.zeros(rgba.shape[:2], np.uint8) if stuff is None else stuff

    def tint(self, k):
        c = self.rgba.copy()
        c[..., :3] = np.minimum(c[..., :3] * np.array(k, np.float32), c[..., 3:])
        return Layer(c, self.stuff)

    def fade_below(self, keep):
        """keep: a mask. What lies outside it goes."""
        return Layer(self.rgba * keep[..., None], self.stuff)


def over(below, *above):
    c, t = below.rgba, below.stuff
    for a in above:
        c = a.rgba + c * (1 - a.rgba[..., 3:])
        t = np.where(a.rgba[..., 3] > .5, a.stuff, t)
    return Layer(c, t)


def rot(deg):
    r = math.radians(deg)
    return np.array([[math.cos(r), -math.sin(r)], [math.sin(r), math.cos(r)]])


def unit(v):
    v = np.array(v, float)
    return v / max(np.hypot(*v), 1e-9)


class Joint:
    """Where a part goes: out = M (in - pin) + to."""

    def __init__(self, M=np.eye(2), pin=(0, 0), to=(0, 0)):
        self.M, self.b = np.array(M, float), np.array(to, float) - np.array(M, float) @ np.array(pin, float)

    def __matmul__(self, other):
        j = Joint()
        j.M, j.b = self.M @ other.M, self.M @ other.b + self.b
        return j

    def __call__(self, p):
        return self.M @ np.array(p, float) + self.b


def turn(pin, deg=0, shift=(0, 0), stretch=(1, 1)):
    return Joint(rot(deg) @ np.diag(stretch), pin, np.array(pin, float) + np.array(shift, float))


def bone(p0, p1, q0, q1, wide=1.):
    """Lays the line p0-p1 on q0-q1. A stretched limb does not get thicker."""
    p0, p1, q0, q1 = [np.array(v, float) for v in (p0, p1, q0, q1)]
    d, e = p1 - p0, q1 - q0
    u, v = unit(d), unit(e)
    A = np.array([[u[0], u[1]], [-u[1], u[0]]])
    B = np.array([[v[0], -v[1]], [v[1], v[0]]])
    return Joint(B @ np.diag([np.hypot(*e) / np.hypot(*d), wide]) @ A, p0, q0)


def bend(hip, foot, a, b, side=1):
    """The knee between a hip and a foot. side: which way it points."""
    h, f = np.array(hip, float), np.array(foot, float)
    d = f - h
    L = min(np.hypot(*d), (a + b) * .998)
    u = unit(d)
    x = (a * a - b * b + L * L) / (2 * L)
    return h + u * x + np.array([-u[1], u[0]]) * math.sqrt(max(a * a - x * x, 0)) * side


class Painting:
    """scale: sprite pixels per pixel of the traced picture. pivot: the point of the picture that stands on the floor.
    height: how far down the sprite that point is, as a share."""

    def __init__(self, image, scale, pivot, size, solid=None, height=.9):
        self.size, self.k, self.n = size, scale * SS, size * SS
        self.pivot = np.array(pivot, float)
        self.foot = np.array([size * .5, size * height]) * SS
        self.rgb = self._shrink(np.asarray(image.convert('RGB'))).astype(np.float32) / 255
        self.solid = 1 if solid is None else self._shrink(solid.astype(np.float32), cv2.BORDER_CONSTANT)
        self.stuff = np.zeros((self.n, self.n), np.uint8)
        self.families = [()]

    def made_of(self, colours, where):
        """Holds an area to a few palette colours, so that iron stays iron. where: polygons, or a mask."""
        if not isinstance(where, np.ndarray):
            where = self.mask(*where) > .5
        self.families.append(tuple(h for h in HEX if h not in colours.split()))
        self.stuff[where] = len(self.families) - 1

    def dull(self, below=.3, light=.2, blur=2., inside=None):
        """Where the painting is grey: iron, steel and stone."""
        c = nd.gaussian_filter(self.rgb, (blur, blur, 0))
        m = ((c.max(-1) - c.min(-1)) / np.maximum(c.max(-1), .01) < below) & (c.max(-1) > light)
        return m if inside is None else m & (self.mask(*inside) > .5)

    def hue(self, low, high, colourful=.2, blur=1.5):
        """Where the painting has a hue between two angles (0 red, 60 yellow, 120 green, 240 blue)."""
        hsv = cv2.cvtColor(nd.gaussian_filter(self.rgb, (blur, blur, 0)), cv2.COLOR_RGB2HSV)
        h = hsv[..., 0]
        return ((h >= low) & (h <= high) if low <= high else (h >= low) | (h <= high)) & (hsv[..., 1] > colourful)

    def _shrink(self, im, border=cv2.BORDER_REPLICATE):
        # In two steps, because moving and shrinking at once would skip pixels.
        im = cv2.resize(im, None, fx=self.k, fy=self.k, interpolation=cv2.INTER_AREA if self.k < 1 else cv2.INTER_CUBIC)
        off = self.foot - self.pivot * self.k
        return cv2.warpAffine(im, np.array([[1, 0, off[0]], [0, 1, off[1]]]), (self.n, self.n), flags=cv2.INTER_LINEAR, borderMode=border)

    def at(self, p):
        """From the traced picture to the working picture."""
        return (np.array(p, float) - self.pivot) * self.k + self.foot

    def mask(self, *polys, line=0):
        m = Image.new('L', (self.n * 2, self.n * 2))
        d = ImageDraw.Draw(m)
        for poly in polys:
            q = [tuple(self.at(p) * 2) for p in poly]
            if line:
                d.line(q, fill=255, width=round(line * self.k * 2), joint='curve')
            else:
                d.polygon(q, fill=255)
        return np.asarray(m.resize((self.n, self.n), Image.BOX)).astype(np.float32) / 255

    def cut(self, *polys, hide=(), gain=None, minus=(), colours=None):
        """hide: areas inside the part that something else covers in the painting. They are filled in from around them.
        colours: what the whole part is made of, where that differs from what the painting shows there."""
        rgb = self.rgb
        m = self.mask(*polys)
        if not hide:
            m = m * self.solid
        if minus:
            m = m * (1 - self.mask(*minus))
        if hide:
            h = self.mask(*hide) > .01
            m = m * np.where(h, 1, self.solid)
            bad = ((h | (m < .5)) & (nd.binary_dilation(m > 0, iterations=3))).astype(np.uint8)
            good = (m >= .5) & ~h
            i = nd.distance_transform_edt(~good, return_distances=False, return_indices=True)
            near = (rgb[i[0], i[1]] * 255).astype(np.uint8)
            fixed = cv2.inpaint((rgb * 255).astype(np.uint8), bad, 6, cv2.INPAINT_TELEA)
            mix = cv2.addWeighted(fixed, .5, near, .5, 0).astype(np.float32) / 255
            rgb = np.where(bad[..., None] > 0, mix, rgb)
        if gain is not None:
            rgb = np.clip(rgb * np.array(gain, np.float32), 0, 1)
        stuff = self.stuff
        if colours:
            self.families.append(tuple(h for h in HEX if h not in colours.split()))
            stuff = np.where(self.mask(*hide) > .5, len(self.families) - 1, stuff).astype(np.uint8)
        return Layer(np.concatenate([rgb * m[..., None], m[..., None]], -1).astype(np.float32), stuff)

    def flat(self, colour, *polys):
        m = self.mask(*polys)[..., None]
        return Layer(np.concatenate([m * np.array([int(colour[i:i + 2], 16) / 255 for i in (0, 2, 4)], np.float32), m], -1))

    def place(self, layer, joint):
        """joint: in pixels of the traced picture."""
        A = joint.M
        b = self.foot + self.k * (joint.b - self.pivot + A @ (self.pivot - self.foot / self.k))
        W = np.array([[A[0, 0], A[0, 1], b[0]], [A[1, 0], A[1, 1], b[1]]])
        return Layer(cv2.warpAffine(layer.rgba, W, (self.n, self.n), flags=cv2.INTER_LINEAR, borderValue=0),
                     cv2.warpAffine(layer.stuff, W, (self.n, self.n), flags=cv2.INTER_NEAREST, borderValue=0))


class Pull:
    """Moves a limb that stays part of the whole, as if the painting were rubber.

    along: a line down the middle of the limb. reach: how far to each side it moves fully. soft: how far the pull fades out beyond that.
    how: the movement, in the words of Biped's body parts."""

    def __init__(self, P, along, reach, soft, pin=None, **how):
        self.pin, self.how = pin or along[0], how
        line = P.mask(along, line=2) > .3
        d = nd.distance_transform_edt(~line) / P.k
        t = np.clip(1 - (d - reach) / soft, 0, 1)
        self.weight = (t * t * (3 - 2 * t)).astype(np.float32)


def pulled(P, layer, pulls):
    """pulls: (Pull, Joint) pairs. The joints are in pixels of the traced picture."""
    y, x = np.mgrid[:P.n, :P.n].astype(np.float32)
    total = np.maximum(sum(p.weight for p, _ in pulls), 1)
    dx, dy = np.zeros_like(x), np.zeros_like(y)
    for p, j in pulls:
        b = P.foot + P.k * (j.b - P.pivot + j.M @ (P.pivot - P.foot / P.k))
        w = p.weight / total
        dx += w * (j.M[0, 0] * x + j.M[0, 1] * y + b[0] - x).astype(np.float32)
        dy += w * (j.M[1, 0] * x + j.M[1, 1] * y + b[1] - y).astype(np.float32)
    # Where each pixel comes from. A few rounds, because the pull is known only at the start.
    sx, sy = x, y
    for _ in range(4):
        sx, sy = x - cv2.remap(dx, sx, sy, cv2.INTER_LINEAR), y - cv2.remap(dy, sx, sy, cv2.INTER_LINEAR)
    return Layer(cv2.remap(layer.rgba, sx, sy, cv2.INTER_LINEAR, borderValue=0),
                 cv2.remap(layer.stuff, sx, sy, cv2.INTER_NEAREST, borderValue=0))


def art_bible(box, times):
    """A piece of the art bible's sheet of characters, enlarged for tracing."""
    im = Image.open(REPO / 'tools/icon-maker/reference/rosetta_01_actors.jpg').convert('RGB').crop(box)
    return im.resize((im.width * times, im.height * times), Image.BICUBIC)


def cut_out(image, violet=()):
    """Takes away the flat magenta that Gemini painted behind a character. Returns the picture and a mask of what is left.
    violet: boxes with something violet that has to stay."""
    rgb = np.asarray(image.convert('RGB')).astype(np.float32) / 255
    pink = np.minimum(rgb[..., 0], rgb[..., 2]) - rgb[..., 1]
    back = np.median(np.concatenate([pink[:8].ravel(), pink[-8:].ravel()]))
    share = np.clip((pink / max(back, .3) - .12) / .55, 0, 1)
    limit = np.full(pink.shape, .3)
    for left, top, right, bottom in violet:
        limit[top:bottom, left:right] = .55
    sure = pink > limit
    near = nd.binary_dilation(sure, iterations=4)
    solid = np.where(near, 1 - share, 1).astype(np.float32)
    # What is left of the magenta in the rim.
    spill = np.where(near, np.clip(pink, 0, 1), 0)
    clean = rgb.copy()
    clean[..., 0] -= spill
    clean[..., 2] -= spill
    return Image.fromarray((np.clip(clean, 0, 1) * 255).astype(np.uint8)), np.where(solid > .5, solid, 0)


def view(name, number, mirrored=False, violet=()):
    """One of the characters on a painting, counted from the left: a picture and a mask. mirrored: for a back that looks to the right."""
    im, solid = views(HERE / 'paintings' / name, violet)[number]
    return (im.transpose(Image.FLIP_LEFT_RIGHT), solid[:, ::-1].copy()) if mirrored else (im, solid)


@functools.lru_cache(None)
def views(path, violet=()):
    """The characters on one of Gemini's pictures, from left to right."""
    im, solid = cut_out(Image.open(path), violet)
    lab, n = nd.label(nd.binary_dilation(solid > .5, iterations=5))
    boxes = []
    for i, (ys, xs) in enumerate(nd.find_objects(lab), 1):
        if (solid[ys, xs] * (lab[ys, xs] == i)).sum() > solid.size * .01:
            boxes.append((xs.start, ys.start, xs.stop, ys.stop))
    return [(im.crop(b), solid[b[1]:b[3], b[0]:b[2]]) for b in sorted(boxes)]


def calm(im, m, tone=.055):
    """Evens out neighbours of nearly the same colour, so that cloth does not turn to noise."""
    o, w = np.zeros_like(im), np.zeros(m.shape)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            j = np.roll(im, (dy, dx), (0, 1))
            k = np.exp(-((j - im) ** 2).sum(-1) / (2 * tone ** 2)) * np.roll(m, (dy, dx), (0, 1))
            o += j * k[..., None]
            w += k
    return o / np.maximum(w, 1e-6)[..., None]


def finish(layer, families=((),), ban=(), gain=1.15, crisp=.45, saturate=1., tidy=2):
    """A layer in working size to a sprite: 1/4 size, palette colours, ink outline."""
    n = layer.rgba.shape[0] // SS
    a = layer.rgba.reshape(n, SS, n, SS, 4).mean((1, 3))
    m = a[..., 3] > .5
    c = a[..., :3] / np.maximum(a[..., 3:], 1e-3) * m[..., None]
    c = np.clip(c * gain, 0, 1)
    if saturate != 1:
        g = c.mean(-1, keepdims=True)
        c = np.clip(g + (c - g) * saturate, 0, 1)
    soft = nd.gaussian_filter(c, (.8, .8, 0)) / np.maximum(nd.gaussian_filter(m.astype(float), .8), .01)[..., None]
    c = np.clip(c + crisp * (c - soft), 0, 1) * m[..., None]
    for _ in range(tidy):
        c = calm(c, m)
    out = np.zeros((n, n, 4), np.uint8)
    out[..., :3] = snap(c, ban)
    blocks = layer.stuff.reshape(n, SS, n, SS).transpose(0, 2, 1, 3).reshape(n, n, -1)
    for i in np.unique(blocks):
        if i:
            w = m & ((blocks == i).sum(-1) >= SS * SS / 2)
            out[w, :3] = snap(c[w], (*families[i], *ban))
    lab, k = nd.label(m, np.ones((3, 3)))                                   # specks that came loose
    if k > 1:
        sizes = nd.sum(m, lab, range(1, k + 1))
        for i, s in enumerate(sizes, 1):
            if s < 5:
                m = m & (lab != i)
    out[..., 3] = m * 255
    ring = nd.binary_dilation(m, nd.generate_binary_structure(2, 1)) & ~m
    out[ring] = (*INK, 255)
    out[~m & ~ring] = 0
    return out


def sheet(sprites, cols, scale, path, back=(58, 66, 78)):
    h, w = sprites[0].shape[:2]
    rows = -(-len(sprites) // cols)
    s = Image.new('RGBA', (cols * w * scale, rows * h * scale), (*back, 255))
    for i, a in enumerate(sprites):
        s.alpha_composite(Image.fromarray(a).resize((w * scale, h * scale), 0), (i % cols * w * scale, i // cols * h * scale))
    s.convert('RGB').save(path)


def show(layer, path, back=(.23, .25, .3)):
    Image.fromarray((np.clip(layer.rgba[..., :3] + (1 - layer.rgba[..., 3:]) * np.array(back), 0, 1) * 255).astype(np.uint8)).save(path)


def trace(image, polys, path, scale=1.):
    """Draws the polygons on the painting, to check the cuts."""
    im = image.convert('RGB').copy()
    d = ImageDraw.Draw(im)
    for i, (name, poly) in enumerate(polys.items()):
        c = [(255, 80, 80), (80, 255, 80), (90, 160, 255), (255, 255, 80), (255, 90, 255), (90, 255, 255)][i % 6]
        d.line([tuple(p) for p in poly] + [tuple(poly[0])], fill=c, width=4)
        d.text(tuple(poly[0]), name, fill=(255, 255, 255))
    im.resize((int(im.width * scale), int(im.height * scale))).save(path)
