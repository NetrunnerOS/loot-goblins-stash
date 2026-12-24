"""The front views: the art bible's own goblin, cut into parts and walked like a puppet with the steps in moves.py.

All places are pixels of the painting at twice the size of the reference sheet.
"""
import math

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd

from colours import ROOT, calm, outlined, sharpen, snap
from moves import BREATH, MOVING, ROUND, STILL, foot

SHEET = ROOT / "tools" / "icon-maker" / "reference" / "rosetta_01_actors.jpg"
GOBLIN = (40, 190, 490, 740)  # where the goblin is on the sheet
WIDTH, HEIGHT = 900, 1100
SCALE = 0.0824                # from the painting to the game
UNIT = 0.62 / SCALE           # one model unit
FEET = (478, 792)             # the spot between the feet, which goes to the pivot
CANVAS = 96
PIVOT = (48, 86.4)
FINE = 4

# One metre of floor for each view, from the projection in game/scripts/Look.cs.
METRE = {"sw": (-16 / SCALE, 8 / SCALE), "w": (-22.63 / SCALE, 0), "s": (0, 11.31 / SCALE)}

SKIN = ("burlap_highlight", "goblin_olive_dark", "goblin_olive_mid", "ink_primary")
CLOTH = ("ink_primary", "ink_secondary", "burlap_dark", "burlap_mid", "burlap_highlight", "rusted_iron", "hobgoblin_ochre_dark",
         "mimic_oak")

# "near" is the leg that the walk uses twice. In the painting it is the one on the left.
OUTLINES = {
    "body": [
        (365, 97), (400, 105), (430, 112), (462, 105), (440, 145), (425, 160), (440, 190), (538, 146), (512, 205), (550, 188),
        (552, 165), (575, 155), (592, 168), (596, 190), (625, 196), (645, 152), (600, 138), (604, 124), (650, 138), (668, 80),
        (675, 53), (705, 56), (706, 80), (688, 128), (684, 152), (712, 172), (706, 184), (690, 184), (730, 204), (722, 240),
        (745, 262), (800, 322), (808, 380), (796, 450), (750, 510), (690, 525), (720, 570), (742, 605), (728, 675), (705, 625),
        (670, 600), (650, 622), (615, 606), (600, 600), (560, 628), (540, 612), (508, 625), (492, 680), (470, 655), (446, 706),
        (415, 645), (398, 655), (400, 600), (390, 620), (365, 580), (335, 552), (300, 556), (325, 520), (332, 480), (318, 455),
        (290, 480), (275, 520), (268, 546), (262, 520), (225, 525), (230, 548), (207, 578), (243, 590), (240, 615), (215, 618),
        (205, 590), (170, 592), (150, 565), (114, 552), (125, 535), (140, 522), (85, 470), (48, 410), (48, 360), (78, 292),
        (85, 330), (84, 385), (110, 405), (125, 440), (165, 488), (180, 466), (186, 500), (225, 495), (235, 460), (275, 450),
        (275, 430), (246, 420), (270, 370), (255, 350), (232, 335), (230, 240), (195, 215), (178, 182), (236, 206), (270, 150),
        (320, 108)],
    "head": [
        (365, 97), (400, 105), (430, 112), (462, 105), (440, 145), (425, 160), (440, 190), (538, 146), (510, 215), (470, 262),
        (440, 275), (420, 330), (400, 375), (372, 402), (340, 398), (285, 372), (255, 350), (232, 335), (230, 240), (195, 215),
        (178, 182), (236, 206), (270, 150), (320, 108)],
    "sack": [
        (500, 205), (550, 185), (552, 165), (575, 155), (592, 168), (596, 190), (625, 196), (645, 152), (600, 138), (604, 124),
        (650, 138), (668, 80), (675, 53), (705, 56), (706, 80), (688, 128), (684, 152), (712, 172), (706, 184), (690, 184),
        (730, 204), (722, 240), (745, 262), (800, 322), (808, 380), (796, 450), (750, 510), (690, 525), (650, 490), (620, 470),
        (625, 380), (580, 320), (500, 300), (490, 250)],
    "arm": [
        (290, 480), (275, 520), (268, 546), (262, 520), (225, 525), (230, 548), (207, 578), (243, 590), (240, 615), (215, 618),
        (205, 590), (170, 592), (150, 565), (114, 552), (125, 535), (140, 522), (85, 470), (48, 410), (48, 360), (78, 292),
        (85, 330), (84, 385), (110, 405), (125, 440), (165, 488), (180, 466), (186, 500), (225, 495), (235, 460), (275, 440),
        (312, 430), (318, 455)],
    "near thigh": [(365, 545), (300, 552), (262, 612), (268, 680), (330, 690), (362, 680), (400, 610), (395, 580)],
    "near shin": [(300, 640), (300, 740), (312, 770), (372, 770), (372, 740), (355, 690), (352, 640)],
    "near foot": [(298, 742), (250, 762), (207, 793), (212, 820), (300, 816), (372, 776), (372, 742)],
    "far thigh": [(505, 620), (560, 600), (620, 605), (642, 640), (640, 690), (605, 714), (565, 704), (528, 660)],
    "far shin": [(585, 660), (606, 714), (622, 770), (690, 770), (680, 712), (640, 668)],
    "far foot": [(618, 748), (600, 790), (598, 822), (660, 828), (694, 818), (690, 748)],
}

