using System.Text.Json;
using System.Text.Json.Serialization;

namespace LGS.Core.Model;

public enum ItemCategory { A, B, C, D, E, F }

public enum ItemTier { T1, T2, T3, T4, CURSED, UTIL }

public enum ConditionTier { SHATTERED, BATTLE_WORN, INTACT, MASTERWORK }

public enum ItemTag
{
    PAD, ROYAL, SHARP, CURSED, HOLY, FRAGILE, MAGIC, STACKABLE, SECRET_POCKET_OK,
    VENT_LOCK, WEAPON_1H, SHIELD, HOBGOBLIN_COMBAT, POCKET, FLAMMABLE, WATER_RUIN,
    COIN_STORAGE, CURSE_GRID_LOCK,
}

public enum StackUnit { COUNT, GOLD }

public enum ItemWrap { GOSSAMER_SILK, MUFFLE_WAX, CLOTH }

public readonly record struct GridPoint(int X, int Y);

public readonly record struct GridFootprint(int Width, int Height)
{
    [JsonIgnore]
    public int Cells => Width * Height;

    [JsonIgnore]
    public bool IsValid => Width > 0 && Height > 0;
}

public static class ItemIdRules
{
    public const int Min = 1;
    public const int Max = 108;

    public static bool IsValid(string id)
    {
        if (id.Length != 3 || id.Any(character => character is < '0' or > '9'))
        {
            return false;
        }

        var value = int.Parse(id, System.Globalization.CultureInfo.InvariantCulture);
        return value is >= Min and <= Max;
    }

    public static string Display(string id) => $"#{id}";
}

public sealed record ConditionProfile(
    ConditionTier Default,
    double Shattered,
    double BattleWorn,
    double Intact,
    double Masterwork)
{
    public double For(ConditionTier tier) => tier switch
    {
        ConditionTier.SHATTERED => Shattered,
        ConditionTier.BATTLE_WORN => BattleWorn,
        ConditionTier.INTACT => Intact,
        ConditionTier.MASTERWORK => Masterwork,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, null),
    };
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(WeightGrowthCurseEffect), "WEIGHT_GROWTH")]
[JsonDerivedType(typeof(NoisePulseCurseEffect), "NOISE_PULSE")]
[JsonDerivedType(typeof(HpOnGridMoveCurseEffect), "HP_ON_GRID_MOVE")]
[JsonDerivedType(typeof(HpDrainCurseEffect), "HP_DRAIN")]
[JsonDerivedType(typeof(RequireUiFlipCurseEffect), "REQUIRE_UI_FLIP")]
[JsonDerivedType(typeof(GridLockCurseEffect), "GRID_LOCK")]
[JsonDerivedType(typeof(VentLockCurseEffect), "VENT_LOCK")]
[JsonDerivedType(typeof(AudioParanoiaCurseEffect), "AUDIO_PARANOIA")]
[JsonDerivedType(typeof(GoldDrainCurseEffect), "GOLD_DRAIN")]
[JsonDerivedType(typeof(RoyalTagCurseEffect), "ROYAL_TAG")]
[JsonDerivedType(typeof(TorchSnubCurseEffect), "TORCH_SNUB")]
[JsonDerivedType(typeof(RevealToFactionCurseEffect), "REVEAL_TO_FACTION")]
[JsonDerivedType(typeof(SpecialCurseEffect), "SPECIAL")]
public abstract record CurseEffect;

public sealed record WeightGrowthCurseEffect(double KgPerMinute, double MaxKg) : CurseEffect;
public sealed record NoisePulseCurseEffect(double RadiusM, double EverySeconds) : CurseEffect;
public sealed record HpOnGridMoveCurseEffect(int Damage) : CurseEffect;
public sealed record HpDrainCurseEffect(int Damage, double EverySeconds) : CurseEffect;
public sealed record RequireUiFlipCurseEffect(double EverySeconds, int FailDamage) : CurseEffect;
public sealed record GridLockCurseEffect : CurseEffect;
public sealed record VentLockCurseEffect : CurseEffect;
public sealed record AudioParanoiaCurseEffect : CurseEffect;
public sealed record GoldDrainCurseEffect(int GpPerMinute, int ResaleBonusPerMeal) : CurseEffect;
public sealed record RoyalTagCurseEffect(int HeatPerExtraction) : CurseEffect;
public sealed record TorchSnubCurseEffect(double RadiusM) : CurseEffect;
public sealed record RevealToFactionCurseEffect(string FactionId) : CurseEffect;
public sealed record SpecialCurseEffect(string Hook, JsonElement? Params) : CurseEffect;

/// <summary>Both values set means the player may pay either cost, never both.</summary>
public sealed record CleanseCost(int? DogTags, int? HpTithe)
{
    public bool HasChoice => DogTags.HasValue && HpTithe.HasValue;
}

public sealed record CurseDef(
    string CurseId,
    IReadOnlyList<CurseEffect> Effects,
    CleanseCost CleanseCost)
{
    public double BarnabyMultiplier { get; init; } = 1.75;
    public double HexWeaverPurifiedMultiplier { get; init; } = 1.40;
}

