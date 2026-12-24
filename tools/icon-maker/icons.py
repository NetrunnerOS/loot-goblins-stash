"""Loot Goblin's Stash icon helper. Runs offline: it never calls an API or costs money.

  python icons.py prompts   writes one prompt per item in DETAILS into prompts/
  python icons.py finish    turns raw/NNN.png (or .jpg/.webp) into game-size icons
                            in finished/, plus finished/compare.png
"""
import json, math, re, sys
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent
CELL, MARGIN, OUTLINE = 48, 2, 2
INK = (0x16, 0x14, 0x1A)
DETAILS = {  # item id -> material details for the bible's [ITEM NAME & MATERIAL DETAILS] slot
    "001": "short pitted steel blade (#9BA5B0) with orange rust patches and nicked edges, rusted iron crossguard (#5A4640), brown leather-wrapped grip, round steel pommel, blade pointing straight up",
    "046": "ornate engraved gold ring (#D9A738) standing upright, set with one large faceted ruby (#9E2A2B)",
    "064": "small aged bone skull (#C8BFA8) with a chattering open jaw, hanging from a loop of frayed cord, no glow, no aura, no magic effects",
    "002": "short wide thief's dagger, stubby curved single-edged steel blade (#9BA5B0) with one deep square notch near the base, no crossguard, dark leather grip (#4E3928), open iron finger ring pommel (#5A4640), blade pointing straight up",
    "003": "small round oak shield (#5C3A24) seen from the front, split and splintered planks, dented rusted iron rim and central boss (#5A4640)",
    "004": "broken-off pike head, long steel spear point (#9BA5B0) with small side lugs, rusted iron socket (#5A4640) and a short snapped stub of wooden shaft (#5C3A24), point facing straight up",
    "005": "old wooden crossbow (#5C3A24) seen from above, stock vertical and bow limbs across the top, tarnished iron fittings (#5A4640), its bowstring snapped with two loose frayed ends dangling",
    "006": "tall holy mace, gilded head (#D9A738) shaped like a sun with short flanged rays, long straight steel shaft (#9BA5B0), leather-wrapped grip, gold pommel, head at the top",
    "007": "tall slender recurve bow of warm yew wood (#A8845E), tips curving forward, dark leather grip (#4E3928) in the middle, bold thick cord-like pale string (#DCE2E5) about half as thick as the limbs, standing vertical",
    "008": "huge headsman's cleaver, very broad heavy rectangular steel blade (#9BA5B0) with a worn dark edge, thick dark leather-wrapped two-hand grip (#4E3928), iron pommel, blade at the top, no blood",
    "009": "tall elegant rapier, very thin silvered blade (#DCE2E5), ornate swept silver basket hilt with small gold accents (#D9A738), dark grip, blade pointing straight up",
    "010": "tall heavy kite shield seen from the front, riveted steel plates (#9BA5B0) banded with dark iron (#5A4640), pointed bottom, dents and scratches, no emblem",
    "011": "matched pair of slim stiletto daggers standing side by side, needle-thin steel blades (#9BA5B0) pointing straight up, small dark guards, grips wrapped in dark crimson cord (#9E2A2B)",
    "012": "tall sturdy charred-wood staff (#5C3A24), big claw-shaped gold head (#D9A738) gripping one large glowing ruby (#9E2A2B), gold foot cap",
    "013": "squat massive war hammer, huge blocky steel head (#636D7A) with brass edges (#8F7039) and three chunky glowing amber runes (#E59A3C), short thick leather-wrapped handle, head at the top",
    "015": "round throwing ring of tarnished brass (#8F7039), outer edge lined with curved saw-like blades, open center crossed by three spokes and a small gear hub, seen from the front",
    "018": "small ornate round shield of bright silvery mithril (#DCE2E5) seen from the front, scalloped edge, raised eight-pointed star around a pale blue-grey gem",
    "021": "folded hooded brown wool cloak tied with thick cord, patched and mud-stained along the hem",
    "025": "neatly folded wide stack of cream linen robes (#D6C7B2) with torn frayed edges and a gold-embroidered stole (#D9A738) laid across it",
    "014": "huge two-handed sword pointing up, very wide wavy flame-shaped steel blade (#9BA5B0), broad gold cross guard (#D9A738) with curled ends, long red leather grip (#9E2A2B), heavy round gold pommel",
    "016": "short thick wand made from one gently curved yellowed rib bone (#C8BFA8) with chunky carved grooves, a tiny bone skull at the top, black leather wrapped handle",
    "017": "very tall thick cone-shaped jousting lance pointing up, fluted steel (#9BA5B0) wrapped with a broad gold spiral band (#D9A738), big round gold hand guard near the bottom, short thick leather grip (#5C3A24)",
    "019": "huge heavy war bow standing upright, very thick curved limbs of pale dragon bone (#C8BFA8) with jagged bone spurs, dark leather grip with gold bands, one straight thick rope-like bowstring",
    "020": "long broad straight sword pointing up, dark midnight-blue steel blade with a few pale star shapes (#DCE2E5) inlaid down the center, gold crescent-moon guard (#D9A738), dark blue grip, round pale moonstone pommel",
    "022": "sleeveless jerkin of rough brown boar hide (#5C3A24) laid flat, coarse dark fur trim on shoulders and collar, two thick leather straps with brass buckles (#8F7039)",
    "023": "simple round steel kettle hat (#9BA5B0) with a wide flat brim, one large dent in the dome, rust patches (#A95B30), riveted band, short thick leather chin strap",
    "026": "fat tightly rolled-up bedroll on its side, green-brown canvas outside (#3B4D2B), thick cream fur lining (#D6C7B2) showing as a spiral at the round end, two broad leather straps with buckles",
    "027": "pair of low soft leather boots (#5C3A24) side by side in side view, toes pointing right, folded cuffs, wrapped with broad cloth strips",
    "028": "pair of polished steel plate leg guards (#9BA5B0) side by side seen from the front, big rounded knee cups, ridged shin plates, dark leather straps at the sides",
    "029": "pair of dark iron shoulder guards (#636D7A) joined by a thick leather strap, layered rounded plates with fat steel spikes on top, rust-brown leather edging",
    "031": "pair of big heavy dark iron plate gauntlets (#636D7A) side by side, fingers pointing right, wide flared riveted cuffs, chunky layered finger plates",
    "032": "rich deep red velvet sleeveless long coat (#9E2A2B) laid flat, wide gold embroidered trim (#D9A738) down the middle and along the hem, big gold buttons, high collar",
    "033": "wide-sleeved hooded robe of dark violet silk (#472254) spread out flat, a few big pale gold stars (#D9A738), thick gold rope belt",
    "034": "bright polished steel breastplate (#9BA5B0) seen from the front with bold fluted ridges fanning up from the waist, gold sunburst (#D9A738) on the chest, armored skirt plates below",
    "036": "tall flat-topped bucket-shaped great helm of pale steel (#9BA5B0) seen from the front, broad gold cross (#D9A738) over the face, dark eye slits, round breathing holes",
    "040": "one wide heavy gold crown (#D9A738) with short thick square castle-tower points, a big keyhole shape in the middle, large red rubies (#9E2A2B), broad riveted steel band at the bottom",
    "024": "empty chainmail hood seen from the front, round face opening with a leather edge, long shoulder cape, chunky iron rings (#636D7A) with orange-brown rust patches (#A95B30)",
    "030": "pair of big round brass goggles (#8F7039), thick toothed gear rims, amber glass lenses (#E59A3C), short leather strap ends",
    "035": "flat oval mask of pale bone (#C8BFA8), slanted dark eye holes, wide carved grin of square teeth, black ash stripes on the cheeks, two short horns",
    "037": "empty pointed hood in bright medium purple cloth with light lavender highlights, deep violet (#472254) creases, black face opening, folded cowl with one silver dagger-shaped pin",
    "038": "short-sleeved chain mail shirt of bright silvery mithril (#DCE2E5), chunky linked rings, silver clasp at the collar",
    "039": "golden cuirass (#D9A738) shaped like a muscled torso, embossed lion head, deep red lining (#9E2A2B), red leather strips at the waist",
    "041": "fat drawstring pouch of dark wet brown leather (#5C3A24), thick cord at the neck, gold coins (#D9A738) poking out, water drips",
    "042": "short loop of big round tarnished silver beads (#9BA5B0) with one large silver sunburst cross",
    "043": "two thick overlapping metal tags, one brass (#8F7039) and one steel (#9BA5B0), crossed-swords emblem, short thick cord loop",
    "044": "squat glass jar with a fat cork stopper (#A8845E), packed with big gold teeth (#D9A738)",
    "045": "round thick brass sundial disc (#8F7039), big triangular fin, chunky hour notches, short ring loop",
    "047": "round pale blue glass lens (#9BA5B0) in a thick gold ring (#D9A738), half out of a leather and brass teardrop case",
    "048": "carved green jade statue (#3B4D2B and #647D3E) of a coiled snake rearing up, open hood, gold eyes, round gold base (#D9A738)",
    "049": "tall goblet of creamy alabaster (#D6C7B2), thick stem with a round knob, gold bands (#D9A738), red gems (#9E2A2B)",
    "051": "folded square letter of cream parchment (#D6C7B2), wide purple ribbon (#472254), huge red wax seal (#9E2A2B) with a crown",
    "052": "mechanical human heart of riveted brass plates (#8F7039) and copper pipes (#A95B30), open window showing a coiled mainspring and gears, wind-up key",
    "061": "five-armed candelabra of pale platinum (#DCE2E5), thick curved arms, five unlit cream candles (#D6C7B2), stepped base, small gold sun",
    "072": "upright lute, pear-shaped body of dark violet-stained wood (#472254), sound hole carved as a screaming ghostly face, pale strings (#C8BFA8), bone pegs, no glow",
    "050": "very tall rolled-up tapestry standing upright, deep red cloth (#9E2A2B) with a broad gold diamond pattern (#D9A738), two thick gold ropes, chunky gold fringe",
    "053": "thick closed holy book, cream leather cover (#D6C7B2), heavy gold corner plates and clasps (#D9A738), large gold sunburst with a blue-grey gem, red ribbon bookmark",
    "054": "large triangular clear crystal prism (#DCE2E5) with big facets, thick gold claw mount (#D9A738) on a round base, broad pale colour bands inside",
    "055": "round gold compass (#D9A738), midnight violet dial (#472254) with a pale eight-pointed star (#DCE2E5), thick red needle (#9E2A2B), crescent moon on top",
    "056": "gold shrine box (#D9A738) shaped like a tiny chapel, arched window showing a pale skull (#C8BFA8) on red velvet (#9E2A2B), bone columns, small gold cross",
    "057": "tall glass bottle lantern in a dark iron cage (#636D7A), ring handle, round iron base, small pale teal flame creature with two dot eyes inside",
    "058": "tall thick closed account book, dark green leather (#3B4D2B), brass corners (#8F7039), gold coin emblem, heavy iron chain with one large padlock",
    "059": "big rough uncut deep red gemstone (#9E2A2B) with large broken facets and pale pink highlights, stuck in dark grey rock",
    "060": "big heavy horizontal gold bar (#D9A738), wide trapezoid with thick beveled edges, large crown emblem stamped in the face",
    "062": "egg-shaped golden orange amber (#E59A3C) with one curled red and gold phoenix feather (#9E2A2B) inside, thick gold base ring",
    "066": "huge thick dull iron finger ring (#636D7A) with a big square lead block carved with a sad frowning face, tarnished gold inner band (#8F7039), no glow",
    "067": "huge thick gold coin (#D9A738) embossed with a crowned king's screaming face, chunky rim, one crack at the edge, no glow",
    "069": "jagged shard of pale silver mirror (#DCE2E5) with a violet tint (#472254), one big staring eye reflected in it, dark rag handle, piece of gold frame, no glow",
    "071": "one long dark iron gauntlet (#636D7A), clawed fingers pointing right, fleshy red tendrils (#9E2A2B), big yellow eye on the back of the hand, bone teeth at the wrist, no glow",
    "073": "wide dark wooden counting frame (#5C3A24) with brass corners, three thick rods with bone skull beads (#C8BFA8) and gold beads (#D9A738), no glow",
    "074": "thick closed book of stitched dark violet leather (#472254) with an angry face pressed into it, black iron spikes, iron band with a skull lock, no glow",
    "075": "huge pitted dark iron ball (#636D7A) with a skull face, very thick chain links to one big open ankle cuff, pale frosty patches, no glow",
    "063": "tall thick pale grey stone idol (#636D7A) of a hunched figure covering its face with both big hands, two broad dark tear streaks (#26222C) running down, simple square stone base, no glow",
    "065": "one short fat wavy dagger pointing straight up, very wide wavy dark steel blade (#636D7A) with a broad deep red stripe (#9E2A2B) down the middle, thick bone handle (#C8BFA8), chunky gold guard (#8F7039) shaped like a fanged mouth, no glow",
    "068": "tall fat hourglass, thick frame made of cream bones (#C8BFA8) with a skull on the top cap, two wide glass bulbs, dark violet sand (#472254) piled in the bottom bulb, no glow",
    "076": "wide low crown woven from very thick dark brown thorny branches (#4E3928), big chunky thorns, a few large deep red drops (#9E2A2B) hanging from the thorns, one dull gold band (#8F7039) around the middle, no glow",
    "077": "fat round glass potion bottle half full of bright red liquid (#9E2A2B), upper half empty pale glass, short neck, big brown cork (#A8845E) pushed in crooked",
    "078": "squat square glass bottle full of golden yellow liquid (#D9A738), one big jagged dark crack across the front, wide leather strap (#7C5D3F) around the neck, wooden stopper",
    "079": "round flattened hip flask of brown leather (#7C5D3F) with a big black bat shape on the front, thick iron neck (#636D7A) and cap, one fat drip of pale yellow grease (#D6C7B2) running from the cap",
    "080": "round fat bomb made from a swollen olive green fungus ball (#3B4D2B) with big pale spots (#C8BFA8), two thick crossed leather bands (#7C5D3F), short thick rope fuse on top, no smoke",
    "081": "short wide triangular glass flask full of bright yellow-green acid (#8A9A3C), a few big bubbles, thick lead stopper (#636D7A), one large iron padlock shape stamped on a round metal tag on the front",
    "082": "one big upright egg, cream white shell (#F3EAD6), wide band of dark grey iron (#636D7A) around the middle with a big gold star (#D9A738) on it, short thick rope fuse on top",
    "083": "fat warty pear-shaped gourd in mustard yellow (#D9A738) and moss green (#3B4D2B) patches, thick curled brown stem, rag stuffed in a hole in the side with one green slime drip",
    "084": "stout glass phial of very pale blue-white water (#DCE2E5), big solid gold cross (#D9A738) on the front, gold base and round gold cap, white cloth ribbon around the neck",
    "085": "teardrop-shaped glass bottle filled with near-black violet liquid (#472254) with one lighter lavender swirl, thick silver collar (#DCE2E5) and a big silver crescent moon stopper on top",
    "087": "three thick flat strips of dark red-brown dried meat (#7C5D3F, #9E2A2B) standing side by side, tied together around the middle with one wide cream cloth band (#D6C7B2), one curled pink rat tail poking out",
    "088": "one plump cave mushroom with a huge round teal cap (#3E7A78) with big cream spots (#F3EAD6), short fat cream stalk, two smaller mushrooms at its foot",
    "089": "short fat red paper firecracker tube (#9E2A2B) standing upright with two wide gold bands (#D9A738), a chunk of dark grey flint (#636D7A) strapped to the front, short thick rope fuse on top",
    "093": "wide horizontal rack of roasted ribs, thick glossy brown meat (#7C5D3F) with warm orange highlights (#E59A3C), five fat cream bone ends (#F3EAD6) sticking up along the top",
    "094": "big rounded iron warrior helmet (#636D7A) with a wide nose guard and dark eye holes, brass rim (#8F7039), two huge thick curved cream horns (#C8BFA8) rising from the sides, empty, no face",
    "070": "tall wide heavy gold goblet (#D9A738), fat bowl with a wide open toothy mouth carved into the front, thick short stem, wide round foot, three big deep red gems (#9E2A2B), no glow",
    "086": "fat pear-shaped animal bladder bag of shiny black tar (#26222C) with brown leather patches (#4E3928), neck tied shut with thick cream rope (#C8BFA8), two fat black drips running down the side",
    "090": "short fat tin tube (#636D7A) lying diagonally, crimped flat at one end, thick curl of cream yellow wax (#D6C7B2) squeezed out of the open end, wide brown paper band (#7C5D3F) around the middle",
    "091": "round chewy ball of leafy green moss (#647D3E) with darker green (#3B4D2B) tufts, two big bite marks, wrapped around the middle with one wide cream cloth strip (#D6C7B2)",
    "092": "round fat ornate glass bottle of bright teal liquid (#3E7A78), two big gold wings (#D9A738) on the sides, gold crown-shaped stopper, wide gold collar",
    "095": "one thick round coin-like token carved from cream bone (#C8BFA8), simple skull carved in the middle, five short deep tally notches cut around the rim, small hole at the top with a short red cord (#9E2A2B)",
    "096": "short wide round clay jar (#A8845E) with an open top full of thick glossy cream paste (#F3EAD6) heaped in a swirl, wide dark brown band (#4E3928), a cream bone sticking out of the paste",
    "097": "small plump brown leather drawstring pouch (#7C5D3F) open at the top, overflowing with four big chunky brass gear wheels (#8F7039, #D9A738)",
    "098": "fat wooden thread spool (#A8845E) standing upright with wide round ends, wound very thick with shiny pale steel wire (#9BA5B0), one thick loose loop of wire curling off the side",
    "103": "wide thick folded grey cloth sack lining (#9BA5B0), quilted in big square pads, dark grey bound edges (#636D7A), top corner folded over to show an orange lining (#A95B30), two big brass buckles (#8F7039)",
    "107": "short heavy cudgel standing upright, very fat rounded head of dark brown stitched leather (#4E3928), dull grey lead lump (#636D7A) showing at the top through a split, thick wrapped handle (#7C5D3F), big leather wrist loop at the bottom",
    "108": "tall fat glass jar full of thick amber slime (#C97A2B) with a few big bubbles, heavy iron lid (#636D7A) held by two thick iron straps, big red wax seal (#9E2A2B) on the front, no glow",
    "099": "one long heavy iron crowbar (#636D7A), very thick shaft, big curved forked claw at the top, flat wedge at the bottom, wide wrapped brown leather grip (#7C5D3F) in the middle, orange rust patches (#A95B30)",
    "100": "rolled out small brown leather kit (#7C5D3F) with one very large thick curved bone needle (#F3EAD6) stuck through it and a fat round ball of pale sinew cord (#C8BFA8) beside it",
    "101": "one short knife held diagonally, very wide hooked steel blade (#9BA5B0) curving back like a claw, chunky dark wooden handle (#4E3928) with two brass rivets (#8F7039)",
    "102": "one short thick stub of pale teal-green chalk (#DCE2E5, #3E7A78) held diagonally, worn slanted tip, lower half wrapped in brown paper (#7C5D3F), two small chalk crumbs, no glow",
    "104": "one big long curled strip of dark red dried meat (#9E2A2B) shaped like a giant tongue with a split tip, thick salt crystals, tied at the base with cream string (#C8BFA8)",
    "105": "fat folded bundle of silky white cloth (#F3EAD6) with pale grey folds (#9BA5B0), a big simple spider shape in black on the front, tied with one wide violet ribbon (#472254)",
    "106": "squat round glass jar of murky violet liquid (#472254) with a simple cream straw doll (#D6C7B2) with button eyes floating inside, big brown cork (#A8845E), wide red cloth band (#9E2A2B) around the neck, no glow",
}
SOLID = {"003", "008", "010", "013", "014", "016", "017", "018", "020", "022", "026", "027", "028", "031", "032", "033", "034", "036", "040", "024", "035", "037", "038", "039", "041", "044", "047", "048", "049", "051", "050", "053", "054", "056", "058", "059", "060", "062", "067", "069", "073", "074", "063", "065", "077", "078", "079", "080", "081", "082", "083", "084", "085", "087", "088", "089", "093", "094", "070", "086", "090", "091", "092", "096", "097", "103", "108", "095", "100", "101", "102", "104", "105", "106", "099"}  # no see-through holes, so never cut any inside these
PALETTE = """16141A 26222C 1D222B 3A424E 636D7A F3EAD6 4E3928 7C5D3F A8845E E59A3C
D9A738 8F7039 5A4640 9BA5B0 3B4D2B 647D3E 6E3820 A95B30 5C3A24 472254 9D4EDD 58B847
C97A2B 9E2A2B 2F5241 264653 A45A3F C8BFA8 DCE2E5 D6C7B2""".split()

