"""The Hobgoblin from behind, from Gemini's painting. The art bible shows only his front."""
from biped import *

CLUB = [(82, 40), (83, 24), (92, 9), (108, 5), (122, 8), (133, 1), (138, 20), (145, 25), (153, 21), (156, 32), (200, 54), (250, 84), (282, 98),
        (330, 121), (343, 125), (341, 144), (326, 138), (334, 160), (330, 183), (323, 178), (325, 160), (317, 134), (285, 128), (276, 114),
        (250, 101), (200, 87), (150, 71), (135, 66), (131, 70), (122, 62), (108, 69), (103, 62), (90, 53)]
FIST = [(268, 102), (278, 91), (290, 89), (306, 94), (315, 110), (315, 129), (292, 129), (276, 122)]
FOREARM = [(277, 125), (292, 124), (317, 126), (319, 165), (317, 184), (306, 197), (296, 203), (283, 200), (277, 180), (285, 150)]
UPPER_ARM = [(230, 104), (258, 106), (275, 124), (281, 140), (291, 160), (300, 170), (318, 178), (316, 190), (300, 204), (285, 199), (262, 189), (250, 177),
             (240, 160), (238, 130)]
SHIELD = [(4, 250), (7, 220), (17, 195), (32, 175), (48, 168), (62, 172), (73, 185), (81, 205), (84, 240), (81, 270), (73, 295), (58, 319), (42, 330),
          (28, 327), (15, 307), (7, 280)]
SHIELD_ARM = [(68, 165), (125, 150), (135, 168), (129, 190), (119, 206), (111, 225), (111, 239), (94, 250), (87, 262), (95, 272), (91, 286), (78, 296), (70, 290),
              (80, 260), (82, 230), (78, 200), (70, 185)]
BARE_UPPER_ARM = [*SHIELD_ARM[:6], (100, 235), (82, 228), (76, 200), (70, 185)]
PAULDRON = [(69, 135), (72, 114), (83, 107), (80, 93), (93, 95), (105, 85), (112, 77), (130, 76), (146, 83), (159, 105), (166, 125), (161, 139), (137, 155),
            (125, 151), (119, 168), (95, 159), (71, 161), (68, 148)]
HEAD = [(139, 78), (150, 40), (165, 24), (185, 20), (202, 29), (212, 47), (228, 42), (223, 60), (212, 71), (207, 82), (223, 110), (214, 116), (213, 126),
        (202, 134), (195, 120), (182, 110), (177, 120), (170, 100), (160, 95), (150, 92), (142, 87)]
TORSO = [(140, 80), (232, 80), (264, 105), (254, 145), (251, 180), (243, 205), (249, 212), (246, 222), (262, 224), (262, 240), (271, 250), (264, 264),
         (267, 288), (250, 291), (240, 278), (232, 302), (222, 320), (214, 332), (202, 349), (193, 329), (180, 326), (165, 306), (158, 292), (143, 308),
         (97, 293), (107, 255), (114, 245), (121, 225), (120, 205), (126, 190), (130, 165), (140, 150)]
FLAP = [(152, 306), (165, 300), (190, 320), (186, 330), (172, 343), (165, 327), (157, 326)]
NEAR_THIGH = [(98, 270), (165, 270), (165, 312), (153, 330), (151, 342), (92, 342), (85, 320), (90, 298)]
NEAR_SHIN = [(90, 338), (153, 332), (156, 350), (143, 361), (143, 398), (100, 398), (98, 354)]
NEAR_FOOT = [(65, 392), (71, 379), (95, 375), (110, 384), (143, 384), (146, 415), (122, 423), (90, 413), (69, 406)]
FAR_THIGH = [(222, 265), (263, 265), (266, 300), (275, 318), (221, 332), (221, 312), (226, 295)]
FAR_SHIN = [(220, 326), (230, 318), (275, 304), (283, 320), (277, 336), (284, 365), (285, 384), (248, 380), (240, 352), (235, 342), (224, 342)]
FAR_FOOT = [(226, 375), (234, 356), (250, 360), (262, 368), (285, 364), (287, 393), (268, 401), (248, 393), (229, 383)]
LEGS = [NEAR_THIGH, NEAR_SHIN, NEAR_FOOT, FAR_THIGH, FAR_SHIN, FAR_FOOT]

