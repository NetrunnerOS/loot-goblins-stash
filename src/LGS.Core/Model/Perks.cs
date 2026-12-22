using System.Text.Json;
using System.Text.Json.Serialization;

namespace LGS.Core.Model;

public enum PerkTree { SNEAK, HOARDER, ALCHEMIST, PRY_RAT, HOBGOBLIN, UNIVERSAL }

public enum PerkTier { CORE, T1, T2, T3 }

public enum PerkUnlockKind { INNATE, XP, STASH_MILESTONE, RAID_SURVIVAL }

public enum MoveMode { CROUCH, ALL, SPRINT_RECOVERY }

public enum NoiseScope { FOOTSTEP, ALL }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(SetSafeLoadEffect), "SET_SAFE_LOAD")]
[JsonDerivedType(typeof(SetSackGridEffect), "SET_SACK_GRID")]
[JsonDerivedType(typeof(AddSackRowsEffect), "ADD_SACK_ROWS")]
[JsonDerivedType(typeof(SetMaxSackDurabilityEffect), "SET_MAX_SACK_DURABILITY")]
[JsonDerivedType(typeof(ShiftTearThresholdEffect), "SHIFT_TEAR_THRESHOLD")]
[JsonDerivedType(typeof(MoveSpeedMultiplierEffect), "MOVE_SPEED_MULT")]
[JsonDerivedType(typeof(StripTimeMultiplierEffect), "STRIP_TIME_MULT")]
[JsonDerivedType(typeof(NoiseMultiplierEffect), "NOISE_MULT")]
[JsonDerivedType(typeof(VisionDetectionMultiplierEffect), "VISION_DETECTION_MULT")]
[JsonDerivedType(typeof(BribeCostMultiplierEffect), "BRIBE_COST_MULT")]
[JsonDerivedType(typeof(TaxRateSetEffect), "TAX_RATE_SET")]
[JsonDerivedType(typeof(TearConditionFloorEffect), "TEAR_CONDITION_FLOOR")]
[JsonDerivedType(typeof(SecretPocketGridEffect), "SECRET_POCKET_GRID")]
[JsonDerivedType(typeof(ReagentSlotsEffect), "REAGENT_SLOTS")]
[JsonDerivedType(typeof(SpecialPerkEffect), "SPECIAL")]
public abstract record PerkEffect;

public sealed record SetSafeLoadEffect(double Kg) : PerkEffect;
public sealed record SetSackGridEffect(int Cols, int Rows) : PerkEffect;
public sealed record AddSackRowsEffect(int Rows) : PerkEffect;
public sealed record SetMaxSackDurabilityEffect(double Value) : PerkEffect;
public sealed record ShiftTearThresholdEffect(double ToL) : PerkEffect;
public sealed record MoveSpeedMultiplierEffect(MoveMode Mode, double Value) : PerkEffect;
public sealed record StripTimeMultiplierEffect(double Value) : PerkEffect;
public sealed record NoiseMultiplierEffect(NoiseScope Scope, double Value) : PerkEffect;
public sealed record VisionDetectionMultiplierEffect(double Value, string? Requires) : PerkEffect;
public sealed record BribeCostMultiplierEffect(IReadOnlyList<DenizenId> Factions, double Value) : PerkEffect;
public sealed record TaxRateSetEffect(double Value) : PerkEffect;
public sealed record TearConditionFloorEffect(ConditionTier Condition) : PerkEffect;
public sealed record SecretPocketGridEffect(int Cols, int Rows) : PerkEffect;
public sealed record ReagentSlotsEffect(int Count, bool ZeroClink) : PerkEffect;
public sealed record SpecialPerkEffect(string Hook, JsonElement? Params) : PerkEffect;

public sealed record PerkUnlock(PerkUnlockKind Kind, string? Description = null);

public sealed record PerkDef(
    int Id,
    string Name,
    PerkTree Tree,
    PerkTier Tier,
    IReadOnlyList<PerkEffect> Effects,
    PerkUnlock Unlock)
{
    public IReadOnlyList<int>? PrerequisiteIds { get; init; }
}

public sealed record PerkLoadout(
    GoblinVariantId Variant,
    int InnatePerkId,
    IReadOnlyList<int> EquippedPerkIds,
    IReadOnlyList<int> UnlockedPerkIds);

public static class PerkLoadoutValidator
{
    public const int MaxEquippedSlots = 5;

    public static IReadOnlyList<string> Validate(
        PerkLoadout loadout,
        GoblinVariantDef variant,
        IReadOnlyDictionary<int, PerkDef> perks)
    {
        var errors = new List<string>();

        if (loadout.Variant != variant.Id)
        {
            errors.Add("loadout variant must match the goblin variant.");
        }

        if (loadout.InnatePerkId != variant.InnatePerkId)
        {
            errors.Add("loadout innate perk must match the variant's innate perk.");
        }
        else if (!perks.TryGetValue(loadout.InnatePerkId, out var innate) || innate.Tier != PerkTier.CORE)
        {
            errors.Add("innate perk must exist and be CORE tier.");
        }

        if (loadout.EquippedPerkIds.Count > MaxEquippedSlots)
        {
            errors.Add($"at most {MaxEquippedSlots} perks can be equipped.");
        }

        if (loadout.EquippedPerkIds.Distinct().Count() != loadout.EquippedPerkIds.Count)
        {
            errors.Add("equipped perks must be unique.");
        }

        if (loadout.EquippedPerkIds.Contains(loadout.InnatePerkId))
        {
            errors.Add("the innate perk does not consume an equipped slot.");
        }

        var variantTree = TreeFor(variant.Id);
        foreach (var perkId in loadout.EquippedPerkIds)
        {
            if (!loadout.UnlockedPerkIds.Contains(perkId))
            {
                errors.Add($"perk {perkId} is not unlocked.");
                continue;
            }

            if (!perks.TryGetValue(perkId, out var perk))
            {
                errors.Add($"perk {perkId} is not in the catalog.");
                continue;
            }

            if (perk.Tree != variantTree && perk.Tree != PerkTree.UNIVERSAL)
            {
                errors.Add($"perk {perkId} belongs to {perk.Tree}, not {variantTree} or UNIVERSAL.");
            }
        }

        return errors;
    }

    private static PerkTree TreeFor(GoblinVariantId variant) => variant switch
    {
        GoblinVariantId.SNEAK => PerkTree.SNEAK,
        GoblinVariantId.HOARDER => PerkTree.HOARDER,
        GoblinVariantId.ALCHEMIST => PerkTree.ALCHEMIST,
        GoblinVariantId.PRY_RAT => PerkTree.PRY_RAT,
        GoblinVariantId.HOBGOBLIN => PerkTree.HOBGOBLIN,
        _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, null),
    };
}
