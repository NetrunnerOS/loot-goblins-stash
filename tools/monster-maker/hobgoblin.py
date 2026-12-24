"""The Hobgoblin, from the art bible's painting."""
import hobgoblin_back as behind
from biped import *

CLUB = [(735, 215), (840, 158), (842, 108), (885, 130), (908, 95), (915, 34), (960, 68), (1000, 42), (1045, 44), (1090, 80),
        (1097, 130), (1087, 177), (1052, 195), (1053, 254), (1012, 234), (955, 278), (930, 254), (825, 310), (770, 330)]
HEAD = [(453, 256), (505, 287), (520, 230), (568, 192), (600, 170), (668, 156), (728, 188), (775, 250), (790, 290), (852, 241),
        (832, 315), (875, 352), (835, 360), (805, 400), (790, 445), (765, 490), (735, 560), (738, 650), (708, 705), (682, 680),
        (690, 620), (640, 640), (637, 720), (597, 773), (560, 705), (560, 630), (545, 640), (520, 692), (492, 650), (508, 600),
        (498, 530), (495, 430), (500, 375), (470, 330)]
# The arm on the left of the picture, with the end of the club that it holds.
ARM = [(505, 372), (500, 440), (465, 480), (470, 560), (490, 650), (480, 740), (400, 820), (372, 832), (312, 860), (245, 832),
       (205, 795), (172, 682), (190, 645), (148, 695), (160, 780), (138, 888), (98, 802), (118, 705), (75, 732), (42, 690), (44, 655),
       (75, 633), (150, 608), (148, 560), (200, 488), (262, 470), (322, 490), (440, 425)]
SHIELD = [(893, 1000), (898, 900), (940, 800), (1005, 722), (1080, 685), (1150, 673), (1230, 693), (1272, 735), (1320, 765),
          (1352, 850), (1370, 950), (1362, 1060), (1322, 1150), (1290, 1178), (1242, 1250), (1180, 1280), (1110, 1272), (1040, 1232),
          (970, 1172), (918, 1090)]
PAULDRON = [(778, 540), (800, 460), (835, 370), (885, 325), (960, 328), (975, 370), (1030, 395), (1080, 365), (1080, 430), (1128, 435),
            (1115, 475), (1140, 520), (1155, 575), (1140, 610), (985, 660), (960, 630), (925, 640), (850, 600), (790, 565)]
TORSO = [(465, 470), (600, 480), (780, 400), (900, 560), (1130, 600), (1150, 680), (1000, 720), (960, 800), (925, 860), (910, 900),
         (900, 1130), (830, 1132), (800, 1190), (762, 1200), (752, 1292), (716, 1240), (702, 1302), (680, 1262), (642, 1345),
         (600, 1235), (560, 1150), (500, 1092), (470, 1098), (383, 1075), (420, 1030), (378, 1010), (378, 975), (432, 930), (410, 880),
         (470, 865), (485, 840), (455, 815), (485, 790), (480, 740), (400, 820), (350, 640), (380, 540), (440, 490)]
# The far leg is the one on the left of the picture.
FAR_THIGH = [(400, 1060), (560, 1060), (585, 1200), (592, 1255), (490, 1262), (420, 1282), (358, 1240), (353, 1170), (370, 1115)]
FAR_SHIN = [(372, 1262), (385, 1318), (412, 1312), (398, 1372), (420, 1402), (470, 1430), (530, 1425), (572, 1380), (582, 1300),
            (602, 1252), (540, 1230), (420, 1240)]
FAR_FOOT = [(283, 1462), (330, 1410), (375, 1382), (420, 1385), (480, 1420), (525, 1400), (545, 1345), (580, 1340), (590, 1380),
            (587, 1442), (480, 1478), (410, 1512), (330, 1518), (286, 1492)]
NEAR_THIGH = [(770, 1080), (960, 1080), (985, 1180), (1002, 1240), (985, 1312), (912, 1334), (832, 1312), (812, 1240), (790, 1190)]
NEAR_SHIN = [(802, 1312), (840, 1285), (980, 1290), (1022, 1262), (1048, 1302), (1022, 1332), (1032, 1440), (1032, 1475), (960, 1500),
             (882, 1492), (872, 1392), (818, 1362)]
NEAR_FOOT = [(868, 1542), (885, 1482), (905, 1462), (1030, 1448), (1050, 1490), (1073, 1530), (1064, 1600), (980, 1615), (890, 1604)]
LEGS = [FAR_THIGH, FAR_SHIN, FAR_FOOT, NEAR_THIGH, NEAR_SHIN, NEAR_FOOT]
# For swinging the club, the arm comes apart, and the club is made whole where the head hid it.
FIST = [(148, 560), (200, 488), (262, 470), (322, 490), (345, 520), (362, 560), (340, 600), (330, 645), (200, 672), (170, 640), (150, 605)]
FOREARM = [(172, 682), (200, 640), (330, 625), (372, 690), (378, 760), (372, 832), (312, 860), (245, 832), (205, 795)]
UPPER_ARM = [(390, 560), (440, 490), (480, 500), (490, 650), (480, 745), (400, 830), (330, 850), (300, 800), (350, 640)]
WHOLE_CLUB = [(44, 655), (75, 633), (150, 600), (440, 425), (505, 372), (735, 215), *CLUB[1:-1], (780, 330), (640, 415), (500, 490),
              (330, 580), (195, 650), (160, 690), (160, 780), (138, 888), (98, 802), (118, 705), (75, 732), (42, 690)]
