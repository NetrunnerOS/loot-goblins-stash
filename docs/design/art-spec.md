# Loot Goblin's Stash (v2.0 / Plan Revision R1) — Copy-Paste Art Bible Spec

Use this file directly with a coding/build agent (e.g., OpenCode) or art-pipeline runner when you need the exact prompts, palette JSON, routing rules, and R1 constraints in plain text.

## 1. Rosetta Stone Reference Routing

- **Sheet 1 (`rosetta_01_actors.jpg`)**: Characters, scale ratio, and creature materials (Sneak Goblin, Hobgoblin Enforcer, Barnaby the Friendly Mimic). Attach for goblin variants, denizens, and hero sprites (`char.*`).
- **Sheet 2 (`rosetta_02_world_ui.jpg`)**: 2.5D isometric corner (Floor 1 mossy stone, crawl-vent, Floor 2 gears, torch) and burlap Tetris grid UI with sample icons. Attach for UI, icons, and floor/wall tilesets (`ui.*`, `item.icon.*`, `env.*`).
  - Optional crops to reduce reference confusion:
    - `rosetta_02a_tiles_crop.png` (left half) for `env.*`
    - `rosetta_02b_icons_crop.png` (right half) for `ui.*` and `item.icon.*`

### Canvas & Pivot Targets (@1x)

| Build Turn | Asset Scope | Reference | Canvas & Pivot (@1x) | Profile | Logical Key |
| :--- | :--- | :--- | :--- | :--- | :--- |
| M2.2a | Burlap Sack 9-slice, Secret Pocket, HUD frames | Sheet 2 (Right crop) | Multiples of 4 px; `[0.0, 0.0]` | `STRICT` | `ui.sack.*` |
| M2.2b | 108 Loot & Consumable Icons (`#001`–`#108`) | Sheet 2 (Right crop) | `48w x 48h` px; `[0.5, 0.5]` | `STRICT` | `item.icon.NNN` |
| M2.3a / b | Floor 1 & Floor 2 Isometric Tiles & Props | Sheet 2 (Left crop) | `64 x 32` diamond; `[0.5, 0.5]` (floors), `[0.5, 1.0]` (upright) | `PAINTERLY` | `env.f1.*` / `env.f2.*` |
| M2.3c | Sneak Goblin Animations | Sheet 1 (Left figure) | `96 x 96` px; `[0.5, 0.90]` | `STANDARD` | `char.goblin.sneak.*` |
| M2.8 | 10 Denizens, F3/F4 Tiles & Hobgoblin Anims | Sheet 1 + Sheet 2 | `96x96` or `128x128` px; `[0.5, 0.90]` | `STANDARD` | `char.denizen.*`, `char.goblin.hobgoblin.*` |

## 2. Master Color Palette (`manifests/art/palette.json`)

```json
{
  "version": 1,
  "colorMetric": "CIEDE2000",
  "bannedHex": ["#000000", "#FFFFFF"],
  "inkSwatchId": "ink_primary",
  "profiles": {
    "STRICT": { "p95MaxDeltaE": 6.0, "hardMaxDeltaE": 10.0, "maxOutlierPct": 0.02, "outlinePx": [1, 3] },
    "STANDARD": { "p95MaxDeltaE": 10.0, "hardMaxDeltaE": 16.0, "maxOutlierPct": 0.02, "outlinePx": [1, 3] },
    "PAINTERLY": { "p95MaxDeltaE": 14.0, "hardMaxDeltaE": 22.0, "maxOutlierPct": 0.02, "outlinePx": [2, 4] }
  },
  "swatches": {
    "ink_primary": "#16141A",
    "ink_secondary": "#26222C",
    "slate_shadow_deep": "#1D222B",
    "slate_stone_mid": "#3A424E",
    "slate_stone_light": "#636D7A",
    "highlight_ivory": "#F3EAD6",
    "burlap_dark": "#4E3928",
    "burlap_mid": "#7C5D3F",
    "burlap_highlight": "#A8845E",
    "torch_amber": "#E59A3C",
    "hoard_gold": "#D9A738",
    "tarnished_brass": "#8F7039",
    "rusted_iron": "#5A4640",
    "steel_highlight": "#9BA5B0",
    "goblin_olive_dark": "#3B4D2B",
    "goblin_olive_mid": "#647D3E",
    "hobgoblin_ochre_dark": "#6E3820",
    "hobgoblin_ochre_mid": "#A95B30",
    "mimic_oak": "#5C3A24",
    "curse_violet_dark": "#472254",
    "curse_violet_glow": "#9D4EDD",
    "alchemy_acid_green": "#58B847",
    "alkahest_amber": "#C97A2B",
    "royal_crimson": "#9E2A2B",
    "f1_cistern_moss": "#2F5241",
    "f1_canal_teal": "#264653",
    "f2_steam_copper": "#A45A3F",
    "f3_ossuary_bone": "#C8BFA8",
    "f3_spider_silk": "#DCE2E5",
    "f4_vault_marble": "#D6C7B2"
  }
}
```

