"""Anyone on two legs: how the parts of a painting move in each kind of step."""
from collections import namedtuple
from kit import *

# metres: ground covered in one round of 8 pictures. stance: share of the round a foot stays down. lift: how high it is raised.
# drop: how much lower the body is held. lean: how far it bends forward, in degrees. bob: how much it rises and falls.
# swing: arms and load. drop, lift and bob are in sprite pixels.
Gait = namedtuple('Gait', 'metres stance lift drop lean bob swing')
WALK = Gait(1.8, .55, 5.5, 0, 0, 1.3, 1.)
RUN = Gait(2.8, .42, 8, 1.5, 5, 1.9, 1.7)
SNEAK = Gait(1.2, .62, 4.5, 8, 7, .6, .6)
HEAVY = Gait(1.2, .64, 3, 3, 6, 1.5, 1.5)
MOVES = dict(walk=(WALK, 8), run=(RUN, 8), sneak=(SNEAK, 8), heavy=(HEAVY, 8), stand=(WALK, 4), crouch=(SNEAK, 4), strain=(HEAVY, 4))
STILL = ('stand', 'crouch', 'strain')
# One metre of floor in sprite pixels, by where the walker goes.
METRE = dict(sw=(-16, 8), w=(-22.63, 0), s=(0, 11.31), nw=(-16, -8), n=(0, -11.31))


class Leg:
    """hip, knee, ankle: in the painting. under: where the hip is while walking. mid: where the ankle is when that leg carries the weight.
    side: which way the knee bends, seen on the picture. twist: turns a foot that is not painted flat on the floor."""

    def __init__(self, P, thigh, shin, foot, hip, knee, ankle, under=None, mid=None, side=1, hide=(), shade=1., longer=1.08, twist=0):
        self.P, self.hip, self.knee, self.ankle, self.side, self.twist = P, hip, knee, ankle, side, twist
        self.under, self.mid = under or hip, mid or ankle
        self.thigh, self.shin, self.foot = [P.cut(p, hide=hide).tint(shade) if p else None for p in (thigh, shin, foot)]
        self.a, self.b = math.dist(hip, knee) * longer, math.dist(knee, ankle) * longer

    def draw(self, hip, ankle, tip, stand=False):
        P = self.P
        k = bend(hip, ankle, self.a, self.b, self.side)
        o = [P.place(self.shin, bone(self.knee, self.ankle, k, ankle, 1.04))]
        if self.foot is not None:
            o.append(P.place(self.foot, turn(self.ankle, tip + self.twist, np.array(ankle) - np.array(self.ankle))))
        if self.thigh is not None:
            o.append(P.place(self.thigh, bone(self.hip, self.knee, hip, k, 1.04)))
        return over(*o)


def step(p, g):
    """Along the way (metres), height (sprite pixels) and tilt (degrees) of a foot."""
    p %= 1
    r = g.stance * g.metres / 2
    if p < g.stance:
        t = p / g.stance
        return r * (1 - 2 * t), 0, (12 * (1 - t / .2) if t < .2 else (-24 * (t - .75) / .25 if t > .75 else 0))
    t = (p - g.stance) / (1 - g.stance)
    e = t * t * (3 - 2 * t)
    return r * (2 * e - 1), g.lift * math.sin(math.pi * t) + (1 - t), -24 + 36 * t