CHEST = [*TORSO[:27], (470, 865), (485, 840), (462, 815), (490, 790), (478, 740), (465, 640)]

SKIN = '16141A 26222C 6E3820 A95B30 A45A3F C97A2B 5C3A24'
IRON = '16141A 26222C 3A424E 636D7A 9BA5B0 5A4640 DCE2E5'
LEATHER = '16141A 26222C 4E3928 5C3A24 6E3820 7C5D3F 5A4640'
HAIR = '16141A 26222C 4E3928 5C3A24 7C5D3F'
WOOD = '16141A 26222C 4E3928 5C3A24 7C5D3F 8F7039 A8845E'
TUSKS = '16141A F3EAD6 D6C7B2 C8BFA8 6E3820 A95B30'
EYES = '16141A D9A738 E59A3C 6E3820 A95B30'

SHOULDER, ELBOW, HAND = (450, 560), (330, 790), (255, 565)
CLUB_WAY = unit((985, -560))

# hand: where the fist goes. club: how far the club turns around it. long: how long it looks, because it also swings toward the viewer.
# step: how far the front foot goes ahead. shield: how far the shield moves, and tilt how far it turns.
SAP = [dict(hand=(290, 470), club=-14, lean=4, step=-.1),
       dict(hand=(330, 420), club=-48, long=.72, lean=7, step=-.2),
       dict(hand=(215, 470), club=-105, long=.62, lean=-5, step=.5, low=20),
       dict(hand=(215, 745), club=-172, long=.6, lean=-13, step=.9, low=50),
       dict(hand=(225, 790), club=-180, long=.62, lean=-12, step=.9, low=55),
       dict(hand=(240, 680), club=-70, long=.6, lean=-4, step=.4, low=15)]
# guard: where the fist goes when he has no shield.
PARRY = [dict(shield=(-90, -60), step=.1, guard=(960, 900)),
         dict(shield=(-230, -190), lean=-3, step=.3, low=20, tilt=-6, guard=(905, 600)),
         dict(shield=(-190, -170), lean=4, step=.1, low=35, tilt=-1, guard=(950, 570)),
         dict(shield=(-225, -185), lean=-2, step=.3, low=20, tilt=-6, guard=(910, 605))]


BARE_ELBOW, BARE_HAND = (1088, 742), (1052, 972)


def bare_arm(p, hand=BARE_HAND, elbow=BARE_ELBOW):
    """The forearm behind the shield is not in the painting, so it is the other one, mirrored."""
    lower = bone(ELBOW, HAND, elbow, hand, -1)
    return over(p.place(p.cut(FOREARM, hide=[FIST]), lower), p.place(p.cut(FIST), lower))


def front(shield=True):
    p = Painting(art_bible((490, 80, 950, 730), 3), .0614, (700, 1558), 128)
    p.made_of(LEATHER, [TORSO, *LEGS])
    p.made_of(WOOD, [CLUB, SHIELD])
    p.made_of(SKIN, [ARM, HEAD, [(465, 500), (780, 420), (1140, 600), (1150, 690), (1000, 720), (940, 800), (850, 840), (620, 780),
                                 (480, 790), (400, 820), (350, 640), (380, 540)]])
    p.made_of(LEATHER, [[(460, 490), (500, 480), (760, 600), (790, 640), (490, 810), (480, 770), (630, 690)],
                        [(620, 760), (660, 730), (850, 830), (850, 850), (740, 850)]])
    p.made_of(HAIR, [[(560, 190), (668, 156), (728, 188), (775, 250), (700, 215), (620, 205), (585, 250)],
                     [(498, 400), (530, 480), (640, 480), (700, 440), (730, 330), (790, 445), (735, 560), (738, 650), (708, 705),
                      (597, 773), (520, 692), (498, 530)]])
    p.made_of(WOOD, [[(44, 655), (150, 605), (200, 640), (75, 735)], [(320, 488), (440, 425), (505, 372), (500, 440), (350, 540)],
                     [(98, 690), (160, 690), (160, 888), (98, 880)]])
    p.made_of(LEATHER, [[(200, 680), (330, 640), (370, 720), (330, 800), (240, 812)]])
    p.made_of(IRON, p.dull(.34, .22, 2, [CLUB, PAULDRON, TORSO, SHIELD, *LEGS]))
    p.made_of(IRON, [PAULDRON])
    p.made_of(TUSKS, [[(525, 415), (680, 400), (680, 465), (530, 465)]])
    p.made_of(EYES, [[(530, 340), (570, 335), (572, 362), (535, 362)], [(635, 335), (680, 332), (680, 362), (640, 362)]])
    far = Leg(p, FAR_THIGH, FAR_SHIN, FAR_FOOT, (490, 1085), (425, 1235), (490, 1420), under=(540, 1090), mid=(545, 1410),
              hide=[TORSO], shade=.88)
    near = Leg(p, NEAR_THIGH, NEAR_SHIN, NEAR_FOOT, (870, 1120), (905, 1255), (960, 1455), under=(810, 1125), mid=(850, 1500),
               hide=[SHIELD, TORSO])
    body = [('club', p.cut(CLUB), (480, 520), dict(rock=1.5, late=.3)),
            ('torso', p.cut(TORSO, hide=[SHIELD, PAULDRON, HEAD, ARM, CLUB]), (690, 1000), dict(rock=.8)),
            ('shield', p.cut(SHIELD) if shield else bare_arm(p), (1080, 640), dict(rock=-2.2, push=-.4, late=.4, breath=.5)),
            ('pauldron', p.cut(PAULDRON), (900, 560), dict(rock=-1., late=.5)),
            ('arm', p.cut(ARM), (480, 520), dict(rock=1.5, late=.3)),
            ('head', p.cut(HEAD), (650, 560), dict(sway=1.2, late=.15, side=.8))]
    return Biped(p, far, near, body, (700, 980), size=1.15)