def items():
    local = ROOT / "items.json"  # a copy is only needed outside the game repo
    path = local if local.exists() else ROOT.parents[1] / "data" / "items" / "items.json"
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    return {i["id"]: i for i in data}

def file_name(item):
    """The art bible's name, such as 001__rusted-squires-shortsword@1x.png."""
    slug = re.sub(r"[^a-z0-9]+", "-", re.sub("['\u2019]", "", item["name"].lower())).strip("-")
    return f"{item['id']}__{slug}@1x.png"

def prompt(item, details):
    w, h = item["footprint"]["width"], item["footprint"]["height"]
    return (
        f"Single 2D dark-fantasy RPG inventory icon of {item['displayId']} {item['name']}, {details}, "
        f"authored strictly upright at canonical rotation 0 filling a {w}x{h} grid proportion "
        f"(width {CELL*w}px to height {CELL*h}px aspect ratio) with a clean inner margin so no pixels clip "
        "the border, centered silhouette, 2px charcoal ink outline (#16141A, no pure black #000000 or pure "
        "white #FFFFFF), top-left warm torchlight (#E59A3C), painterly PBR material texture matching the "
        "icons in the attached reference image, no frame box, no text. "
        "Background: one completely flat solid color, #3A424E, with no gradient, no shadow on the "
        "background and no checkerboard. Show only this one item, not the burlap sack or other icons.\n"
    )

