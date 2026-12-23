namespace LGS.Core.Tests;

internal static class TestData
{
    public const string Item = """
        {
          "id": "034",
          "displayId": "#034",
          "name": "Paladin's Fluted Breastplate",
          "category": "B",
          "tier": "T3",
          "footprint": { "width": 2, "height": 3 },
          "rotatable": true,
          "weightKg": 7.5,
          "baseGP": 280,
          "clink": 5,
          "tags": [],
          "condition": { "default": "INTACT", "shattered": 0.45, "battleWorn": 0.75, "intact": 1.00, "masterwork": 1.35 },
          "stripSeconds": 4.5,
          "artKey": "item.icon.034"
        }
        """;

    public const string BribeItem = """
        {
          "id": "093",
          "displayId": "#093",
          "name": "Roasted Boar Ribs",
          "category": "F",
          "tier": "UTIL",
          "footprint": { "width": 2, "height": 1 },
          "weightKg": 1.2,
          "baseGP": 25,
          "clink": 0,
          "tags": ["PAD"],
          "condition": { "default": "INTACT", "shattered": 0.45, "battleWorn": 0.75, "intact": 1.00, "masterwork": 1.35 },
          "artKey": "item.icon.093"
        }
        """;

    public const string Perk = """
        {
          "id": 9,
          "name": "Double-Stitched Gussets",
          "tree": "HOARDER",
          "tier": "T1",
          "effects": [{ "kind": "SHIFT_TEAR_THRESHOLD", "toL": 1.50 }],
          "unlock": { "kind": "XP" }
        }
        """;

    public const string HobgoblinInnatePerk = """
        {
          "id": 29,
          "name": "Iron Discipline & Skull-Cracker",
          "tree": "HOBGOBLIN",
          "tier": "CORE",
          "effects": [{ "kind": "SET_SAFE_LOAD", "kg": 32 }],
          "unlock": { "kind": "INNATE" }
        }
        """;

    public const string Denizen = """
        {
          "id": "SKITTER_QUEEN_VESPERA",
          "displayName": "Skitter-Queen Vespera",
          "role": "SPECIALIST_MONSTER",
          "habitats": ["F1_SUNKEN_CISTERN", "F2_CLOCKWORK_RELIQUARY", "F3_ASHFALL_OSSUARY"],
          "roomArchetypes": ["SILK_VAULT_CAVERN"],
          "senses": { "sight": false, "hearing": true, "webTremor": true },
          "aggroTriggers": ["web-strand tremor", "live lured heroes"],
          "bribe": { "accepts": ["093"], "guardSeconds": 35 },
          "signatureExploit": "Preserved cocoon loot and Zero-Clink Gossamer Silk-Wrap.",
          "spawn": { "baseChance": 1.0, "guaranteedFloors": [3] },
          "relations": { "GOBLIN_PLAYER": "NEUTRAL", "HERO_PARTY": "HOSTILE", "CARRION_ROOKS": "NEUTRAL" }
        }
        """;

    public const string Hobgoblin = """
        {
          "id": "HOBGOBLIN",
          "displayName": "Hobgoblin Enforcer",
          "hpMax": 165,
          "safeLoadKg": 32,
          "sackGrid": { "width": 6, "height": 6 },
          "secretPocket": { "width": 2, "height": 1 },
          "reagentSlots": 0,
          "stance": { "crouchNoiseMult": 0.70, "visibilityCrouch": 0.75, "visibilityStand": 1.35, "visibilityLimp": 1.60 },
          "baseNoiseBonusM": 1.5,
          "ventilation": { "oneTileVents": false, "twoTileCulverts": true },
          "bribeCostMultiplier": 0.65,
          "staminaRegenMult": 1.0,
          "innatePerkId": 29,
          "unlock": { "kind": "RAID_SURVIVAL", "description": "Survive your first Stash Defense Raid." }
        }
        """;

    public const string Hero = """
        {
          "id": "ROGUE",
          "displayName": "Rogue",
          "health": 90,
          "chaseSpeedPct": 145,
          "sightMult": 1.25,
          "hitDamage": 20,
          "hitReachM": 2,
          "canBeKnockedOver": true,
          "seesThroughPlayingDead": true,
          "cutsOff": true,
          "carriesLight": false,
          "healsAtCamp": false
        }
        """;

    public const string Floor = """
        {
          "id": "F1_SUNKEN_CISTERN",
          "index": 1,
          "name": "The Sunken Cistern",
          "theme": "Flooded catacombs, collapsed bridges",
          "lootBudgetGP": 532,
          "minRooms": 4,
          "maxRooms": 5,
          "heroLevels": [1, 1, 2],
          "roomShapes": { "RECTANGLE": 1, "ROUND": 2 },
          "hazards": ["Deep water", "Leech grates"],
          "specialistLairs": ["MURK_CANAL", "SILK_VAULT_CAVERN"],
          "lootBias": ["Potions", "Coin purses", "Starter iron"],
          "favouredItems": ["001", "077"]
        }
        """;
}
