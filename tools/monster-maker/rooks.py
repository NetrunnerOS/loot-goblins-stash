"""The Carrion Rooks, from Gemini's painting: perched on their fallen chandelier while they stand, and in the air when they go anywhere.
The chandelier, perch.sw.0, stays behind."""
from crawler import *

# Not the darkest ones, or nobody would see them on a dark floor.
FEATHERS = '26222C 3A424E 636D7A 472254'
BEAK = '16141A 3A424E 636D7A 9BA5B0'
GOLD = 'D9A738 E59A3C 8F7039 5C3A24 C97A2B'
BRASS = '16141A 26222C 4E3928 5C3A24 8F7039 D9A738 A8845E'
WAX = '7C5D3F A8845E C8BFA8 D6C7B2 F3EAD6'
# Sprite pixels between the floor and the lowest bird.
ALOFT = 22


class Bird:
    """body, and per wing: polygon and shoulder. up: whether the wings are painted raised. phase: when it beats them."""

    def __init__(self, body, far, near, phase, up=True):
        self.body, self.far, self.near, self.phase, self.up = body, far, near, phase, up


FRONT = [Bird([(12, 100), (28, 83), (45, 78), (75, 76), (100, 93), (143, 99), (143, 113), (110, 116), (101, 122), (75, 121), (50, 109), (38, 123), (13, 112)],
              ([(0, 8), (20, -3), (40, 13), (82, 70), (74, 84), (45, 84), (23, 60)], (62, 82)),
              ([(66, 87), (74, 65), (88, 50), (108, 40), (128, 14), (155, 10), (164, 28), (152, 47), (127, 76), (107, 94), (85, 102)], (80, 88)), 0),
         Bird([(63, 167), (73, 145), (90, 136), (110, 128), (140, 116), (162, 113), (170, 118), (178, 126), (176, 140), (160, 144), (150, 162), (130, 177), (118, 182), (100, 172), (85, 187), (66, 187)],
              ([(6, 162), (43, 148), (63, 128), (110, 123), (112, 137), (87, 142), (62, 157), (25, 174)], (105, 132)),
              ([(120, 150), (133, 136), (160, 143), (187, 180), (204, 220), (200, 237), (190, 244), (163, 230), (138, 190), (126, 175)], (137, 148)), .3, False),
         Bird([(156, 132), (168, 116), (185, 104), (210, 103), (235, 113), (247, 133), (284, 143), (284, 162), (262, 167), (240, 160), (234, 162), (234, 182), (212, 184), (208, 162),
               (205, 177), (190, 174), (203, 150), (185, 137), (175, 142), (158, 140)],
              ([(156, 50), (161, 31), (180, 31), (197, 50), (224, 98), (214, 110), (186, 110), (163, 75)], (203, 108)),
              ([(210, 114), (220, 95), (233, 78), (268, 58), (276, 46), (300, 40), (308, 60), (302, 74), (272, 102), (247, 130), (226, 132)], (226, 116)), .65)]
BACK = [Bird([(153, 60), (175, 50), (195, 50), (207, 60), (237, 76), (247, 96), (277, 106), (280, 137), (250, 140), (236, 132), (220, 112), (203, 92), (190, 82), (168, 72)],
             ([(93, 100), (110, 88), (150, 78), (185, 73), (217, 68), (217, 114), (180, 119), (130, 124), (103, 117)], (207, 82)),
             ([(203, 64), (218, 43), (233, 28), (256, 8), (280, 0), (294, 12), (287, 42), (264, 72), (240, 90), (223, 82)], (216, 72)), 0),
        Bird([(60, 135), (80, 126), (100, 126), (114, 140), (137, 153), (152, 178), (177, 195), (182, 222), (170, 232), (138, 230), (128, 205), (123, 180), (103, 162), (85, 157), (76, 147)],
             ([(3, 218), (38, 178), (58, 158), (90, 153), (117, 148), (124, 197), (80, 212), (40, 234), (13, 234)], (113, 160)),
             ([(110, 144), (126, 126), (150, 122), (187, 122), (210, 140), (202, 152), (165, 164), (148, 180), (128, 165)], (123, 150)), .35),
        Bird([(181, 212), (200, 204), (218, 208), (237, 223), (252, 248), (282, 263), (282, 292), (250, 292), (238, 270), (228, 248), (213, 234), (200, 230)],
             ([(123, 266), (148, 243), (180, 233), (217, 223), (234, 257), (195, 270), (165, 292), (128, 284)], (219, 234)),
             ([(220, 220), (238, 193), (260, 173), (285, 163), (299, 180), (287, 207), (264, 237), (250, 244), (236, 232)], (231, 224)), .7)]