def lab(rgb):
    c = [v / 255 for v in rgb]
    c = [v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c]
    x = (0.4124564*c[0] + 0.3575761*c[1] + 0.1804375*c[2]) / 0.95047
    y = 0.2126729*c[0] + 0.7151522*c[1] + 0.0721750*c[2]
    z = (0.0193339*c[0] + 0.1191920*c[1] + 0.9503041*c[2]) / 1.08883
    f = lambda t: t ** (1/3) if t > 0.008856 else 7.787*t + 16/116
    x, y, z = f(x), f(y), f(z)
    return 116*y - 16, 500*(x - y), 200*(y - z)

def de2000(p, q):
    (L1, a1, b1), (L2, a2, b2) = p, q
    cm = (math.hypot(a1, b1) + math.hypot(a2, b2)) / 2
    g = 0.5 * (1 - math.sqrt(cm**7 / (cm**7 + 25**7)))
    a1, a2 = a1*(1+g), a2*(1+g)
    C1, C2 = math.hypot(a1, b1), math.hypot(a2, b2)
    h1 = math.degrees(math.atan2(b1, a1)) % 360
    h2 = math.degrees(math.atan2(b2, a2)) % 360
    dh = 0 if C1*C2 == 0 else (h2 - h1 + 180) % 360 - 180
    dL, dC = L2 - L1, C2 - C1
    dH = 2 * math.sqrt(C1*C2) * math.sin(math.radians(dh / 2))
    Lm, Cm = (L1+L2)/2, (C1+C2)/2
    hm = (h1 + dh/2) % 360 if C1*C2 else h1 + h2
    r = math.radians
    T = 1 - .17*math.cos(r(hm-30)) + .24*math.cos(r(2*hm)) + .32*math.cos(r(3*hm+6)) - .2*math.cos(r(4*hm-63))
    SL = 1 + .015*(Lm-50)**2 / math.sqrt(20 + (Lm-50)**2)
    SC, SH = 1 + .045*Cm, 1 + .015*Cm*T
    RT = -2*math.sqrt(Cm**7/(Cm**7+25**7)) * math.sin(r(60*math.exp(-((hm-275)/25)**2)))
    return math.sqrt((dL/SL)**2 + (dC/SC)**2 + (dH/SH)**2 + RT*(dC/SC)*(dH/SH))

