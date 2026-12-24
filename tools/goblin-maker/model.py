"""The goblin in three dimensions, for the views from behind, which the art bible does not show.

It has the build of the painting and is covered in its brushwork. Sizes are in model units, about 0.6 px each.
"""
import math
import random

import bpy
from mathutils import Matrix, Vector

from finish import number
from moves import foot
from shapes import Shape, along, at, circle, frame, painted, plain

UNIT = 0.0146         # one model unit, in tiles
TILE_METRES = 2
WIDE = 1.12           # the painting is a little stockier than the model
LOW = 20              # he is seen from a little lower than the floor is, as in the painting
FLOOR = math.sin(math.radians(30)) / math.sin(math.radians(LOW))  # so his feet go this much further to keep up with the floor


def materials(brushes):
    def brush(name, across, up, picture=None, **how):
        return painted(name, brushes / f"{picture or name}.png", across, up, **how)

    level = {"side": 0, "above": 0}
    face = {"side": 30, "above": 8}
    return {
        "hood": brush("hood", (-15, 17, 262, 432), (-13, 20, 245, 104), gain=1.05),
        "cape": brush("cape", (-19, 19, 270, 328), (-12, 8, 436, 392)),
        "sleeve": brush("sleeve", (-7, 7, 510, 606), (-7, 7, 384, 316)),
        "face": brush("face", (-12.5, 12, 250, 398), (-13.5, 9, 384, 218), saturation=1.1, **face),
        "ear": brush("ear", (-2, 21, 550, 614), (-6, 6, 470, 392), "skin", **level),
        "inner ear": brush("inner ear", (0, 21, 425, 532), (-5, 6, 262, 158), "ear", **level),
        "nose": brush("nose", (-6, 6, 286, 334), (-9, 3, 336, 278), **face),
        "sack": brush("sack", (-20, 20, 572, 796), (-20, 19, 512, 282)),
        "strap": brush("strap", (-9, 13, 458, 612), (-12, 14, 342, 264)),
        "torso": brush("torso", (-14, 14, 364, 544), (-20, 14, 538, 432), side=15),
        "skirt": brush("skirt", (-16, 16, 335, 588), (-27, 1, 690, 540), side=12, above=0),
        "belt": brush("belt", (-13, 13, 395, 600), (-3, 3, 566, 520), "leather", side=10),
        "trousers": brush("trousers", (-8, 8, 276, 372), (-8, 24, 666, 566)),
        "wrap": brush("wrap", (-5, 5, 302, 360), (0, 13, 768, 692)),
        "arm wrap": brush("arm wrap", (-5, 5, 500, 580), (-1, 12, 470, 392), "warm"),
        "foot": brush("foot", (-4, 15, 295, 212), (-5, 6, 814, 768), side=90, above=0),
        "skin": brush("skin", (-5, 5, 548, 616), (-2, 14, 474, 388)),
        "hand": brush("hand", (-5, 5, 422, 496), (-5, 5, 430, 350)),
        "cloak": brush("cloak", (-20, 20, 625, 732), (-34, 8, 650, 502), **level),
        "coins": brush("coins", (-12, 12, 520, 690), (-3, 8, 250, 182), side=20, above=40, glow=0.25, gain=1.25),
        "blade": brush("blade", (-16, 0, 50, 170), (0, 28, 520, 294), rough=0.5, glow=0.55, gain=1.35, **level),
        "leather": brush("leather", (-6, 6, 400, 600), (-6, 6, 566, 515)),
        "rope": plain("rope", "3a2a1e", "5a4330", 0.3),
        "brass": plain("brass", "8F7039", "D9A738", 0.3, rough=0.4),
        "red leather": plain("red leather", "6e2020", "9E2A2B", 0.3),
        "steel": plain("steel", "9BA5B0", "DCE2E5", 0.15, rough=0.3, glow=0.08),
        "eye": plain("eye", "E59A3C", "E8A83c", 0.5, glow=0.8),
        "mouth": plain("mouth", "16141A", "16141A", 0.1),
        "tooth": plain("tooth", "C8BFA8", "E6DCC4", 0.3, glow=0.05),
        "gold": plain("gold", "C98f2c", "F2C85a", 0.5, rough=0.35, glow=0.3),
    }


