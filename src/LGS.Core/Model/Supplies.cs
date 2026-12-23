namespace LGS.Core.Model;

/// <summary>Catalog ids of supplies that rules name.</summary>
public static class SupplyIds
{
    public const string HealingDraught = "077";
    public const string StaminaTonic = "078";
    public const string BatGrease = "079";
    public const string SmokeBomb = "080";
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
    public const string PianoWire = "098";
    public const string SilkWrap = "105";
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