SWATCHES = [tuple(bytes.fromhex(h)) for h in PALETTE]
SWATCH_LABS = [lab(c) for c in SWATCHES]
_cache = {}
def nearest(rgb):
    if rgb not in _cache:
        p = lab(rgb)
        _cache[rgb] = min((de2000(p, q), s) for q, s in zip(SWATCH_LABS, SWATCHES))
    return _cache[rgb]

def cut_out(img, holes_too=True):
    """Keep real transparency; otherwise remove the flat backdrop inward from the edges."""
    img = img.convert("RGBA")
    if img.getchannel("A").getextrema()[0] < 16:
        return img
    rgb = img.convert("RGB")
    w, h = rgb.size
    marker = (255, 0, 255)
    work = rgb.copy()
    edge = [(x, y) for x in range(0, w, 8) for y in (0, h-1)] + [(x, y) for y in range(0, h, 8) for x in (0, w-1)]
    for xy in edge:
        if work.getpixel(xy) != marker:
            ImageDraw.floodfill(work, xy, marker, thresh=40)
    diff = ImageChops.difference(work, Image.new("RGB", work.size, marker)).split()
    alpha = ImageChops.lighter(ImageChops.lighter(*diff[:2]), diff[2]).point(lambda v: 255 if v else 0)
    # Holes, such as the middle of a ring, are not reachable from the edges.
    corners = [rgb.getpixel(p) for p in ((2, 2), (w-3, 2), (2, h-3), (w-3, h-3))]
    bg = tuple(sorted(c[i] for c in corners)[1] for i in range(3))
    d = ImageChops.difference(rgb, Image.new("RGB", rgb.size, bg)).split()
    near = ImageChops.lighter(ImageChops.lighter(*d[:2]), d[2]).point(lambda v: 255 if v <= 14 else 0)
    holes = near.filter(ImageFilter.MinFilter(9)).filter(ImageFilter.MaxFilter(11))
    if holes_too:
        alpha = ImageChops.darker(alpha, ImageChops.invert(holes))
    img.putalpha(alpha.filter(ImageFilter.MinFilter(3)))
    return img