def bend(start, end, upper, lower, toward):
    """Where the knee or elbow is, and where the end is once the limb reaches no further than it can."""
    start, way = Vector(start), Vector(end) - Vector(start)
    length = min(way.length, (upper + lower) * 0.999)
    u = way.normalized()
    ahead = (upper ** 2 - lower ** 2 + length ** 2) / (2 * length)
    out = math.sqrt(max(upper ** 2 - ahead ** 2, 0))
    toward = Vector(toward)
    toward = (toward - u * toward.dot(u)).normalized()
    return start + u * ahead + toward * out, start + u * length


class Goblin:
    """One pose. heading: how much of the way he walks runs to the right of the screen, and how much toward the viewer."""

    def __init__(self, brushes, gait, phase, heading, going=True, breath=0.0):
        self.paint = materials(brushes)
        self.random = random.Random(11)
        self.root = bpy.data.objects.new("goblin", None)
        bpy.context.collection.objects.link(self.root)
        self.root.scale = (UNIT * WIDE, UNIT, UNIT)

        self.gait, self.phase, self.going = gait, phase, going
        self.s = math.sin(2 * math.pi * phase) * going
        self.c = math.cos(2 * math.pi * phase) * going * gait.swing
        self.low, self.lean = gait.drop, gait.lean

        def height(p):
            return -gait.bob * math.cos(4 * math.pi * p) * going

        self.bob = height(phase) + breath - self.low
        self.late = height(phase - 0.09) + breath * 0.6 - self.low  # loose things follow a moment later

        right, toward = heading
        self.ahead = right ** 2 + FLOOR * toward ** 2
        self.aside = right * toward * (1 - FLOOR) / WIDE

        self.pelvis = Vector((0, 3, 31 + self.bob))
        self.chest = Vector((self.s, -4 - self.lean * 0.6, 49 + self.bob - self.lean * 0.25))
        self.neck = Vector((self.s * 0.8, -9 - self.lean, 58.5 + self.bob - self.lean * 0.45))
        self.waist = self.pelvis + Vector((0, -1.2, 5.5))

        self.leg(1, phase)
        self.leg(-1, phase + 0.5)
        self.body()
        self.skirt()
        self.head()
        self.cape()
        self.cloak()
        self.knife(self.arm(-1, self.chest + Vector((-14, -1.5 - 3 * self.c, 4.5)),
                            self.chest + Vector((-27, -11 + 5.5 * self.c, -16 + 1.6 * abs(self.s))), (-1, 0.7, 0.1), 0.3))
        self.sack(self.arm(1, self.chest + Vector((14, -1.5 + 2 * self.c, 4.5)),
                           self.chest + Vector((6.5, -15.5, 2.5)), (1, -0.1, -0.8), 0.2))

    def add(self, shape, part, material, where=None, side=0, **how):
        return shape.build(self.root, number(part, side), self.paint[material], where, **how)

    def torn(self, count, low, high):
        """A torn hem: long and short in turn."""
        hem = [(high if i % 2 else low) + self.random.uniform(-1, 1) * (high - low) * 0.35 for i in range(count)]
        hem[-1] = hem[0]
        return hem

    def leg(self, side, phase):
        """side: 1 is his left."""
        if self.going:
            metres, up, tip = foot(phase, self.gait)
            step = metres / TILE_METRES / UNIT
        else:
            step, up, tip = -9 * side, 0, 0
        tilt = math.radians(tip)
        heel = Vector((side * 10.8 + step * self.aside, -step * self.ahead + 2, up))
        forward = Vector((side * 0.22, -math.cos(tilt), math.sin(tilt))).normalized()
        upward = Vector((0, math.sin(tilt), math.cos(tilt)))
        hip = self.pelvis + Vector((side * 7, -self.c * side * 2, 0))
        knee, ankle = bend(hip, heel + upward * 6.5, 18.3, 18.3, (side * 0.6, -1, 0.1))
        thigh, shin = along(hip, knee), along(knee, ankle)

        cuff = knee.lerp(ankle, 0.36)
        shape = Shape().limb(hip, knee, 8.2, 6.8).ball(knee + Vector((0, 0, -1)), 7).tube([knee, cuff], [6.6, 6.9])
        self.add(shape, "trousers", "trousers", thigh, side, melt=1.1, relax=2)
        hem, turn = self.torn(17, 1, 4.2), circle(16)
        down = (ankle - knee).normalized()
        u = down.cross(Vector((0, 1, 0))).normalized()
        w = down.cross(u)
        rows = [[cuff + down * (-1.5 + t * hem[i]) + (u * math.cos(a) + w * math.sin(a)) * (6.7 + t * 0.5)
                 for i, a in enumerate(turn)] for t in (0, 1)]
        self.add(Shape().cloth(rows), "trousers", "trousers", thigh, side, thick=0.9)

        self.add(Shape().limb(knee, ankle, 3.8, 3.4), "wraps", "wrap", shin, side)
        shape = Shape()
        for k in range(5):
            shape.tube([knee.lerp(ankle, 0.42 + 0.12 * k), knee.lerp(ankle, 0.42 + 0.12 * k + 0.095)], [4.7, 4.3])
        self.add(shape, "wraps", "wrap", shin, side)

        middle, across = ankle - upward * 4.2 + forward * 5.5, upward.cross(forward)
        shape = Shape().ball(ankle - upward * 3.2, (4.1, 4.4, 3.8)).limb(ankle - upward * 3 + forward, middle, 4.1, 3.5)
        for toe in (-1, 0, 1):
            tip = middle + forward * (6.8 - abs(toe) * 0.8) + across * (toe * 3.4) - upward * 0.2
            shape.limb(middle, tip, 2.6, 2.1, around=8)
        self.add(shape, "foot", "foot", frame(ankle - upward * 4, upward.cross(-forward), -forward), side, melt=0.7, relax=2)
        shape = Shape().tube([ankle - upward * 2.4 + forward * 1.4, ankle - upward * 3.4 + forward * 5.2], [4.8, 4.4], flat=0.95)
        self.add(shape, "wraps", "wrap", shin, side)

    def body(self):
        pelvis, chest, waist = self.pelvis, self.chest, self.waist
        shape = Shape().ball(pelvis, (11.5, 9, 8.5)).ball(pelvis.lerp(chest, 0.5), (11.5, 9.6, 9.5)).ball(chest, (13.5, 10, 9))
        self.add(shape, "torso", "torso", at(chest), melt=1.1, relax=3)
        self.add(Shape().tube(ring(waist, 12.4, 11, 1.5), 1.9, around=8, caps=False), "belt", "belt", at(waist))
        shape = Shape().tube(ring(waist + Vector((0, -0.5, 9)), 12.9, 10.8, 1.2), 1.3, around=8, caps=False)
        self.add(shape, "belt", "belt", at(waist + Vector((0, 0, 9))))
        buckle = frame(waist + Vector((1, -12.2, -1.5)), (1, 0, 0), (0, 0, 1))
        self.add(Shape().plate([(-3, -2.6), (3, -2.6), (3, 2.6), (-3, 2.6)], 1.4, buckle), "buckle", "steel", smooth=False)
        pouch = waist + Vector((11.5, -5, -3))
        self.add(Shape().ball(pouch, (4.6, 4, 5)), "pouch", "leather", at(pouch), melt=0.8)

    def skirt(self):
        rows, drop = [], self.torn(33, 11, 20)
        for t in (0, 0.4, 0.75, 1):
            row = []
            for i, a in enumerate(circle(32)):
                front = max(0, -math.sin(a))
                wide = 1 + t * (0.24 + 0.12 * front * abs(self.c))
                long = drop[i] * (1.32 if front > 0.9 else 1) * (1 - self.low / 36)
                row.append(self.waist + Vector((12 * wide * math.cos(a),
                                                11 * wide * math.sin(a) + t * 1.8 * self.s * math.cos(a), -1 - t * long)))
            rows.append(row)
        self.add(Shape().cloth(rows), "skirt", "skirt", at(self.waist), thick=0.9)

    def head(self):
        head = Vector((self.s * 0.7, -15.5 - self.lean * 1.25,
                       68.5 + (self.bob + self.low) * 0.75 - self.low + (self.late - self.bob) * 0.25 - self.lean * 0.7))
        size, here = 0.95, at(head)

        def spot(x, y, z):
            return head + Vector((x, y, z)) * size

        shape = Shape().ball(head, (11.2 * size, 11.5 * size, 10.6 * size)).ball(spot(0, -6, -7.5), (8.6, 7.3, 5.6))
        shape.limb(spot(0, -10, -11.8), spot(0, -13, -13.2), 3.1, 2.3)
        shape.ball(spot(6.8, -7, -2), (4, 4, 3.6)).ball(spot(-6.8, -7, -2), (4, 4, 3.6))
        shape.tube([spot(-9.5, -8.6, 5.6), spot(0, -12.4, 2.9), spot(9.5, -8.6, 5.6)], [1.9, 2.5, 1.9], around=10)
        self.add(shape, "head", "face", here, melt=0.6, relax=2)
        shape = Shape().limb(spot(0, -11, 1.8), spot(0, -17, -2.2), 1.9, 2.5).limb(spot(0, -17, -2.2), spot(0, -19.2, -6.2), 2.5, 1.4)
        self.add(shape, "nose", "nose", here, melt=0.6, relax=2)
        for x in (-1, 1):
            self.add(Shape().ball(spot(x * 5, -11.3, 1), (2.2, 1.6, 1.3), turn=(0, x * 18, 0)), "eye", "eye")
        lips = [spot(x, -13.4 + x * x * 0.06, -8.6 + x * x * 0.06) for x in (-8, -5, -2.5, 0, 2.5, 5, 8)]
        self.add(Shape().tube(lips, [0.7, 1.3, 1.5, 1.5, 1.5, 1.3, 0.7], around=8), "mouth", "mouth")
        shape = Shape()
        for x in (-4.6, -1.4, 3.2):
            curve = x * x * 0.055
            shape.limb(spot(x, -14.4 + curve, -7.8 + curve), spot(x, -14.6 + curve, -9.3 + curve), 0.95, 0.6, around=6)
        self.add(shape, "teeth", "tooth")

        flap = 2.2 * math.sin(2 * math.pi * (self.phase * 2 - 0.12)) * self.going
        for x in (-1, 1):
            ear = frame(spot(x * 10.5, -1, 2), (x, 0.42, 0.40 + flap * 0.03), (0, 0.1, 1))
            outline = [(-1, -4.6), (5, -5.4), (11, -3.4), (21, 4.6), (12, 5.4), (5, 5.2), (-1, 4.4)]
            self.add(Shape().plate(outline, 2.2, ear), "ear", "ear", ear, melt=0.8, relax=2)
            inner = Matrix.Translation(Vector((x * 0.6, -1.5, 0.2))) @ ear
            self.add(Shape().plate([(2, -2.8), (10, -1.9), (16.5, 2.6), (10, 3.3), (2, 2.6)], 1.5, inner), "inner ear", "inner ear", inner)

        def covered(q):
            """The hood leaves the face open."""
            return not (q.y < -4.4 and -16 < q.z < 7.2 - abs(q.x) * 0.3 and abs(q.x) < 10.8)

        crown = spot(0, 3, 2.6)
        shape = Shape().ball(crown, (13.8, 14.2, 14), around=36, down=24, keep=covered)
        self.add(shape, "hood", "hood", at(crown), thick=2, relax=2)
        tip = [crown + Vector(p) for p in ((0, 1, 9.5), (0, 8, 14.5), (1, 15 + 0.5 * flap, 16.8), (2, 21, 13 + flap))]
        self.add(Shape().tube(tip, [10.5, 7, 4, 0.9]), "hood", "hood", at(crown), melt=1.1, relax=4)

    def cape(self):
        """The short one around his shoulders."""
        hem = self.torn(37, 1.5, -6)
        rows = [[self.neck.lerp(self.chest, t * 0.62)
                 + Vector(((8 + 12.5 * t ** 0.75) * math.cos(a), (8.5 + 8 * t ** 0.75) * math.sin(a) + 2 * t,
                           3 - 7 * t + (hem[i] if t == 1 else 0)))
                 for i, a in enumerate(circle(36))] for t in (0, 0.35, 0.7, 1)]
        self.add(Shape().cloth(rows), "cape", "cape", at(self.neck), thick=1.4)

    def cloak(self):
        """The long one down his back. It waves while he walks."""
        hem, going = self.torn(19, 6, -9), self.going
        rows = []
        for t in (0, 0.25, 0.5, 0.75, 1):
            wave = t * 2.2 * math.sin(2 * math.pi * (self.phase * 2 + t * 0.45)) * going + 3 * t * going
            height = 7 - (35 - self.low * 0.9 - self.lean * 0.4) * t + (self.late - self.bob) * t
            rows.append([self.chest + Vector(((13 + 8 * t) * math.sin(a), 4 + (9.5 + (7 + 3.5 * going) * t) * math.cos(a) + wave,
                                              height + (hem[i] if t == 1 else 0)))
                         for i, a in enumerate(math.radians(-84 + 168 * q / 18) for q in range(19))])
        self.add(Shape().cloth(rows), "cloak", "cloak", at(self.chest), thick=1)

    def arm(self, side, shoulder, hand, toward, wrapped):
        """wrapped: where along the lower arm the wraps begin. Returns where the hand is."""
        elbow, hand = bend(shoulder, hand, 13.2, 13.2, toward)
        lower = along(elbow, hand)
        self.add(Shape().limb(shoulder, elbow, 5, 4.1), "arm", "skin", along(shoulder, elbow), side)
        self.add(Shape().limb(elbow, hand, 4.1, 3.3), "arm", "skin", lower, side)
        sleeve = shoulder + Vector((side * 0.5, 0, 0.5))
        self.add(Shape().ball(sleeve, (6.6, 6.4, 6)), "sleeve", "sleeve", at(sleeve), side)
        shape = Shape()
        for q in range(4):
            start = wrapped + q * 0.15
            shape.tube([elbow.lerp(hand, start), elbow.lerp(hand, start + 0.12)], [4.9 - q * 0.25, 4.6 - q * 0.25])
        self.add(shape, "arm wraps", "arm wrap", lower, side)
        self.add(Shape().ball(hand, (4.7, 4.7, 4.6)), "hand", "hand", at(hand), side, melt=0.8)
        return hand

    def knife(self, hand):
        """The big curved knife, with the outline of the painted one."""
        blade = frame(hand + Vector((0, -1, 0)), (1, 0.28, 0.10), (-0.12, -0.30, 1))

        def spot(x, y):
            return (x - 172) / 7.6, (528 - y) / 8.4

        def line(*places):
            return [blade @ Vector((*spot(*p), 0)) for p in places]

        outline = [spot(*p) for p in ((78, 292), (87, 330), (86, 385), (112, 405), (127, 440), (168, 488), (138, 526), (85, 472),
                                      (47, 410), (47, 360))]
        self.add(Shape().plate(outline[::-1], 1.5, blade), "blade", "blade", blade, smooth=False)
        self.add(Shape().tube(line((116, 552), (150, 520), (184, 470)), 1.5, around=8), "guard", "brass")
        self.add(Shape().tube(line((150, 515), (205, 570), (228, 604)), [1.9, 1.9, 2.3], around=8), "grip", "leather")

    def sack(self, hand):
        swing, chest = self.gait.swing, self.chest
        sack = Vector((11.5 + self.s * swing, 17 - self.lean * 0.5, 53 + (self.late + self.low) * 1.25 * swing - self.low))
        path = [hand + Vector((0, -1.5, -10)), hand + Vector((0, -1, -3)), hand + Vector((1, 1, 3)), chest + Vector((11, -4, 13)),
                chest + Vector((13, 4, 15)), sack + Vector((2, -8, 9))]
        self.add(Shape().tube(path, [5, 2.3, 2.8, 5.4, 8, 11], flat=0.7), "strap", "strap", at(hand + Vector((4, 6, 6))), melt=1.1, relax=3)

        up = Vector((-0.10, -0.16, 1)).normalized()
        top = sack + up * 17
        shape = Shape().ball(sack + Vector((1, 2, -4)), (20.5, 18, 17)).ball(sack + Vector((0, 0, 5)), (17.5, 15.5, 14))
        self.add(shape.ball(sack + Vector((3, 5, -10)), (16, 14, 12)), "sack", "sack", at(sack), melt=1.3, relax=5)
        rag, rows = self.torn(25, -1.8, 2.6), []
        for t in (0, 0.3, 0.65, 1):
            pinch, flare = 3 * math.sin(math.pi * min(1, t * 1.4)), max(0, t - 0.6) / 0.4
            rows.append([top + up * (-7 + 12 * t + (rag[i] if t == 1 else 0))
                         + Vector(((13.5 - pinch + 4 * flare) * math.cos(q), (12 - pinch + 3.5 * flare) * math.sin(q), 0))
                         for i, q in enumerate(circle(24))])
        self.add(Shape().cloth(rows), "sack rim", "sack", at(sack), thick=1.5)
        self.add(Shape().tube(ring(top + up * -3.6, 11.2, 10, 0.6), 1.1, around=8, caps=False), "rope", "rope")
        self.loot(top, up)

    def loot(self, top, up):
        self.add(Shape().ball(top + up * 1.5, (12, 10.8, 8)), "hoard", "coins", at(top + up * 2))
        chance, shape = self.random, Shape()
        for _ in range(16):
            a, r = chance.uniform(0, 6.28), 11 * math.sqrt(chance.random())
            coin = top + Vector((r * math.cos(a), r * math.sin(a) * 0.9, 3 + (1 - (r / 11.5) ** 2) * 6))
            tilt = Vector((chance.uniform(-0.8, 0.8), chance.uniform(-0.8, 0.8), 1)).normalized()
            shape.tube([coin, coin + tilt * 1.2], 2.7, around=12)
        self.add(shape, "coins", "gold", smooth=False)

        sword = frame(top + Vector((3.5, 2, 6)), (0.34, -0.05, 1), (1, 0, -0.2))

        def rod(start, end, radius):
            return Shape().tube([sword @ Vector((*start, 0)), sword @ Vector((*end, 0))], radius, around=8)

        self.add(Shape().plate([(-3, -2.4), (9, -2.6), (9, 2.6), (-3, 2.4)], 1.3, sword), "sword", "steel", smooth=False)
        self.add(rod((9.5, -6.5), (9.5, 6.5), 1.5), "sword guard", "brass")
        self.add(rod((10, 0), (18, 0), 1.7), "sword grip", "red leather")
        self.add(Shape().ball(sword @ Vector((19.5, 0, 0)), 2.4, around=10, down=6), "sword guard", "brass")


def ring(middle, wide, deep, tilt):
    return [middle + Vector((wide * math.cos(a), deep * math.sin(a), tilt * math.sin(a))) for a in circle(24)]
