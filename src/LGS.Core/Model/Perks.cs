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

public static class PerkDefValidator
{
    private static readonly IReadOnlyDictionary<PerkTree, (int Min, int Max)> TreeRanges =
        new Dictionary<PerkTree, (int Min, int Max)>
        {
            [PerkTree.SNEAK] = (1, 6),
            [PerkTree.HOARDER] = (7, 12),
            [PerkTree.ALCHEMIST] = (13, 18),
            [PerkTree.PRY_RAT] = (19, 22),
            [PerkTree.UNIVERSAL] = (23, 28),
            [PerkTree.HOBGOBLIN] = (29, 33),
        };

    public static IReadOnlyList<string> Validate(PerkDef perk)
    {
        var errors = new List<string>();

        if (!TreeRanges.TryGetValue(perk.Tree, out var range) || perk.Id < range.Min || perk.Id > range.Max)
        {
            errors.Add($"perk {perk.Id} is outside the {perk.Tree} range.");
        }

        if (perk.Effects.Count == 0)
        {
            errors.Add("at least one effect is required.");
        }

        if ((perk.Tier == PerkTier.CORE) != (perk.Unlock.Kind == PerkUnlockKind.INNATE))
        {
            errors.Add("CORE tier and INNATE unlock must agree.");
        }

        foreach (var effect in perk.Effects)
        {
            ValidateEffect(effect, errors);
        }

        return errors;
    }

    public static IReadOnlyList<string> ValidateInnateMirror(GoblinVariantDef variant, PerkDef innate)
    {
        var errors = new List<string>();

        if (innate.Id != variant.InnatePerkId)
        {
            errors.Add($"perk {innate.Id} is not the innate perk for {variant.Id}.");
            return errors;
        }

        foreach (var effect in innate.Effects)
        {
            switch (effect)
            {
                case SetSafeLoadEffect set when Math.Abs(set.Kg - variant.SafeLoadKg) > 1e-9:
                    errors.Add("innate SET_SAFE_LOAD must mirror the variant safe load.");
                    break;
                case SetSackGridEffect set when set.Cols != variant.SackGrid.Width || set.Rows != variant.SackGrid.Height:
                    errors.Add("innate SET_SACK_GRID must mirror the variant sack grid.");
                    break;
                case ReagentSlotsEffect slots when slots.Count != variant.ReagentSlots:
                    errors.Add("innate REAGENT_SLOTS must mirror the variant reagent slots.");
                    break;
                case SecretPocketGridEffect pocket when pocket.Cols != variant.SecretPocket.Width || pocket.Rows != variant.SecretPocket.Height:
                    errors.Add("innate SECRET_POCKET_GRID must mirror the variant secret pocket.");
                    break;
                case BribeCostMultiplierEffect:
                case NoiseMultiplierEffect:
                case VisionDetectionMultiplierEffect:
                    errors.Add("innate perks must not modify variant-owned base stats.");
                    break;
            }
        }

        return errors;
    }

    private static void ValidateEffect(PerkEffect effect, List<string> errors)
    {
        switch (effect)
        {
            case SetSafeLoadEffect value when value.Kg <= 0:
                errors.Add("SET_SAFE_LOAD kg must be positive.");
                break;
            case SetSackGridEffect value when value.Cols <= 0 || value.Rows <= 0:
                errors.Add("SET_SACK_GRID dimensions must be positive.");
                break;
            case AddSackRowsEffect value when value.Rows <= 0:
                errors.Add("ADD_SACK_ROWS rows must be positive.");
                break;
            case SetMaxSackDurabilityEffect value when value.Value <= 0:
                errors.Add("SET_MAX_SACK_DURABILITY must be positive.");
                break;
            case ShiftTearThresholdEffect value when value.ToL <= 0:
                errors.Add("SHIFT_TEAR_THRESHOLD must be positive.");
                break;
            case MoveSpeedMultiplierEffect value when value.Value <= 0:
                errors.Add("MOVE_SPEED_MULT must be positive.");
                break;
            case StripTimeMultiplierEffect value when value.Value <= 0:
                errors.Add("STRIP_TIME_MULT must be positive.");
                break;
            case NoiseMultiplierEffect value when value.Value < 0:
                errors.Add("NOISE_MULT cannot be negative.");
                break;
            case VisionDetectionMultiplierEffect value when value.Value < 0:
                errors.Add("VISION_DETECTION_MULT cannot be negative.");
                break;
            case BribeCostMultiplierEffect value when value.Value <= 0 || value.Factions.Count == 0:
                errors.Add("BRIBE_COST_MULT needs factions and a positive multiplier.");
                break;
            case TaxRateSetEffect value when value.Value is < 0 or > 1:
                errors.Add("TAX_RATE_SET must be in [0, 1].");
                break;
            case SecretPocketGridEffect value when value.Cols <= 0 || value.Rows <= 0:
                errors.Add("SECRET_POCKET_GRID dimensions must be positive.");
                break;
            case ReagentSlotsEffect value when value.Count <= 0:
                errors.Add("REAGENT_SLOTS count must be positive.");
                break;
        }
    }
}

public static class PerkLoadoutValidator
{
    public const int MaxEquippedSlots = 5;

    public static IReadOnlyList<string> Validate(
        PerkLoadout loadout,
        GoblinVariantDef variant,
        IReadOnlyDictionary<int, PerkDef> perks)
    {
        var errors = new List<string>();
        var variantTree = TreeFor(variant.Id);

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
        else if (innate.Tree != variantTree)
        {
            errors.Add($"innate perk {innate.Id} must belong to {variantTree}.");
        }

        if (loadout.EquippedPerkIds.Count > MaxEquippedSlots)
        {
            errors.Add($"at most {MaxEquippedSlots} perks can be equipped.");
        }

        if (loadout.EquippedPerkIds.Distinct().Count() != loadout.EquippedPerkIds.Count)
        {
            errors.Add("equipped perks must be unique.");
        }

        if (loadout.UnlockedPerkIds.Distinct().Count() != loadout.UnlockedPerkIds.Count)
        {
            errors.Add("unlocked perks must be unique.");
        }

        if (loadout.EquippedPerkIds.Contains(loadout.InnatePerkId))
        {
            errors.Add("the innate perk does not consume an equipped slot.");
        }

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

            foreach (var prerequisite in perk.PrerequisiteIds ?? [])
            {
                if (prerequisite != loadout.InnatePerkId &&
                    !loadout.EquippedPerkIds.Contains(prerequisite))
                {
                    errors.Add($"perk {perkId} requires perk {prerequisite}.");
                }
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
