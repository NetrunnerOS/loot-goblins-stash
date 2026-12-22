using LGS.Core.Data;

namespace LGS.Core.Rules;

public enum LoadTier { NIMBLE, STANDARD, HEAVY, SEAM_STRAIN, PINNED }

/// <param name="Ratio">Carried weight divided by safe load (L).</param>
/// <param name="SpeedPct">Movement speed as a percentage of normal.</param>
/// <param name="BaseNoiseM">Base noise radius in metres, before stance and clink.</param>
public sealed record LoadProfile(
    double Ratio,
    LoadTier Tier,
    double SpeedPct,
    double StaminaDrainMult,
    double BaseNoiseM,
    bool CanSprint);

/// <summary>
/// Load Ratio math from the GDD §6 Load Tier table. Tier limits are inclusive, and the
/// Heavy tier scales linearly from the point where the Standard tier ends.
/// </summary>
public sealed class LoadRules
{
    // Keeps weights that land exactly on a limit (such as 24.3 / 18) in the lower tier.
    private const double Tolerance = 1e-9;

    private readonly Tuning _tuning;
    private readonly double _nimbleMax;
    private readonly double _standardMax;
    private readonly double _heavyMax;
    private readonly double _seamStrainMax;
    private readonly double _sprintMax;

    public LoadRules(Tuning tuning)
    {
        _tuning = tuning;
        _nimbleMax = tuning.Value("load.tier.nimble.maxL");
        _standardMax = tuning.Value("load.tier.standard.maxL");
        _heavyMax = tuning.Value("load.tier.heavy.maxL");
        _seamStrainMax = tuning.Value("load.tier.seamStrain.maxL");
        _sprintMax = tuning.Value("load.tier.heavy.sprintMaxL");

        if (!(0 < _nimbleMax && _nimbleMax < _standardMax && _standardMax < _heavyMax && _heavyMax < _seamStrainMax))
        {
            throw new DataValidationException(
                "Tuning data is invalid.",
                ["load.tier: maxL values must be positive and increase from nimble to seamStrain."]);
        }
    }

    public static double Ratio(double carriedKg, double safeLoadKg)
    {
        if (!double.IsFinite(carriedKg) || carriedKg < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(carriedKg), carriedKg, "Must be finite and not negative.");
        }

        if (!double.IsFinite(safeLoadKg) || safeLoadKg <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(safeLoadKg), safeLoadKg, "Must be finite and positive.");
        }

        return carriedKg / safeLoadKg;
    }

    public LoadProfile Evaluate(double carriedKg, double safeLoadKg)
    {
        var ratio = Ratio(carriedKg, safeLoadKg);
        var canSprint = IsWithin(ratio, _sprintMax);

        if (IsWithin(ratio, _nimbleMax))
        {
            return Flat(LoadTier.NIMBLE, "nimble");
        }

        if (IsWithin(ratio, _standardMax))
        {
            return Flat(LoadTier.STANDARD, "standard");
        }

        if (IsWithin(ratio, _heavyMax))
        {
            var over = ratio - _standardMax;
            return new LoadProfile(
                ratio,
                LoadTier.HEAVY,
                _tuning.Value("load.tier.heavy.speedBasePct") - (_tuning.Value("load.tier.heavy.speedSlopePct") * over),
                _tuning.Value("load.tier.heavy.staminaDrainMult"),
                _tuning.Value("load.tier.heavy.rBaseM") + (_tuning.Value("load.tier.heavy.rSlopeM") * over),
                canSprint);
        }

        return IsWithin(ratio, _seamStrainMax)
            ? Flat(LoadTier.SEAM_STRAIN, "seamStrain")
            : Flat(LoadTier.PINNED, "pinned");

        LoadProfile Flat(LoadTier tier, string key) => new(
            ratio,
            tier,
            _tuning.Value($"load.tier.{key}.speedPct"),
            _tuning.Value($"load.tier.{key}.staminaDrainMult"),
            _tuning.Value($"load.tier.{key}.rBaseM"),
            canSprint);
    }

    private static bool IsWithin(double ratio, double limit) => ratio <= limit + Tolerance;
}
