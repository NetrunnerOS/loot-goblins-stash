"""Brushwork for the model: one texture per material, cut out of the art bible's goblin."""
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd

from puppet import GOBLIN, HEIGHT, SHEET, WIDTH

OUTLINES = {
    "hood": [(262, 205), (275, 155), (320, 112), (365, 102), (400, 108), (432, 118), (438, 142), (422, 162), (436, 186), (424, 215),
             (418, 250), (402, 235), (385, 205), (352, 196), (318, 196), (285, 212)],
    "cape": [(265, 388), (300, 395), (330, 412), (320, 440), (262, 428)],
    "sleeve": [(505, 318), (545, 312), (585, 340), (612, 380), (585, 372), (545, 388), (512, 372)],
    "face": [(252, 270), (262, 235), (310, 215), (345, 212), (372, 228), (392, 255), (395, 290), (385, 330), (365, 362), (330, 380),
             (300, 360), (285, 335), (262, 310)],
    "ear": [(420, 255), (445, 200), (530, 152), (490, 210), (462, 250)],
    "nose": [(290, 285), (315, 275), (335, 300), (330, 325), (305, 338), (285, 325)],
    "sack": [(560, 300), (620, 282), (690, 285), (745, 270), (792, 325), (800, 380), (788, 445), (745, 502), (692, 515), (655, 480),
             (630, 430), (625, 375), (600, 335)],
    "strap": [(455, 335), (480, 290), (520, 262), (560, 262), (620, 275), (560, 300), (500, 315), (470, 345)],
    "torso": [(365, 440), (410, 425), (470, 500), (520, 480), (545, 500), (520, 540), (450, 515), (385, 520), (360, 480)],
    "skirt": [(330, 540), (385, 535), (410, 560), (500, 560), (545, 590), (590, 585), (560, 618), (500, 615), (488, 660), (470, 645),
              (446, 690), (418, 640), (395, 600), (360, 565)],
    "trousers": [(300, 562), (360, 570), (378, 600), (355, 640), (352, 668), (285, 662), (272, 622)],
    "wrap": [(306, 692), (350, 690), (358, 715), (362, 745), (335, 755), (300, 768), (272, 768), (300, 740)],
    "warm": [(500, 400), (545, 390), (570, 410), (580, 455), (560, 472), (520, 452), (498, 432)],
    "foot": [(215, 790), (250, 768), (285, 775), (292, 800), (250, 812), (218, 812)],
    "skin": [(545, 392), (580, 385), (612, 410), (618, 460), (590, 475), (582, 440), (565, 405)],
    "hand": [(420, 355), (470, 348), (498, 375), (495, 425), (465, 432), (420, 415)],
    "cloak": [(625, 500), (680, 530), (712, 575), (732, 610), (722, 650), (700, 605), (665, 590), (640, 600), (622, 560)],
    "coins": [(515, 215), (555, 180), (590, 205), (640, 225), (690, 225), (660, 248), (600, 250), (540, 245)],
    "blade": [(78, 300), (84, 330), (82, 385), (108, 407), (123, 442), (160, 490), (140, 515), (88, 468), (52, 408), (52, 360)],
    "leather": [(400, 525), (420, 512), (500, 545), (515, 560), (590, 520), (605, 560), (560, 575), (505, 565), (440, 545)],
}

# How much of the painted light is taken out. The model's own light replaces it.
FLATTEN = {"sack": 0.45, "hood": 0.5, "trousers": 0.5, "skirt": 0.5, "strap": 0.5, "blade": 0, "coins": 0, "face": 0.35, "nose": 0.35,
           "ear": 0.45}

# How light each material is on average. Coins and the blade stay as painted.
LEVEL = {"hood": 0.275, "cape": 0.27, "sleeve": 0.27, "face": 0.47, "ear": 0.45, "nose": 0.52, "sack": 0.46, "strap": 0.58,
         "torso": 0.27, "skirt": 0.29, "trousers": 0.36, "wrap": 0.45, "warm": 0.45, "foot": 0.46, "skin": 0.46, "hand": 0.46,
         "cloak": 0.27, "leather": 0.31}

# Deeper folds, so that they survive at the game's size.
CONTRAST = {"sack": 1.35, "hood": 1.25, "trousers": 1.05, "skirt": 1.3, "cape": 1.2, "cloak": 1.2}

SKIN = ("face", "skin", "hand", "foot")


def texture(name, painting):
    sheet = Image.new("L", (WIDTH, HEIGHT))
    ImageDraw.Draw(sheet).polygon(OUTLINES[name], fill=255)
    inside = nd.binary_erosion(np.asarray(sheet) > 0, iterations=2)

    light = painting @ np.array([0.3, 0.59, 0.11], np.float32)
    around = nd.gaussian_filter(light * inside, 26) / np.maximum(nd.gaussian_filter(inside.astype(np.float32), 26), 1e-4)
    mean = light[inside].mean()
    level = LEVEL.get(name, mean)
    gain = (mean / np.maximum(around, 0.04)) ** FLATTEN.get(name, 0.75) * (level / mean)
    colour = np.clip(level * (painting * gain[..., None] / level) ** CONTRAST.get(name, 1.0), 0, 1)

    if name in SKIN:
        # Skin in warm light stays green, as in the front views.
        warm = nd.gaussian_filter(colour[..., 0], 3) < nd.gaussian_filter(colour[..., 1], 3) * 1.13
        warm = nd.gaussian_filter(warm.astype(np.float32), 2)[..., None]
        colour = np.clip(colour * (1 - warm) + colour * np.array([0.76, 1.03, 0.72]) * warm, 0, 1)
    return colour[mirrored_outward(inside)]


def mirrored_outward(inside):
    """For every pixel of the sheet, the pixel of the cut-out to copy. Mirrored at the edge, so that it does not smear."""
    y, x = nd.distance_transform_edt(~inside, return_distances=False, return_indices=True)
    down, across = np.mgrid[:HEIGHT, :WIDTH]
    far_y, far_x = 2 * y - down, 2 * x - across
    on_sheet = (far_y >= 0) & (far_y < HEIGHT) & (far_x >= 0) & (far_x < WIDTH)
    far_y, far_x = np.where(on_sheet, far_y, y), np.where(on_sheet, far_x, x)
    hit = inside[far_y, far_x]
    return np.where(hit, far_y, y), np.where(hit, far_x, x)


def write(folder):
    picture = Image.open(SHEET).convert("RGB").crop(GOBLIN).resize((WIDTH, HEIGHT), Image.LANCZOS)
    painting = np.asarray(picture).astype(np.float32) / 255
    for name in OUTLINES:
        Image.fromarray((texture(name, painting) * 255).astype(np.uint8)).save(folder / f"{name}.png")