SKIN = '16141A 26222C 6E3820 A95B30 A45A3F C97A2B 5C3A24'
IRON = '16141A 26222C 3A424E 636D7A 9BA5B0 5A4640 DCE2E5'
LEATHER = '16141A 26222C 4E3928 5C3A24 6E3820 7C5D3F 5A4640'
HAIR = '16141A 26222C 4E3928 5C3A24'
WOOD = '16141A 26222C 4E3928 5C3A24 7C5D3F 8F7039 A8845E'
FUR = '26222C 4E3928 7C5D3F 8F7039 A8845E'

SHOULDER, ELBOW, HAND = (250, 130), (298, 188), (292, 110)
LEFT_SHOULDER, LEFT_ELBOW, LEFT_HAND = (105, 165), (96, 222), (76, 296)
CLUB_WAY = unit((-190, -76))

# The words are those of hobgoblin.py. far: the club is on the other side of him. side: which way the elbow points.
SAP = [dict(hand=(300, 85), club=28, lean=3, step=-.1),
       dict(hand=(305, 68), club=85, long=.8, lean=6, step=-.2),
       dict(hand=(262, 45), club=30, long=.8, lean=-4, step=.5, low=4),
       dict(hand=(205, 82), club=-28, long=.85, lean=-11, step=.9, low=12, far=True, side=-1),
       dict(hand=(200, 92), club=-36, long=.85, lean=-10, step=.9, low=13, far=True, side=-1),
       dict(hand=(262, 72), club=6, long=.9, lean=-3, step=.4, low=4)]
# guard: where the left fist goes without a shield.
PARRY = [dict(shield=(-6, -26), tilt=4, step=.1, guard=(52, 222)),
         dict(shield=(-14, -78), lean=-3, step=.3, low=5, tilt=12, guard=(44, 118)),
         dict(shield=(-6, -70), lean=4, step=.1, low=9, tilt=8, guard=(54, 112)),
         dict(shield=(-13, -76), lean=-2, step=.3, low=5, tilt=12, guard=(45, 119))]


def left_arm(p, elbow=LEFT_ELBOW, hand=LEFT_HAND):
    """The hand behind the shield is not in the painting, so it is the other one, mirrored."""
    lower = bone(ELBOW, HAND, elbow, hand, -1)
    return over(p.place(p.cut(FOREARM), lower), p.place(p.cut(FIST), lower), p.place(p.cut(BARE_UPPER_ARM, hide=[SHIELD, PAULDRON]), bone(LEFT_SHOULDER, LEFT_ELBOW, LEFT_SHOULDER, elbow)))


def back(shield=True):
    im, solid = view('01-hobgoblin.png', 1)
    p = Painting(im, .221, (185, 409), 128, solid)
    p.made_of(LEATHER, [TORSO, FLAP, *LEGS])
    p.made_of(SKIN, [[(130, 80), (262, 80), (262, 150), (250, 205), (120, 205)], SHIELD_ARM[:6], UPPER_ARM, FOREARM, FIST, [(60, 262), (96, 262), (96, 296), (60, 296)], HEAD])
    p.made_of(LEATHER, [[(222, 100), (245, 100), (240, 125), (232, 155), (205, 185), (175, 205), (120, 218), (120, 204), (170, 192), (205, 160), (225, 130)],
                        [(170, 138), (185, 138), (245, 190), (240, 208), (175, 158)], [(82, 228), (111, 225), (111, 250), (86, 260)]])
    p.made_of(FUR, [[(118, 205), (245, 205), (250, 214), (243, 224), (122, 224)], [(112, 240), (246, 240), (246, 262), (205, 270), (150, 262), (112, 252)],
                    [(90, 334), (156, 332), (156, 352), (95, 358)], [(220, 322), (283, 306), (281, 326), (262, 342), (224, 340)]])
    p.made_of(HAIR, [[(140, 72), (150, 40), (165, 24), (185, 20), (202, 29), (212, 50), (210, 72), (223, 110), (213, 126), (202, 134), (177, 120), (150, 92)]])
    p.made_of(WOOD, [CLUB, SHIELD])
    p.made_of(IRON, p.dull(.3, .16, 1.5, [CLUB[:14] + CLUB[-6:], SHIELD, TORSO, [(289, 124), (317, 124), (317, 160), (289, 158)], NEAR_SHIN, NEAR_FOOT, FAR_FOOT]))
    p.made_of(IRON, [PAULDRON])
    near = Leg(p, NEAR_THIGH, NEAR_SHIN, NEAR_FOOT, (130, 288), (122, 340), (120, 388), under=(146, 288), mid=(153, 388), hide=[TORSO])
    far = Leg(p, FAR_THIGH, FAR_SHIN, FAR_FOOT, (244, 288), (250, 330), (262, 372), under=(222, 288), mid=(217, 376), hide=[TORSO], shade=.88)
    arm = over(p.cut(UPPER_ARM, hide=[CLUB]), p.cut(CLUB), p.cut(FOREARM), p.cut(FIST))
    ward = over(p.cut(SHIELD_ARM, hide=[PAULDRON]), p.cut(SHIELD)) if shield else left_arm(p)
    body = [('flap', p.cut(FLAP), (170, 300), dict(sway=5)),
            ('torso', p.cut(TORSO, hide=[CLUB, PAULDRON, UPPER_ARM, HEAD]), (185, 270), dict(rock=.8)),
            ('head', p.cut(HEAD, hide=[CLUB]), (180, 100), dict(sway=1.2, late=.15, side=.8)),
            ('ward', ward, LEFT_SHOULDER, dict(rock=-2.6, push=-.4, late=.4, breath=.5)),
            ('pauldron', p.cut(PAULDRON), (125, 130), dict(rock=-1., late=.5)),
            ('arm', arm, SHOULDER, dict(rock=1.5, late=.3))]
    return Biped(p, far, near, body, (185, 265), behind=('flap',), size=1.15, back=True)


