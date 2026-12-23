import sys
from pathlib import Path
sys.path.insert(0, sys.argv[1]); import icons
from PIL import Image, ImageDraw, ImageFont
d = Path(sys.argv[1]); known = icons.items(); ids = sys.argv[3].split(",")
font = ImageFont.truetype("arial.ttf", 16); CW, CH = 330, 420
sheet = Image.new("RGBA", (CW*5, CH*2), "#7C5D3F"); dr = ImageDraw.Draw(sheet)
for n, i in enumerate(ids):
    im = Image.open(d/"finished"/icons.file_name(known[i])); fp = known[i]["footprint"]
    assert im.size == (48*fp["width"], 48*fp["height"]), i
    cols = {c for _, c in im.getcolors(1 << 20)}; assert {c[:3] for c in cols if c[3]} <= set(icons.SWATCHES) and {c[3] for c in cols} <= {0, 255}, i
    x, y = (n % 5)*CW, (n // 5)*CH
    dr.text((x + 10, y + 10), f"{i} {known[i]['name']}", font=font, fill="#F3EAD6")
    r = Image.open(d/"raw"/f"{i}.png").convert("RGBA"); r.thumbnail((110, 190)); sheet.paste(r, (x + 10, y + 40))
    sheet.alpha_composite(im, (x + 10 + (110-im.width)//2, y + 245))
    big = im.resize((im.width*2, im.height*2), 0); sheet.alpha_composite(big, (x + 130 + (192-big.width)//2, y + 50))
sheet.convert("RGB").save(sys.argv[2]); print("palette and size checks passed:", len(ids))
