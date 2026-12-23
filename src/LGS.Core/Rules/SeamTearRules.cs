using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public sealed record SeamTearChecks(int Count, double CarryM);

public sealed record SeamTearOutcome(bool Torn, double DurabilityAfter, int SpillCount, double CrashRadiusM);

/// <summary>One finished tear check. The spilled items can be fewer than were rolled.</summary>
public sealed record SeamTear(SeamTearOutcome Outcome, IReadOnlyList<ItemInstance> Spilled);

/// <summary>
/// PROPOSED Seam-Tear math. The GDD has no confirmed equation yet; this one is built
/// around its §6 constants. Above the threshold:
/// <c>P = clamp(slope * (L - threshold) * wear + sharpPenalty, min, max)</c>, where
/// <c>wear = 1 + wearWeight * (1 - durability)</c>. At or below the threshold, P is 0.
/// </summary>
public sealed class SeamTearRules
{
    // Matches LoadRules, so a sack still in the Heavy tier never tears.
    private const double Tolerance = 1e-9;

    private readonly double _slope;
    private readonly double _baseThreshold;
    private readonly double _min;
    private readonly double _max;
    private readonly double _wearWeight;
    private readonly double _checkEveryM;
    private readonly double _durabilityLoss;
    private readonly int _spillMin;
    private readonly int _spillMax;
    private readonly double _crashRadiusM;

    public SeamTearRules(Tuning tuning)
    {
        _slope = tuning.Value("seamTear.slope");
        _baseThreshold = tuning.Value("seamTear.baseThresholdL");
        _min = tuning.Value("seamTear.probabilityMin");
        _max = tuning.Value("seamTear.probabilityMax");
        _wearWeight = tuning.Value("seamTear.wearWeight");
        _checkEveryM = tuning.Value("seamTear.checkEveryM");
        _durabilityLoss = tuning.Value("seamTear.durabilityLoss");
        _spillMin = (int)tuning.Value("seamTear.spillMin");
        _spillMax = (int)tuning.Value("seamTear.spillMax");
        _crashRadiusM = tuning.Value("seamTear.crashRadiusM");

        if (_checkEveryM <= 0)
        {
            throw new DataValidationException(
                "Tuning data is invalid.", ["seamTear.checkEveryM: must be positive."]);
        }
    }

    /// <summary>False when a sack this full is safe to move with, so that no distance counts.</summary>
    /// <param name="thresholdL">Replaces the base threshold, for example for perk #9.</param>
    public bool IsAtRisk(double ratio, double? thresholdL = null) => ratio > (thresholdL ?? _baseThreshold) + Tolerance;

    /// <summary>Chance that one check tears the sack.</summary>
    /// <param name="durability">1 is a new standard sack; perk #9 raises the maximum to 1.5.</param>
    /// <param name="sharpPenalty">Sum of the penalties from sharp items touching the sack border.</param>
    /// <param name="thresholdL">Replaces the base threshold, for example for perk #9.</param>
    public double Probability(double ratio, double durability, double sharpPenalty = 0, double? thresholdL = null)
    {
        RequireNotNegative(ratio, nameof(ratio));
        RequireNotNegative(durability, nameof(durability));
        RequireNotNegative(sharpPenalty, nameof(sharpPenalty));

        var threshold = thresholdL ?? _baseThreshold;
        RequireNotNegative(threshold, nameof(thresholdL));

        if (ratio <= threshold + Tolerance)
        {
            return 0;
        }

        var wear = Math.Max(0, 1 + (_wearWeight * (1 - durability)));
        return Math.Clamp((_slope * (ratio - threshold) * wear) + sharpPenalty, _min, _max);
    }

    /// <summary>
    /// Counts the checks due after moving while above the threshold. Pass the returned
    /// carry into the next call. Standing still never causes a check.
    /// </summary>
    public SeamTearChecks Advance(double carryM, double movedM)
    {
        RequireNotNegative(carryM, nameof(carryM));
        RequireNotNegative(movedM, nameof(movedM));

        var total = carryM + movedM;
        var count = (int)Math.Floor((total + Tolerance) / _checkEveryM);
        return new SeamTearChecks(count, Math.Max(0, total - (count * _checkEveryM)));
    }

    /// <summary>Resolves one check. Rolls come from the caller's seeded stream, each in [0, 1).</summary>
    public SeamTearOutcome Resolve(double probability, double durability, double tearRoll, double spillRoll)
    {
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability), probability, "Must be in [0, 1].");
        }

        RequireNotNegative(durability, nameof(durability));
        RequireRoll(tearRoll, nameof(tearRoll));
        RequireRoll(spillRoll, nameof(spillRoll));

        if (tearRoll >= probability)
        {
            return new SeamTearOutcome(false, durability, 0, 0);
        }

        var spill = _spillMin + (int)(spillRoll * (_spillMax - _spillMin + 1));
        return new SeamTearOutcome(true, Math.Max(0, durability - _durabilityLoss), spill, _crashRadiusM);
    }

    private static void RequireNotNegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, value, "Must be finite and not negative.");
        }
    }

    private static void RequireRoll(double value, string name)
    {
        if (value is not (>= 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(name, value, "Must be in [0, 1).");
        }
    }
}