## 3. Master AI Art Prompt Suite (R1-Aligned)

Note: Strip `--ar 16:9` flags when calling APIs that take aspect ratio and transparency as structured parameters.

### 3.1 Master Style Anchor (Global Suffix)

```text
2.5D top-down isometric dark-fantasy RPG art style, stylized painterly hand-crafted PBR textures, heavy charcoal ink-wash shadow contours (#16141A, no pure black #000000 or pure white #FFFFFF) inspired by Darkest Dungeon and Hades isometric staging with Overlord mischievous dark-comedy charm, dramatic top-left warm-candlelight (#E59A3C) vs cool-damp-stone (#1D222B) chiaroscuro, rich tactile materials (frayed burlap, tarnished brass, wet cobblestone, gleaming gold coins), crisp readable game-ready silhouettes, no modern elements, no text or watermarks, clean composition
```

### 3.2 Key Art / Steam Capsule Cover

```text
Wide dramatic dark-fantasy game cover illustration for "Loot Goblin's Stash". In the foreground shadows of a ruined Gothic dungeon archway, a wiry, grinning olive-green Sneak Goblin (#647D3E) and a broad-shouldered, battle-scarred burnt-ochre Hobgoblin Enforcer (#A95B30) carrying a dented oak buckler and sap-cudgel haul an absurdly overstuffed, seam-straining burlap sack (#7C5D3F) spilling glowing golden chalices (#D9A738), ruby-hilted swords, and a clattering cursed skull charm (#9D4EDD). Through the torchlit doorway behind them, an oblivious heroic Paladin and Mage are locked in battle against a moss-covered skeleton crew. A friendly wooden treasure-chest Mimic (Barnaby) peeks affectionately from a side alcove with warm amber dog-like eyes and a stitched tongue curled around a purple cursed dagger. Painterly gouache and heavy charcoal ink grit (#16141A), warm rim-lighting (#E59A3C), comedic heist tension, AAA indie key art, 16:9 widescreen
```

### 3.3 Playable Goblin Roster — 5-Variant Scale Lineup

```text
Game character concept lineup on transparent background showing 5 distinct playable goblin variants in 2.5D isometric scale: (1) SNEAK GOBLIN small, wiry olive-green (#647D3E) crouch-runner in hooded patchwork wool cloak, silent soft-sole wraps, strap-cutting hook knife; (2) HOARDER GOBLIN stocky, barrel-chested olive-green hauler bent under an enormous double-stitched burlap backpack (#7C5D3F) reinforced with iron rivets and bulging armor plates; (3) ALCHEMIST GOBLIN wild-eyed soot-stained tinkerer wearing brass fume-goggles (#8F7039) and bandoliers of glowing green acid vials (#58B847) and spore-smoke gourds; (4) PRY-RAT GOBLIN lean tunnel-crawler dusted in phosphor chalk, carrying an oversized iron crowbar (#5A4640) and coiled piano-wire; (5) HOBGOBLIN ENFORCER - raid-unlocked veteran, 1.5x taller and broader than the tunnel goblins, burnt-ochre skin (#A95B30), braided iron-ring beard, scarred jaw, salvaged vanguard pauldrons (#9BA5B0), heavy nailed boots, tactical leather harness rig, holding a lead-core sap-cudgel and splintered oaken parry-buckler (#5C3A24). Charcoal ink outlines (#16141A), top-left warm torchlight (#E59A3C), no text
```

### 3.4 Expanded Dungeon Denizens (Single-Subject Template)

