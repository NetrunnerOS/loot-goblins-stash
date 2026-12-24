"""Anyone whose limbs are moved whole: spiders and toads."""
from biped import *


class Limb:
    """A limb that turns around its hip and stretches a little to reach its foot. phase: when it steps, as a share of the round."""

    def __init__(self, P, poly, hip, foot, phase, over=False, shade=1., hide=()):
        self.P, self.hip, self.foot, self.phase, self.over = P, hip, foot, phase, over
        self.layer = P.cut(poly, hide=hide).tint(shade)

    def draw(self, shift, move):
        hip, foot = np.array(self.hip, float), np.array(self.foot, float)
        return self.P.place(self.layer, bone(hip, foot, hip + shift, foot + move, 1.))


class Crawler:
    """gait: how all limbs step. rounds: how many of those fit in the 8 pictures of a walk."""

    def __init__(self, P, limbs, body, middle, pulls=(), gait=WALK, rounds=1, sway=1.2, bob=1.):
        self.P, self.limbs, self.body, self.middle, self.pulls = P, limbs, body, middle, pulls
        self.gait, self.rounds, self.sway, self.bob = gait, rounds, sway, bob

    def pose(self, move, way, i):
        P, k, go = self.P, SS / self.P.k, move == 'walk'
        ph = i / 8 * self.rounds if go else i / 4
        fwd = np.array(METRE[way], float) * k
        c, s = math.cos(2 * math.pi * ph), math.sin(2 * math.pi * ph)
        shift = np.array([0., self.bob * k * math.cos(4 * math.pi * ph)]) if go else np.array([0., -.5 * k * s])
        parts = []
        for limb in self.limbs:
            if go:
                metres, up, _ = step(ph + limb.phase, self.gait)
                parts.append((limb.over, limb.draw(shift, fwd * metres - (0, up * k))))
            else:
                parts.append((limb.over, limb.draw(shift, (0, 0))))
        layer = pulled(P, self.body, [(p, turn(p.pin, p.how.get('rock', 0) * c * go + p.how.get('sway', 0) * s * go + p.how.get('breath', 0) * s * (not go),
                                               np.array(p.how.get('push', (0, 0))) * k * s)) for p in self.pulls]) if self.pulls else self.body
        body = P.place(layer, turn(self.middle, self.sway * s * go, shift, (1, 1) if go else (1 - .006 * s, 1 + .012 * s)))
        blank = Layer(np.zeros((P.n, P.n, 4), np.float32))
        return over(blank, *[l for top, l in parts if not top], body, *[l for top, l in parts if top])


def all_ways(front, back, dead, **finishing):
    made = {}
    for who, going, still in ((front, ('sw', 'w', 's'), ('sw',)), (back, ('nw', 'n'), ('nw', 'n'))):
        done = lambda layer: finish(layer, who.P.families, **finishing)
        made |= {f'walk.{way}.{i}': done(who.pose('walk', way, i)) for way in going for i in range(8)}
        made |= {f'stand.{way}.{i}': done(who.pose('stand', way, i)) for way in still for i in range(4)}
    made['dead.sw.0'] = finish(dead, front.P.families, **finishing)
    return made