def finish(img, w, h, holes_too=True):
    img = cut_out(img, holes_too)
    box = img.getchannel("A").point(lambda v: 255 if v >= 128 else 0).getbbox()
    if not box or box == (0, 0) + img.size:
        raise ValueError("could not separate the item from its background")
    img = img.crop(box)
    W, H = CELL*w, CELL*h
    pad = MARGIN + OUTLINE
    scale = min((W - 2*pad) / img.width, (H - 2*pad) / img.height)
    size = max(1, round(img.width*scale)), max(1, round(img.height*scale))
    small = img.convert("RGBa").resize(size, Image.Resampling.LANCZOS).convert("RGBA")
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    out.paste(small, ((W - size[0])//2, (H - size[1])//2))
    solid = out.getchannel("A").point(lambda v: 255 if v >= 128 else 0)
    px, drift = out.load(), []
    for y in range(H):
        for x in range(W):
            if solid.getpixel((x, y)):
                d, c = nearest(px[x, y][:3])
                drift.append(d)
                px[x, y] = c + (255,)
    ring = solid.filter(ImageFilter.MaxFilter(2*OUTLINE + 1))
    result = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    result.paste(INK + (255,), (0, 0), ring)
    result.paste(out, (0, 0), solid)
    drift.sort()
    return result, drift[int(len(drift)*0.95)]

def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else ""
    known = items()
    for folder in ("prompts", "finished"):
        (ROOT / folder).mkdir(exist_ok=True)
    if cmd == "prompts":
        for i, details in DETAILS.items():
            (ROOT / "prompts" / f"{i}.txt").write_text(prompt(known[i], details), encoding="utf-8")
            print("wrote", f"prompts/{i}.txt")
    elif cmd == "finish":
        done = []
        for f in sorted((ROOT / "raw").iterdir()):
            if f.suffix.lower() not in (".png", ".jpg", ".jpeg", ".webp"):
                continue
            if f.stem not in known:
                print(f"skipped {f.name}: name it after the item number, such as 001.png")
                continue
            fp = known[f.stem]["footprint"]
            try:
                icon, p95 = finish(Image.open(f), fp["width"], fp["height"], f.stem not in SOLID)
            except ValueError as e:
                print(f"{f.name}: {e}")
                continue
            icon.save(ROOT / "finished" / file_name(known[f.stem]))
            print(f"{f.stem} {known[f.stem]['name']}: {icon.width}x{icon.height}, raw colour drift p95 {p95:.1f} (STRICT limit 6.0)")
            done.append(icon)
        if done:
            ref = Image.open(ROOT / "reference" / "rosetta_02b_icons_crop.png").convert("RGBA")
            ref = ref.resize((round(ref.width*576/ref.height), 576))
            sheet = Image.new("RGBA", (ref.width + sum(i.width*4 + 24 for i in done) + 24, 576), (0x7C, 0x5D, 0x3F, 255))
            sheet.paste(ref, (0, 0))
            x = ref.width + 24
            for i in done:
                big = i.resize((i.width*4, i.height*4), Image.Resampling.NEAREST)
                sheet.alpha_composite(big, (x, (576 - big.height)//2))
                x += big.width + 24
            sheet.save(ROOT / "finished" / "compare.png")
            print("wrote finished/compare.png")
        else:
            print("no usable pictures in raw/")
    else:
        print(__doc__)

if __name__ == "__main__":
    main()