class Flock:
    def __init__(self, number, birds, middle, low):
        im, solid = view('09-carrion-rooks.png', number)
        p = self.P = Painting(im, .31, (middle, low + ALOFT / .31), 128, solid)
        p.made_of(FEATHERS, [[(-9, -9), (330, -9), (330, 320), (-9, 320)]])
        p.made_of(BEAK, p.dull(.25, .32, 1))
        p.made_of(GOLD, p.hue(8, 50, .55, 1))
        self.birds = [(b, p.cut(b.body), p.cut(b.far[0]).tint(.85), p.cut(b.near[0])) for b in birds]

    def pose(self, move, way, i):
        P, k = self.P, SS / self.P.k
        o = Layer(np.zeros((P.n, P.n, 4), np.float32))
        for b, body, far, near in self.birds:
            t = 2 * math.pi * (i / 8 + b.phase)
            beat = .22 + .78 * math.cos(t)                      # 1 raised, below 0 lowered
            stretch = beat if b.up else .22 - .78 * math.cos(t)
            rise = np.array((0, 1.8 * k * math.sin(t)))
            flap = lambda layer, pin: P.place(layer, turn(pin, 0, rise, (1 - .12 * abs(math.sin(t)), stretch)))
            o = over(o, flap(far, b.far[1]), P.place(body, turn(b.near[1], 3 * math.sin(t), rise)), flap(near, b.near[1]))
        return o

    def fallen(self):
        """The first two on the floor, on their backs."""
        P = self.P
        o = Layer(np.zeros((P.n, P.n, 4), np.float32))
        floor = P.pivot
        for (b, body, far, near), deg, to in zip(self.birds, (168, -150), ((-75, -30), (20, -14))):
            at = floor + to
            lay = lambda layer, pin, wing: P.place(layer, Joint(np.diag([1, .8]) @ rot(deg) @ np.diag([1, wing]), b.near[1], at))
            o = over(o, lay(near, None, .55), lay(body, None, 1), lay(far, None, .45))
        return o


class Perch:
    """All three on the chandelier."""

    def __init__(self):
        im, solid = view('09-carrion-rooks.png', 0)
        p = self.P = Painting(im, .31, (145, 262), 128, solid)
        p.made_of(BRASS, [[(-9, -9), (330, -9), (330, 320), (-9, 320)]])
        p.made_of(FEATHERS, [[(0, 140), (20, 110), (45, 70), (80, 54), (100, 62), (112, 78), (100, 95), (72, 130), (45, 140), (20, 168), (5, 168)],
                             [(118, 100), (118, 30), (130, 18), (150, 25), (165, 50), (182, 78), (165, 82), (165, 108), (140, 108)],
                             [(182, 110), (182, 80), (190, 68), (215, 72), (245, 110), (278, 165), (272, 192), (240, 165), (232, 150), (210, 150), (195, 135), (195, 155), (170, 148), (170, 125)]])
        p.made_of(BEAK, [[(85, 72), (112, 82), (118, 95), (108, 92), (90, 80)], [(102, 45), (115, 33), (132, 38), (130, 45), (112, 48)], [(165, 98), (175, 84), (192, 88), (192, 96), (172, 100)]])
        p.made_of(GOLD, p.hue(8, 50, .55, 1) & (p.mask([(80, 60), (122, 60), (122, 102), (98, 102)], [(100, 20), (140, 20), (140, 62), (100, 62)], [(180, 70), (202, 70), (202, 92), (180, 92)]) > .5))
        p.made_of(WAX, [[(100, 108), (118, 108), (118, 132), (102, 132)], [(82, 178), (98, 180), (96, 212), (78, 210)], [(186, 218), (200, 218), (198, 246), (182, 246)], [(234, 192), (250, 194), (246, 222), (230, 218)],
                        [(200, 170), (214, 172), (212, 188), (198, 188)]])
        birds = [[(3, 135), (22, 106), (45, 68), (82, 53), (102, 60), (122, 82), (108, 104), (98, 96), (84, 122), (72, 136), (52, 138), (42, 136), (28, 165), (4, 170)],
                 [(116, 100), (116, 62), (98, 58), (104, 36), (125, 17), (150, 22), (165, 48), (181, 70), (174, 82), (162, 78), (160, 100), (163, 110), (152, 112), (138, 110)],
                 [(181, 108), (194, 92), (166, 102), (168, 90), (182, 78), (185, 66), (215, 69), (245, 108), (282, 165), (282, 200), (262, 200), (238, 174), (234, 162), (212, 158), (194, 135), (196, 150), (180, 150), (169, 140)]]
        pole = [(180, 58), (198, 62), (187, 92), (182, 110), (176, 122), (160, 122), (165, 100), (170, 80)]
        self.empty = over(p.cut([(-9, -9), (330, -9), (330, 320), (-9, 320)], minus=birds), p.cut(pole, hide=birds, colours=BRASS))
        self.all = p.cut([(-9, -9), (330, -9), (330, 320), (-9, 320)])
        self.heads = [(Pull(p, [(82, 72), (108, 88)], 16, 14, pin=(78, 88)), 0), (Pull(p, [(138, 35), (112, 48)], 18, 14, pin=(145, 55)), .4),
                      (Pull(p, [(200, 82), (172, 94)], 16, 14, pin=(210, 95)), .75)]

    def pose(self, move, way, i):
        return pulled(self.P, self.all, [(h, turn(h.pin, 9 * math.sin(2 * math.pi * (i / 4 + late)))) for h, late in self.heads])


def make():
    front, back, perch = Flock(1, FRONT, 152, 185), Flock(2, BACK, 150, 250), Perch()
    finishing = dict(ban=GREENS, crisp=.7, tidy=1)
    made = {f'walk.{way}.{i}': finish(who.pose('walk', way, i), who.P.families, gain=1.6, **finishing)
            for who, ways in ((front, ('sw', 'w', 's')), (back, ('nw', 'n'))) for way in ways for i in range(8)}
    made |= {f'stand.sw.{i}': finish(perch.pose('stand', 'sw', i), perch.P.families, gain=1.3, **finishing) for i in range(4)}
    made['perch.sw.0'] = finish(perch.empty, perch.P.families, gain=1.3, **finishing)
    made['dead.sw.0'] = finish(front.fallen(), front.P.families, gain=1.6, **finishing)
    return made


MAKES = {'denizen/carrion-rooks': make}
