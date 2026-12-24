"""How the goblin moves. The front views (puppet.py) and the back views (model.py) both follow this list."""
import math
from collections import namedtuple

# metres: ground covered in one round of pictures. game/scripts/BodySprite.cs must have the same number, or feet slide.
# stance: the share of a round that a foot stays on the floor. lift: how high a foot is raised.
# drop: how much lower the body is held. lean: how far it bends forward. bob: how much it rises and falls.
# swing: how much the arms and the sack move.
# lift, drop, lean and bob are in model units. One is about 0.6 px in the finished picture.
Gait = namedtuple("Gait", "metres stance lift drop lean bob swing")
WALK = Gait(1.8, 0.55, 9, 0, 0, 1.9, 1.0)
RUN = Gait(2.8, 0.42, 13, 2, 6, 3.0, 1.7)
SNEAK = Gait(1.2, 0.62, 7, 13, 8, 0.9, 0.6)
HEAVY = Gait(1.2, 0.64, 5, 5, 7, 2.4, 1.5)

MOVING = {"walk": WALK, "run": RUN, "sneak": SNEAK, "heavy": HEAVY}
STILL = {"stand": WALK, "crouch": SNEAK, "strain": HEAVY}
ROUND = 8   # pictures in one round of a moving gait
BREATH = 4  # pictures in one breath of someone who stands still


def foot(phase, gait):
    """Where a foot is at a moment of the round: metres ahead of the body, model units up, and degrees tipped."""
    phase %= 1
    reach = gait.stance * gait.metres / 2
    if phase < gait.stance:
        t = phase / gait.stance
        tip = 12 * (1 - t / 0.2) if t < 0.2 else -28 * (t - 0.75) / 0.25 if t > 0.75 else 0
        return reach * (1 - 2 * t), 0, tip
    t = (phase - gait.stance) / (1 - gait.stance)
    eased = t * t * (3 - 2 * t)
    return reach * (2 * eased - 1), gait.lift * math.sin(math.pi * t) + 1.5 * (1 - t), -28 + 40 * t