```text
2.5D isometric dark-fantasy creature sprite on transparent background of [PICK ONE DENIZEN BELOW], matching the exact painterly PBR brush texture, 2px charcoal ink contour (#16141A), and top-left warm torchlight (#E59A3C) of the reference image, feet anchored near bottom-center, no ground plinth, no text:
- BARNABY THE FRIENDLY MIMIC: battered iron-bound oak chest (#5C3A24) ajar with friendly golden eyes, stitched tongue chewing a glowing purple cursed blade (#9D4EDD).
- CRUCIBLE OOZE: translucent amber alkahest slime (#C97A2B) with a gleaming refurbished steel knight breastplate (#9BA5B0) and ruby staff visibly suspended inside its glowing core.
- WEEPING HEX-WEAVER: gaunt blindfolded cursed spellcaster chained in iron penance-shackles (#5A4640) to a candlelit bone lectern (#C8BFA8), bottling purple sin-mist (#9D4EDD) into effigy vials.
- SKITTER-QUEEN VESPERA: colossal dark brood spider poised over taut white web strands (#DCE2E5) with a dangling silk-wrapped adventurer cocoon.
- CLOCKWORK TAX-CUSTODIAN: towering tarnished-brass (#8F7039) and cracked-porcelain (#D6C7B2) law automaton projecting an amber scanner beam from its chest lens.
- GRISTLE-BEAK CARRION ROOKS: scruffy three-eyed dungeon corvids perched on a broken chandelier nest clutching stolen gold teeth (#D9A738) and ruby rings (#9E2A2B).
- SUMP-WARDEN MURK: colossal mossy blind cave-toad (#2F5241) half-submerged with bioluminescent whisker lures and an inflated dry throat-sac holding dry spellbooks.
```

### 3.5 Isometric Dungeon Tiles & 3-Zone Stash Raid Diorama

Modular tile template:

```text
Seamless 2.5D top-down isometric game tile / prop of [BIOME TILE OR PROP, e.g., "Floor 1 Sunken Cistern mossy wet cobblestone floor diamond" or "1-tile rusted iron goblin crawl-vent wall grate"], strict 2:1 isometric diamond projection matching the reference diorama, top-left warm torchlight (#E59A3C) and cool slate shadows (#1D222B), charcoal ink edge contours (#16141A), transparent background, crisp tile-boundary readability, no perspective distortion, no text
```

3-zone Stash Raid reference diorama:

```text
Cutaway 2.5D isometric diorama of a goblin's underground 3-zone treasure burrow during a Reclaim Squad raid: Zone 1 narrow mud-chute killbox dripping amber Crucible Ooze (#C97A2B) and flaming bat-grease onto armored human breachers; Zone 2 theatrical "False Vault" lit around gilded decoy chests (#D9A738) rigged to a ceiling stone counterweight while tamed Carrion Rooks dive from a chandelier; Zone 3 hidden "True Hoard" sanctum packed with reinforced iron lockboxes and platinum candelabras, bordered by narrow perimeter murder-hole wall tunnels where a goblin pulls rope winches and a Hobgoblin guards the inner gate, 16:9
```

### 3.6 Burlap Sack 9-Slice UI & Single-Item Icon Batch Template (R1 Rotation-0)

9-slice panel:

```text
Top-down flat 2D fantasy RPG inventory panel texture made of coarse woven hemp burlap (#7C5D3F, dark recesses #4E3928, frayed fiber highlights #A8845E) with sturdy double-stitched border seams and subtle inner grid cell stitching, charcoal ink outline (#16141A), top-left warm candlelight (#E59A3C), transparent outer background, symmetrical rectangular edges suitable for 9-slice UI scaling, no items inside, no text
```

Single-item icon template (canonical rotation 0, `48w x 48h` @1x, pivot `[0.5, 0.5]`, `#017` restricted to `[0, 180]`):

```text
Single 2D dark-fantasy RPG inventory icon of [ITEM NAME & MATERIAL DETAILS, e.g., "#017 Gilded Ceremonial Joust-Lance, tall vertical fluted steel and tarnished gold lance"], authored strictly upright at canonical rotation 0 filling a [W]x[H] grid proportion (width [48*W] px to height [48*H] px aspect ratio) with a clean inner margin so no pixels clip the border, centered silhouette, 2px charcoal ink outline (#16141A, no pure black #000000 or pure white #FFFFFF), top-left warm torchlight (#E59A3C), native transparent PNG background, painterly PBR material texture matching reference icons, no frame box, no text
```

## 4. Pipeline & Validation Notes for Your Agent

1. Stage raw exports untouched under `game/assets/source/<batch>/` using `<domain>/<class>/<id>__<slug>@<scale>x.png`.
2. In `DEV` (`M2.2`–`M2.3`), run `tools/art-validate --fix --profile DEV --batch <batch>` to output normalized PNGs to `game/assets/runtime/<batch>/` (quantize + 2 px `#16141A` rim ink; record `sourceSha256` and `quantizedFrom`).
3. Pack deterministic atlases (`<= 2048x2048`, power-of-two, `4 px` gutter, `2 px` bleed; keep 9-slices and animations untrimmed), merge into `manifests/art/art_manifest.json`, and enforce hard CIEDE2000 gates at `SWAP_FINAL`.