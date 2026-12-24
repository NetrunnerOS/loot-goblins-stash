"""The Crucible Ooze, from Gemini's painting. It has no parts: it swells, leans and slides."""
from crawler import *

SLIME = '6E3820 A95B30 C97A2B E59A3C D9A738 F3EAD6'
IRON = '26222C 3A424E 636D7A 9BA5B0 5A4640 DCE2E5'
STICK = '26222C 4E3928 5C3A24 7C5D3F'
RUBY = '9E2A2B 6E3820 A45A3F F3EAD6'
FLOOR = (196, 352)

ARMOUR = [(125, 97), (160, 90), (222, 103), (236, 125), (238, 165), (230, 200), (227, 222), (212, 230), (160, 246), (135, 240), (112, 215), (110, 155)]
STAFF = [(262, 130), (285, 145), (302, 130), (306, 150), (285, 170), (268, 210), (245, 262), (220, 325), (203, 322), (205, 300), (232, 235), (255, 190)]
GEM = [(270, 122), (278, 108), (301, 93), (308, 118), (298, 150), (278, 150)]


class Ooze:
    def __init__(self, number, turned):
        im, solid = view('05-crucible-ooze.png', number)
        p = self.P = Painting(im, .205, FLOOR, 128, solid)
        side = lambda poly: [(396 - x, y) for x, y in poly] if turned else poly
        for stuff, poly in ((SLIME, [(-9, -9), (420, -9), (420, 420), (-9, 420)]), (IRON, side(ARMOUR)), (STICK, side(STAFF)), (RUBY, side(GEM))):
            p.made_of(stuff, [poly])
        self.all = p.cut([(-9, -9), (420, -9), (420, 420), (-9, 420)])
        chest, staff = side([(172, 130), (172, 200)]), side([(290, 125), (215, 310)])
        self.things = Pull(p, chest, 60, 40), Pull(p, staff, 28, 30, pin=staff[1])

    def pose(self, move, way, i):
        P, go = self.P, move == 'walk'
        t = 2 * math.pi * i / (8 if go else 4)
        swell = (.085 if go else .025) * math.sin(t)
        lean = (.13 * math.cos(t) + .07 if way not in ('s', 'n') else .05 * math.cos(t)) if go else 0
        k = SS / P.k
        late = math.sin(t - .9)
        layer = pulled(P, self.all, [(self.things[0], turn(self.things[0].pin, 3 * late, (0, 1.2 * k * late))),
                                     (self.things[1], turn(self.things[1].pin, -4 * late, (0, .8 * k * late)))])
        return P.place(layer, Joint([[1 - swell * .6, lean], [0, 1 + swell]], FLOOR, FLOOR))


def make():
    front = Ooze(0, False)
    asleep = front.P.place(front.all, Joint(np.diag([1.14, .5]), FLOOR, FLOOR))
    return all_ways(front, Ooze(1, True), asleep, ban=VIOLETS + GREENS, crisp=.7, gain=1.1, tidy=1)


MAKES = {'denizen/crucible-ooze': make}
