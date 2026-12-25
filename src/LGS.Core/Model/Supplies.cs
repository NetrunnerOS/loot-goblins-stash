namespace LGS.Core.Model;

/// <summary>Catalog ids of supplies that rules name.</summary>
public static class SupplyIds
{
    public const string HealingDraught = "077";
    public const string StaminaTonic = "078";
    public const string BatGrease = "079";
    public const string SmokeBomb = "080";
    public const string LockAcid = "081";
    public const string FlashEgg = "082";
    public const string StenchGourd = "083";
    public const string HolyWater = "084";
    public const string LiquidShadow = "085";
    public const string TarBladder = "086";
    public const string RatJerky = "087";
    public const string CaveShroom = "088";
    public const string DecoyCracker = "089";
    public const string MuffleWax = "090";
    public const string AntivenomMoss = "091";
    public const string ElixirOfHaste = "092";
    public const string BoarRibs = "093";
    public const string TrophyHelm = "094";
    public const string PianoWire = "098";
    public const string PryBar = "099";
    public const string ChalkStub = "102";
    public const string TongueJerky = "104";
    public const string SilkWrap = "105";
    public const string EffigyHex = "106";
}

/// <summary>Catalog ids of weapons, armour and treasure that do more than sell.</summary>
public static class TreasureIds
{
    public const string SnappedCrossbow = "005";
    public const string SilveredRapier = "009";
    public const string PairedStilettos = "011";
    public const string Runehammer = "013";
    public const string ClockworkChakram = "015";
    public const string RibWand = "016";
    public const string KettleHelm = "023";
    public const string DogTags = "043";
    public const string GoldTeeth = "044";
    public const string RoyalWrit = "051";
    public const string StarCompass = "055";
    public const string WispLantern = "057";
    public const string DebtLedger = "058";

    /// <summary>Only while it is whole.</summary>
    public const string JadeSerpent = "048";

    /// <summary>What can be in the chest of a way that pays a treasure: any goblin gets something out of these.</summary>
    public static IReadOnlyList<string> ForChests { get; } =
        [Runehammer, RibWand, JadeSerpent, RoyalWrit, StarCompass, WispLantern, DebtLedger];
}

/// <summary>What a Bottled Effigy Hex does to a group of heroes. The player picks one.</summary>
public enum HexKind
{
    /// <summary>A body twitches, and they go and look.</summary>
    CORPSE_TWITCH,

    /// <summary>They walk and run slower.</summary>
    LEAD_MARROW,

    /// <summary>They hit each other.</summary>
    RED_MIST,
}

/// <summary>What the goblin ate or drank and still feels. It goes on when the goblin leaves the floor.</summary>
public sealed record FoodEffects
{
    /// <summary>Health that is still to come from Healing Draughts.</summary>
    public double HealthLeft { get; init; }

    /// <summary>Stamina that is still to come from tonics.</summary>
    public double StaminaLeft { get; init; }

    public double HasteSeconds { get; init; }

    /// <summary>How long a Cave-Shroom still makes it pick up, open and mend faster.</summary>
    public double ShroomSeconds { get; init; }

    /// <summary>How long heroes still cannot see it outside bright light.</summary>
    public double ShadowSeconds { get; init; }
}

/// <summary>More weapons and shields that do something in the Hobgoblin's hands. See <see cref="Rules.HandRules"/>.</summary>
public static class GearIds
{
    public const string Shortsword = "001";
    public const string RogueDagger = "002";
    public const string OakBuckler = "003";
    public const string SunMace = "006";
    public const string MithrilBuckler = "018";
    public const string SapCudgel = "107";
}
