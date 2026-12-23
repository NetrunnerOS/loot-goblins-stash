# Perk Review Notes

| ID | Name | Tree | Tier | Parsed effects | GDD text |
|---|---|---|---|---|---|
| 1 | Shadow-Step & Quick-Strap | SNEAK | CORE | MOVE_SPEED_MULT, STRIP_TIME_MULT | Crouch-Creep move speed +20%; corpse-strip duration −25%. |
| 2 | Velvet Fingers | SNEAK | T1 | SPECIAL | Can pickpocket/reverse-pickpocket 1 belt item on heroes in CAMP_RECOVERY or COMBAT_ENGAGED if D < 50. |
| 3 | Gutter Silhouette | SNEAK | T1 | VISION_DETECTION_MULT | Stationary crouch inside dim tiles reduces hero vision detection rate by 65%. |
| 4 | Cutpurse Reflex | SNEAK | T2 | TEAR_CONDITION_FLOOR | Using Cut-Strap looting no longer degrades item condition below Battle-Worn (0.75×). |
| 5 | Snuff-Dart | SNEAK | T2 | SPECIAL | Throw pebbles to extinguish torches up to 7 m away (12 s cooldown). |
| 6 | Ghost of the Vault | SNEAK | T3 | SPECIAL | Stepping on pressure plates, webs, or alarm runes while L ≤ 0.60 delays trigger by 1.8 s. |
| 7 | Iron-Back & Seam-Reinforce | HOARDER | CORE | SET_SAFE_LOAD, SET_SACK_GRID | Safe Load W_max = 38 kg, 7×6 sack grid, immune to hit-stagger while L > 1.0. |
| 8 | Pack-Rat Geometry | HOARDER | T1 | SPECIAL | 0 (Pad) cloth items also reduce the effective weight of adjacent metal items by 10%. |
| 9 | Double-Stitched Gussets | HOARDER | T1 | SET_MAX_SACK_DURABILITY, SHIFT_TEAR_THRESHOLD | Max Sack Durability increased to 1.50; Seam-Tear threshold shifts from L = 1.35 to L = 1.50. |
| 10 | Shoulder Charge | HOARDER | T2 | SPECIAL | When L ≥ 1.0, sprinting for 1.5 s lets you bowl over a single non-Vanguard hero, knocking loose 1 carried trinket (25 s CD). |
| 11 | Cheek-Pouch Expansion | HOARDER | T2 | SECRET_POCKET_GRID | Expands untaxed, death-insured Secret Pocket from 2×1 to 2×2. |
| 12 | Greed Momentum | HOARDER | T3 | SPECIAL | Gain +1.5% movement speed per 100 GP of net loot value currently in your sack (caps at +22.5%). |
| 13 | Brew-Tinker | ALCHEMIST | CORE | REAGENT_SLOTS | 6 dedicated 1×1 Zero-Clink reagent slots; craft smoke, grease, or acid mid-run from broken potions/scrap. |
| 14 | Fume Hood Lungs | ALCHEMIST | T1 | SPECIAL | Immune to Floor 3 cursed mist, poison darts, Crucible Ooze fumes, and your own Stench-Gourds. |
| 15 | Volatile Recycling | ALCHEMIST | T1 | SPECIAL | Shattered glass items (0.45×) can be crushed into Caltrop Dust (slows pursuing heroes by 40% for 5 s). |
| 16 | Potent Bribe-Stew | ALCHEMIST | T2 | SPECIAL | Cooking meat rations with cave-shrooms doubles Orc & Vespera feeding/guard timers (40 s → 80 s). |
| 17 | Acidic Salvage | ALCHEMIST | T2 | SPECIAL | Dissolving locks with acid leaves 0 m noise and yields 1 Brass Sprocket scrap. |
| 18 | Chain-Reaction Saboteur | ALCHEMIST | T3 | SPECIAL | Environmental oil, steam vents, and poison clouds triggered by your flasks deal +75% morale damage to hero squads. |
| 19 | Lever-Master | PRY_RAT | CORE | SPECIAL | Opens bolted shortcuts, Custodian panels & Tier 1–2 chests without lockpicks or Pry-Bar wear; +25% stamina regen. |
| 20 | Vent-Gremlin | PRY_RAT | T1 | SPECIAL | Move +35% faster inside 1-tile goblin crawlspaces and peek out of grates with 360° camera preview. |
| 21 | Trap Hijacker | PRY_RAT | T2 | SPECIAL | Disarming Floor 2–4 pressure traps converts them to target heroes only and refunds 1 Piano-Wire Spool. |
| 22 | Dumbwaiter Overdrive | PRY_RAT | T3 | SPECIAL | Calling an extraction dumbwaiter takes 3 s instead of 8 s and muffles the pulley bell by 70%. |
| 23 | Vulture’s Nose | UNIVERSAL | T1 | SPECIAL | Fresh hero corpses and spider cocoons within 18 m emit a scent trail color-coded by highest item tier carried. |
| 24 | Barnaby’s Best Chum | UNIVERSAL | T1 | SPECIAL | Barnaby reveals 1 extra shop slot and offers +15% higher trade credit on Cursed items. |
| 25 | Play Possum | UNIVERSAL | T2 | SPECIAL | Collapse motionless as a "dead goblin" (45 s CD). Heroes under D = 100 step past you unless a Rogue inspects closely. |
| 26 | Syndicate Tax-Dodger | UNIVERSAL | T2 | TAX_RATE_SET | Base extraction Syndicate Tax reduced from 15% to 9%. |
| 27 | Curse Callous | UNIVERSAL | T2 | SPECIAL | Halves the tick rate and HP damage of all Category D Cursed items inside your sack. |
| 28 | Blood in the Water | UNIVERSAL | T3 | SPECIAL | Whenever an adventurer dies within 15 m of you, gain 5 s of silent sprint and +50% strip speed. |
| 29 | Iron Discipline & Skull-Cracker | HOBGOBLIN | CORE | SET_SAFE_LOAD | 165 HP, W_max = 32 kg, Combat Hand Slot to parry strikes (3.5 s stagger) & KO lone heroes (18 s); auto-IDs magic tiers. Cannot enter 1-tile vents; +1.5 m footstep noise & +35% vis profile. |
| 30 | Quartermaster’s Eye | HOBGOBLIN | T1 | BRIBE_COST_MULT | Appraises exact item affixes in-sack over 2.0 s without a Loupe and cuts Orc, Skeleton & Trapsmith bribe costs by 35%. |
| 31 | Breach & Buckle | HOBGOBLIN | T1 | SPECIAL | Shoulder-barge locked wooden doors & cracked masonry with 0 tools; heroes hit by a bashed door fall prone and drop off-hand gear. |
| 32 | Tactical Disarm | HOBGOBLIN | T2 | SPECIAL | Perfect-parrying a melee attack during GOBLIN_HUNT rips the attacker’s weapon or shield straight into your sack and deals 25% Squad Morale damage. |
| 33 | Syndicate Officer’s Voice | HOBGOBLIN | T3 | SPECIAL | Blow a command horn (40 s CD) rallying all Denizens within 18 m (Orcs, Skeletons, Tax-Custodians) to attack pursuing heroes for 20 s free of charge. |
