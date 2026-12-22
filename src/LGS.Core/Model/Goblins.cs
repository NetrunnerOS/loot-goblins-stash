namespace LGS.Core.Model;

public enum GoblinVariantId { SNEAK, HOARDER, ALCHEMIST, PRY_RAT, HOBGOBLIN }

public enum GoblinUnlockKind { START, MILESTONE, RAID_SURVIVAL }

public sealed record GoblinStanceProfile(
    double CrouchNoiseMult,
    double VisibilityCrouch,
    double VisibilityStand,
    double VisibilityLimp);

public sealed record VentilationProfile(bool OneTileVents, bool TwoTileCulverts);

public sealed record GoblinUnlock(GoblinUnlockKind Kind, string Description);

/// <summary>
/// Canonical owner of a variant's base stats. Innate perk effects are declarative
/// mirrors: SET operations are idempotent and variant-owned multipliers must not be
/// applied twice. Non-innate perks may modify these values normally.
/// </summary>
public sealed record GoblinVariantDef(
    GoblinVariantId Id,
    string DisplayName,
    int HpMax,
    double SafeLoadKg,
    GridFootprint SackGrid,
    GridFootprint SecretPocket,
    int ReagentSlots,
    GoblinStanceProfile Stance,
    double BaseNoiseBonusM,
    VentilationProfile Ventilation,
    double BribeCostMultiplier,
    double StaminaRegenMult,
    int InnatePerkId,
    GoblinUnlock Unlock);

public static class GoblinVariantDefValidator
{
    public static IReadOnlyList<string> Validate(GoblinVariantDef variant)
    {
        var errors = new List<string>();

        if (variant.HpMax <= 0)
        {
            errors.Add("hpMax must be positive.");
        }

        if (variant.SafeLoadKg <= 0)
        {
            errors.Add("safeLoadKg must be positive.");
        }

        if (!variant.SackGrid.IsValid || !variant.SecretPocket.IsValid)
        {
            errors.Add("sack and secret-pocket grids must be positive.");
        }

        if (variant.ReagentSlots < 0)
        {
            errors.Add("reagentSlots cannot be negative.");
        }

        if (variant.Stance.CrouchNoiseMult <= 0 ||
            variant.Stance.VisibilityCrouch <= 0 ||
            variant.Stance.VisibilityStand <= 0 ||
            variant.Stance.VisibilityLimp < variant.Stance.VisibilityStand)
        {
            errors.Add("stance values must be positive and limp visibility must be >= standing.");
        }

        if (variant.BaseNoiseBonusM < 0)
        {
            errors.Add("baseNoiseBonusM cannot be negative.");
        }

        if (variant.BribeCostMultiplier <= 0 || variant.StaminaRegenMult <= 0)
        {
            errors.Add("bribe and stamina multipliers must be positive.");
        }

        if (!variant.Ventilation.OneTileVents && !variant.Ventilation.TwoTileCulverts)
        {
            errors.Add("a variant must be able to use at least one vent type.");
        }

        if (variant.Id == GoblinVariantId.HOBGOBLIN && variant.Ventilation.OneTileVents)
        {
            errors.Add("the Hobgoblin cannot enter 1-tile vents.");
        }

        if ((variant.Id == GoblinVariantId.HOBGOBLIN) != (variant.Unlock.Kind == GoblinUnlockKind.RAID_SURVIVAL))
        {
            errors.Add("only the Hobgoblin is unlocked by surviving a raid.");
        }

        return errors;
    }
}