class Fighter:
    """The Hobgoblin with a free arm."""

    def __init__(self, who, shield=True):
        p = self.p = who.P
        self.who, self.has_shield = who, shield
        self.parts = {name: layer for name, layer, _, _ in who.body}
        self.fist, self.forearm = p.cut(FIST), p.cut(FOREARM, hide=[FIST])
        self.upper, self.chest = p.cut(UPPER_ARM, hide=[HEAD]), p.cut(CHEST, hide=[SHIELD, PAULDRON, HEAD, CLUB, UPPER_ARM])
        self.club = p.cut(WHOLE_CLUB, hide=[FIST, HEAD, [(500, 372), (735, 215), (825, 310), (500, 470)]], colours=WOOD)

    def pose(self, hand=HAND, club=0, long=1., lean=0, step=0, shield=None, low=0, tilt=0, guard=None):
        p, who, parts = self.p, self.who, self.parts
        waist = np.array(who.waist, float)
        body = Joint(rot(lean), waist, waist + (0, low))
        ahead = np.array(METRE['sw'], float) * SS / p.k
        put = lambda layer, joint=Joint(): p.place(layer, body @ joint)
        legs = [who.far.draw(np.add(who.far.hip, (0, low)), who.far.ankle - ahead * step * .35, 0),
                who.near.draw(np.add(who.near.hip, (0, low)), who.near.ankle + ahead * step * .6, 0)]
        if shield:
            ward = put(parts['shield'], turn((1100, 900), tilt, shield)) if self.has_shield else put(bare_arm(p, guard))
            return over(*legs, put(parts['club']), put(parts['torso']), put(parts['pauldron'], turn((900, 560), 0, np.array(shield) * .12)),
                        put(parts['arm']), put(parts['head']), ward)
        a, b = math.dist(SHOULDER, ELBOW), math.dist(ELBOW, HAND)
        reach = np.subtract(hand, SHOULDER)
        hand = np.array(SHOULDER) + unit(reach) * min(np.hypot(*reach), (a + b) * .998)
        elbow = bend(SHOULDER, hand, a, b, -1)
        grip = Joint(rot(club) @ (np.eye(2) - (1 - long) * np.outer(CLUB_WAY, CLUB_WAY)), HAND, hand)
        return over(*legs, put(self.chest), put(parts['shield']), put(parts['pauldron']), put(parts['head']),
                    put(self.upper, bone(SHOULDER, ELBOW, SHOULDER, elbow)), put(self.club, grip),
                    put(self.forearm, bone(ELBOW, HAND, elbow, hand)), put(self.fist, turn(HAND, club * .6, hand - np.array(HAND))))


def pictures(shield):
    made = {}
    for who, fighter, going, still, sap, parry in (
            (front(shield), Fighter, ('sw', 'w', 's'), ('sw',), SAP, PARRY),
            (behind.back(shield), behind.Fighter, ('nw', 'n'), ('nw', 'n'), behind.SAP, behind.PARRY)):
        done = lambda layer: finish(layer, who.P.families, ban=GREENS + VIOLETS, crisp=.7, gain=1.3, tidy=1)
        for move, (_, count) in MOVES.items():
            for way in still if move in STILL else going:
                for i in range(count):
                    made[f'{move}.{way}.{i}'] = done(who.pose(move, way, i))
        fighter = fighter(who, shield)
        for move, poses in dict(sap=sap, parry=parry).items():
            for i, pose in enumerate(poses):
                made[f'{move}.{going[0]}.{i}'] = done(fighter.pose(**pose))
        if 'sw' in going:
            made['dead.sw.0'] = done(lying(who.P, who.pose('stand', 'sw', 0), flat=(.92, .8)))
    return made


# With a shield in his hand, and without one.
MAKES = {'goblin/hobgoblin': lambda: pictures(True), 'goblin/hobgoblin-bare': lambda: pictures(False)}