class Fighter:
    """The Hobgoblin from behind with free arms."""

    def __init__(self, who, shield=True):
        p = self.p = who.P
        self.who, self.has_shield = who, shield
        self.parts = {name: layer for name, layer, _, _ in who.body}
        self.club, self.fist = p.cut(CLUB, hide=[FIST], colours=WOOD), p.cut(FIST)
        self.upper, self.forearm = p.cut(UPPER_ARM, hide=[CLUB]), p.cut(FOREARM)
        self.shield, self.shield_arm = p.cut(SHIELD), p.cut(SHIELD_ARM, hide=[PAULDRON, SHIELD])

    def ward(self, shift, tilt, guard):
        p = self.p
        if not self.has_shield:
            a, b = math.dist(LEFT_SHOULDER, LEFT_ELBOW), math.dist(LEFT_ELBOW, LEFT_HAND)
            hand = np.array(LEFT_SHOULDER) + unit(np.subtract(guard, LEFT_SHOULDER)) * min(math.dist(guard, LEFT_SHOULDER), (a + b) * .998)
            return left_arm(p, bend(LEFT_SHOULDER, hand, a, b, -1), hand)
        grip = np.array((84, 268.))
        return over(p.place(self.shield_arm, bone(LEFT_SHOULDER, grip, LEFT_SHOULDER, grip + np.array(shift) * (1.6, 1))), p.place(self.shield, turn((45, 250), tilt, shift)))

    def pose(self, hand=HAND, club=0, long=1., lean=0, step=0, shield=None, low=0, tilt=0, guard=None, far=False, side=1):
        p, who, parts = self.p, self.who, self.parts
        waist = np.array(who.waist, float)
        body = Joint(rot(lean), waist, waist + (0, low))
        ahead = np.array(METRE['nw'], float) * SS / p.k
        put = lambda layer, joint=Joint(): p.place(layer, body @ joint)
        legs = [who.far.draw(np.add(who.far.hip, (0, low)), who.far.ankle + ahead * step * .5, 0),
                who.near.draw(np.add(who.near.hip, (0, low)), who.near.ankle - ahead * step * .35, 0)]
        ward = put(self.ward(shield, tilt, guard)) if shield else put(parts['ward'])
        a, b = math.dist(SHOULDER, ELBOW), math.dist(ELBOW, HAND)
        reach = np.subtract(hand, SHOULDER)
        hand = np.array(SHOULDER) + unit(reach) * min(np.hypot(*reach), (a + b) * .998)
        elbow = bend(SHOULDER, hand, a, b, side)
        grip = Joint(rot(club) @ (np.eye(2) - (1 - long) * np.outer(CLUB_WAY, CLUB_WAY)), HAND, hand)
        arm = [put(self.upper, bone(SHOULDER, ELBOW, SHOULDER, elbow)), put(self.club, grip), put(self.forearm, bone(ELBOW, HAND, elbow, hand)),
               put(self.fist, turn(HAND, club * .6, hand - np.array(HAND)))]
        chest = [put(parts['torso']), put(parts['head'])]
        return over(put(parts['flap']), *legs, *(arm + chest if far else chest), ward, put(parts['pauldron']), *([] if far else arm))