# Hip, knee and ankle as painted.
JOINTS = {"near": ((345, 560), (318, 650), (335, 755)), "far": ((555, 612), (588, 682), (650, 768))}


def goblin_picture():
    """The painted goblin. Skin in warm light gets greener, so that it stays green in the palette."""
    picture = Image.open(SHEET).convert("RGB").crop(GOBLIN).resize((WIDTH, HEIGHT), Image.LANCZOS)
    colour = np.asarray(picture).astype(np.float32) / 255
    red, green, blue = (nd.gaussian_filter(colour[..., k], 3) for k in range(3))
    skin = nd.gaussian_filter(((red < green * 1.13) & (green - blue > 0.13)).astype(np.float32), 2)[..., None]
    colour = np.clip(colour * (1 - skin) + colour * np.array([0.74, 1.02, 0.72]) * skin, 0, 1)
    return (colour * 255).astype(np.uint8) / 255.0


def cut(picture, outline):
    """A part, with its colour already multiplied by how solid it is."""
    mask = Image.new("L", (WIDTH, HEIGHT))
    ImageDraw.Draw(mask).polygon(outline, fill=255)
    solid = np.asarray(mask)[..., None] / 255.0
    return np.concatenate([picture * solid, solid], -1).astype(np.float32)


PICTURE = goblin_picture()
PARTS = {name: cut(PICTURE, outline) for name, outline in OUTLINES.items()}


# ---- moving parts about

def move(part, matrix, offset):
    """Every point p goes to matrix p + offset."""
    back = np.linalg.inv(matrix)
    start = -back @ offset
    affine = (back[0, 0], back[0, 1], start[0], back[1, 0], back[1, 1], start[1])
    return resample(part, (WIDTH, HEIGHT), affine)


def resample(part, size, affine):
    layers = [Image.fromarray(part[..., k]).transform(size, Image.AFFINE, affine, Image.BILINEAR) for k in range(4)]
    return np.stack([np.asarray(layer) for layer in layers], -1)


def spin(part, pin, degrees, shift=(0, 0)):
    """Turns a part around a pin, and then shifts it."""
    a = math.radians(degrees)
    matrix = np.array([[math.cos(a), -math.sin(a)], [math.sin(a), math.cos(a)]])
    pin = np.array(pin, float)
    return move(part, matrix, pin + np.array(shift) - matrix @ pin)


def stretch(part, painted, wanted, wide=None):
    """Lays a limb between two new joints. With wide it keeps that thickness instead of growing with its length."""
    (p0, p1), (q0, q1) = np.array(painted, float), np.array(wanted, float)
    old, new = p1 - p0, q1 - q0
    if wide is None:
        turn = complex(*new) / complex(*old)
        matrix = np.array([[turn.real, -turn.imag], [turn.imag, turn.real]])
    else:
        long0, long1 = np.hypot(*old), np.hypot(*new)
        u, v = old / long0, new / long1
        matrix = (np.array([[v[0], -v[1]], [v[1], v[0]]]) @ np.diag([long1 / long0, wide])
                  @ np.array([[u[0], u[1]], [-u[1], u[0]]]))
    return move(part, matrix, q0 - matrix @ p0)


def over(below, above):
    return above + below * (1 - above[..., 3:])


def knee(hip, ankle, thigh, shin):
    """Where the knee is, bent toward the viewer's left."""
    hip, ankle = np.array(hip, float), np.array(ankle, float)
    way = ankle - hip
    length = min(np.hypot(*way), (thigh + shin) * 0.995)
    u = way / np.hypot(*way)
    along = (thigh ** 2 - shin ** 2 + length ** 2) / (2 * length)
    out = math.sqrt(max(thigh ** 2 - along ** 2, 0))
    return hip + u * along + np.array([-u[1], u[0]]) * out


# ---- the goblin

def stepping_leg(at, hip, middle, view, shade):
    """at: metres ahead of the body, model units up, and degrees tipped."""
    ahead, up, tip = at
    painted_hip, painted_knee, painted_ankle = JOINTS["near"]
    ankle = np.array(middle, float) + np.array(METRE[view]) * ahead - np.array([0, up * UNIT])
    bend = knee(hip, ankle, 112, 116)
    tip *= 0.4 if view == "s" else 1
    leg = over(spin(PARTS["near foot"], painted_ankle, -tip, ankle - np.array(painted_ankle)),
               stretch(PARTS["near shin"], (painted_knee, painted_ankle), (bend, ankle), 1.12))
    leg = over(leg, stretch(PARTS["near thigh"], (painted_hip, painted_knee), (hip, bend), 1.05))
    leg[..., :3] *= shade
    return leg