class Biped:
    """far, near: the two legs. body: (name, layer, pin, how) in the order they are drawn. how: rock and sway in degrees, push and lift
    in sprite pixels, late from 0 to 1, breath in degrees while standing, and pulls for limbs that are not cut loose.
    waist: the point the body bends at. small: how much smaller the steps are, for someone with short legs."""

    def __init__(self, P, far, near, body, waist, behind=(), size=1., back=False):
        self.P, self.far, self.near, self.body, self.waist, self.behind, self.size, self.back = P, far, near, body, waist, behind, size, back

    def pose(self, move, way, i, tweak=None):
        P, k = self.P, 1 / self.P.k * SS
        g, n = MOVES[move]
        go = move not in STILL
        ph = i / n
        low = g.drop * k * self.size
        c, s = math.cos(2 * math.pi * ph) * go, math.sin(2 * math.pi * ph) * go
        breathe = 0 if go else -.55 * k * math.sin(2 * math.pi * ph)
        wave = lambda p: g.bob * k * self.size * math.cos(4 * math.pi * p) * go + breathe
        bob, late = wave(ph) + low, wave(ph - .09) * (1 if go else .5) + low
        sway = .7 * k * s
        fwd = np.array(METRE[way], float) * k
        legs = []
        for leg, p, sign in ((self.far, ph + .5, 1), (self.near, ph, -1)):
            if go:
                m, l, tip = step(p, g)
                hip = np.array(leg.under, float) + (0, bob + sign * .35 * k * c)
                ank = np.array(leg.mid, float) + fwd * m - (0, l * k * self.size)
                tip = -tip * (.35 if way in ('s', 'n') else 1) * (.6 if self.back else 1)
            else:
                spread = 0 if move == 'stand' else sign * .3
                hip = np.array(leg.hip if move == 'stand' else leg.under, float) + (0, bob)
                ank = np.array(leg.ankle if move == 'stand' else leg.mid, float) + fwd * spread
                tip = 0
            legs.append(leg.draw(hip, ank, tip))
        lean = g.lean * (-1 if not self.back else 1) * (0 if way in ('s', 'n') else 1)
        bendover = Joint(rot(lean), self.waist, np.array(self.waist, float) + (0, 0))
        parts = []

        def joint(pin, how):
            q = g.swing
            deg = how.get('rock', 0) * c * q + how.get('sway', 0) * s * q
            shift = np.array([how.get('push', 0) * k * c * q, (late - bob) * how.get('late', 0) + how.get('lift', 0) * k * c * q])
            if not go:
                deg += how.get('breath', 0) * math.sin(2 * math.pi * ph)
            return deg, shift

        for name, layer, pin, how in self.body:
            deg, shift = joint(pin, how)
            j = turn(pin, deg, shift + (sway * how.get('side', 1), bob))
            if tweak and name in tweak:
                j = tweak[name](j)
            if 'pulls' in how:
                layer = pulled(P, layer, [(p, turn(p.pin, *joint(p.pin, p.how))) for p in how['pulls']])
            parts.append((name, P.place(layer, bendover @ j)))
        first = [l for n_, l in parts if n_ in self.behind]
        rest = [l for n_, l in parts if n_ not in self.behind]
        # Walking toward the viewer brings the front foot far down on the picture.
        rise = -max(0, fwd[1]) * g.stance * g.metres / 2 * (.5 if way == 's' else 0)
        blank = Layer(np.zeros((P.n, P.n, 4), np.float32))
        o = over(blank, *first, *legs, *rest)
        return P.place(o, turn((0, 0), 0, (0, rise))) if rise else o


def lying(P, layer, deg=78, low=7, flat=(.96, .82)):
    """Down on the floor, on the back. low: how far the body reaches below the point it lies on, in sprite pixels."""
    M = np.diag(flat) @ rot(deg)
    ys, xs = np.nonzero(layer.rgba[..., 3] > .5)
    all_ = (np.stack([xs, ys], 1) - P.foot) / P.k + P.pivot
    q = (all_ - P.pivot) @ M.T
    middle = np.array([(q[:, 0].min() + q[:, 0].max()) / 2, q[:, 1].max()])
    return P.place(layer, Joint(M, P.pivot, P.pivot - middle + (0, low * SS / P.k)))


def pictures(front, back, **finishing):
    """All pictures of a monster: it walks and stands in every view, and lies down in one."""
    made = {}
    for who, going, still in ((front, ('sw', 'w', 's'), ('sw',)), (back, ('nw', 'n'), ('nw', 'n'))):
        done = lambda layer: finish(layer, who.P.families, **finishing)
        made |= {f'walk.{way}.{i}': done(who.pose('walk', way, i)) for way in going for i in range(8)}
        made |= {f'stand.{way}.{i}': done(who.pose('stand', way, i)) for way in still for i in range(4)}
    made['dead.sw.0'] = finish(lying(front.P, front.pose('stand', 'sw', 0), flat=(.92, .8)), front.P.families, **finishing)
    return made