/// <summary>
/// WeightPerUnitKg is additional weight per unit beyond the first; null keeps the
/// item at its base weight regardless of stack size.
/// </summary>
public sealed record StackProfile(int MaxUnits, StackUnit Unit)
{
    public int? GoldPerCell { get; init; }
    public double? WeightPerUnitKg { get; init; }
}

public sealed record ItemDef(
    string Id,
    string DisplayId,
    string Name,
    ItemCategory Category,
    ItemTier Tier,
    GridFootprint Footprint,
    double WeightKg,
    int BaseGP,
    int Clink,
    IReadOnlyList<ItemTag> Tags,
    ConditionProfile Condition,
    string ArtKey)
{
    public bool Rotatable { get; init; } = true;
    public double? SharpBorderPenalty { get; init; }
    public int? RoyalHeat { get; init; }
    public CurseDef? Curse { get; init; }
    public StackProfile? Stack { get; init; }
    public double? StripSeconds { get; init; }

    /// <summary>PROPOSED: what it gives when it is broken down at home. 0 for things that cannot be.</summary>
    public int Cogs { get; init; }

    public IReadOnlyList<string>? SpecialRefs { get; init; }
}

public sealed record CurseChannelState(double ElapsedSeconds, double NextTickAt);

/// <summary>Each curse effect owns a channel key such as "REQUIRE_UI_FLIP:0".</summary>
public sealed record CurseState(bool Active, Dictionary<string, CurseChannelState> Channels)
{
    /// <summary>How long the curse still sleeps after Holy Water, or 0.</summary>
    public double AsleepSeconds { get; init; }

    public CurseChannelState? ForChannel(string channelId) =>
        Channels.TryGetValue(channelId, out var state) ? state : null;
}

public sealed record Placement(GridPoint Origin, int Rotation, bool Locked)
{
    public bool HasValidRotation => Rotation is 0 or 90 or 180 or 270;
}

/// <summary>StackUnits is a count for COUNT stacks and a gold amount for GOLD stacks.</summary>
public sealed record ItemInstance(string InstanceId, string DefId, ConditionTier Condition = ConditionTier.INTACT)
{
    public int StackUnits { get; init; } = 1;
    public bool Identified { get; init; }
    public int? AffixTier { get; init; }
    public ItemWrap? Wrap { get; init; }
    public CurseState? CurseState { get; init; }
    public Placement? Placement { get; init; }

    /// <summary>Gold that a curse has added to what it sells for.</summary>
    public int BonusGP { get; init; }

    /// <summary>How often a tool that breaks after some uses has been used.</summary>
    public int Used { get; init; }
}

public static class ItemDefValidator
{
    private static readonly double[] ConditionMultipliers = [0.45, 0.75, 1.00, 1.35];

    public static IReadOnlyList<string> Validate(ItemDef item)
    {
        var errors = new List<string>();

        if (!ItemIdRules.IsValid(item.Id))
        {
            errors.Add($"Invalid item id '{item.Id}'.");
        }

        if (item.DisplayId != ItemIdRules.Display(item.Id))
        {
            errors.Add("displayId must be '#' + id.");
        }

        if (!item.Footprint.IsValid || item.Footprint.Width > 4 || item.Footprint.Height > 4)
        {
            errors.Add("footprint must be between 1 and 4 cells on each axis.");
        }

        if (item.Clink is < 0 or > 5)
        {
            errors.Add("clink must be in [0, 5].");
        }

        if (item.Tags.Contains(ItemTag.PAD) && item.Clink != 0)
        {
            errors.Add("PAD items must have clink == 0.");
        }

        if (item.Tags.Contains(ItemTag.ROYAL) && item.RoyalHeat != 12)
        {
            errors.Add("ROYAL items require royalHeat = 12.");
        }

        if (item.WeightKg < 0 || item.BaseGP < 0)
        {
            errors.Add("weightKg and baseGP must be non-negative.");
        }

        var actual = new[]
        {
            item.Condition.Shattered, item.Condition.BattleWorn,
            item.Condition.Intact, item.Condition.Masterwork,
        };
        if (!actual.SequenceEqual(ConditionMultipliers))
        {
            errors.Add("condition multipliers must be 0.45/0.75/1.00/1.35.");
        }

        if (item.Tags.Distinct().Count() != item.Tags.Count)
        {
            errors.Add("tags must be unique.");
        }

        var specialRefs = item.SpecialRefs ?? [];
        foreach (var reference in specialRefs)
        {
            if (reference.IndexOf(':') <= 0 || reference.Any(char.IsWhiteSpace))
            {
                errors.Add($"specialRef '{reference}' must use '<system>:<detail>' without whitespace.");
            }
        }

        if (specialRefs.Distinct(StringComparer.Ordinal).Count() != specialRefs.Count)
        {
            errors.Add("specialRefs must be unique.");
        }

        if (item.ArtKey.Length != "item.icon.000".Length ||
            !item.ArtKey.StartsWith("item.icon.", StringComparison.Ordinal) ||
            !item.ArtKey[10..].All(character => character is >= '0' and <= '9'))
        {
            errors.Add("artKey must match item.icon.NNN.");
        }

        return errors;
    }
}