def standing_legs(bob):
    """The painting itself: only the hips move."""
    out = np.zeros((HEIGHT, WIDTH, 4), np.float32)
    for side, (hip, painted_knee, ankle) in JOINTS.items():
        now = np.array(hip) + (0, bob)
        bend = knee(now, ankle, math.dist(hip, painted_knee) * 1.12, math.dist(painted_knee, ankle) * 1.05)
        leg = over(stretch(PARTS[f"{side} shin"], (painted_knee, ankle), (bend, ankle)), PARTS[f"{side} foot"])
        out = over(out, over(leg, stretch(PARTS[f"{side} thigh"], (hip, painted_knee), (now, bend))))
    return out


def front(name, view, number):
    """One picture at the size of the painting. view is sw, w or s: the way he walks. The body is always the painted one."""
    going = name in MOVING
    gait = MOVING[name] if going else STILL[name]
    phase = number / (ROUND if going else BREATH)
    low, lean = gait.drop * UNIT, gait.lean
    c, s = (math.cos(2 * math.pi * phase), math.sin(2 * math.pi * phase)) if going else (0, 0)
    breath = 0 if going else -7 * math.sin(2 * math.pi * phase)

    def height(p):
        return (gait.bob * 9 * math.cos(4 * math.pi * p) if going else 0) + breath

    bob = height(phase) + low
    late = height(phase - 0.09) * (1 if going else 0.5) + low  # the sack follows a moment later
    sway, swing = 9 * s, gait.swing

    if name == "stand":
        out = standing_legs(bob)
    else:
        steps = [foot(phase + 0.5, gait), foot(phase, gait)] if going else [(0.34, 0, 0), (-0.30, 0, 0)]
        out = over(stepping_leg(steps[0], (408, 572 + bob + 5 * c), (440, 708), view, 0.86),
                   stepping_leg(steps[1], (520, 604 + bob - 5 * c), (552, 752), view, 1))
        # Long steps would put a foot below the canvas.
        raised = {"run": 10, "walk": 4}.get(name, 0) + (14 if view == "s" else 0)
        out = move(out, np.eye(2), np.array([0, -raised], float)) if raised else out

    def upper(part, pin, degrees, shift):
        """Everything above the belt leans forward together."""
        part = spin(PARTS[part], pin, degrees, shift)
        return spin(part, (500, 600 + low), -lean) if lean else part

    out = over(out, upper("body", (470, 600), 1.6 * c * swing, (sway, bob)))
    out = over(out, upper("sack", (600, 300), 2.4 * s * swing + lean * 0.5,
                          (sway + 3 * s * swing, late + (late - bob) * 0.6 * swing)))
    out = over(out, upper("arm", (300, 440), -7 * c * swing - lean * 0.6, (sway + 9 * c * swing, bob - 5 * c * swing)))
    return over(out, upper("head", (360, 380), 1.8 * s + lean * 0.7,
                           (sway * 0.8, (bob - low) * 0.75 + low + (late - low) * 0.1 + lean * 1.2)))


def dead():
    """Flat on the back, on top of the sack."""
    lying = spin(front("stand", "sw", 0), (478, 560), 76)
    return move(lying, np.diag([0.96, 0.86]), np.array([10.0, 165.0]))


def shrink(painted):
    """Brings a painted pose down to the game's size and colours."""
    step = 1 / SCALE / FINE
    affine = (step, 0, FEET[0] - PIVOT[0] / SCALE, 0, step, FEET[1] - PIVOT[1] / SCALE)
    small = resample(painted, (CANVAS * FINE, CANVAS * FINE), affine)
    small = small.reshape(CANVAS, FINE, CANVAS, FINE, 4).mean((1, 3))
    solid = small[..., 3] > 0.5
    colour = np.clip(small[..., :3] / np.maximum(small[..., 3:], 1e-3) * solid[..., None] * 1.15, 0, 1)
    colour = calm(calm(sharpen(colour, solid, 0.8, 0.45), solid), solid)
    red, green, blue = np.moveaxis(colour, -1, 0)
    skin = solid & (green > red * 1.04) & (green - blue > 0.10)
    cloth = solid & ~skin & (red > blue * 1.12) & (colour.max(-1) < 0.62)
    out = snap(colour)
    out[skin] = snap(colour[skin] * 1.05, SKIN)
    out[cloth] = snap(colour[cloth], CLOTH)
    return outlined(out, solid)


def picture(name, view, number):
    return shrink(dead() if name == "dead" else front(name, view, number))
