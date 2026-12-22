using LGS.Core.Data;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class LoadRulesTests
{
    private static readonly string TuningJson =
        File.ReadAllText(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));

    private static readonly LoadRules Rules = new(TuningLoader.Load(TuningJson));

    [Theory]
    [InlineData(0.00, LoadTier.NIMBLE, 105, 0.85, 3.0, true)]
    [InlineData(0.50, LoadTier.NIMBLE, 105, 0.85, 3.0, true)]
    [InlineData(0.51, LoadTier.STANDARD, 100, 1.00, 4.5, true)]
    [InlineData(1.00, LoadTier.STANDARD, 100, 1.00, 4.5, true)]
    [InlineData(1.10, LoadTier.HEAVY, 92, 1.60, 5.78, true)]
    [InlineData(1.25, LoadTier.HEAVY, 80, 1.60, 7.70, true)]
    [InlineData(1.26, LoadTier.HEAVY, 79.2, 1.60, 7.828, false)]
    [InlineData(1.35, LoadTier.HEAVY, 72, 1.60, 8.98, false)]
    [InlineData(1.36, LoadTier.SEAM_STRAIN, 55, 2.40, 12.0, false)]
    [InlineData(1.60, LoadTier.SEAM_STRAIN, 55, 2.40, 12.0, false)]
    [InlineData(1.61, LoadTier.PINNED, 20, 4.00, 14.0, false)]
    [InlineData(5.00, LoadTier.PINNED, 20, 4.00, 14.0, false)]
    public void Evaluate_MatchesLoadTierTable(
        double ratio, LoadTier tier, double speedPct, double stamina, double noiseM, bool canSprint)
    {
        var profile = Rules.Evaluate(ratio, 1);

        Assert.Equal(tier, profile.Tier);
        Assert.Equal(speedPct, profile.SpeedPct, 9);
        Assert.Equal(stamina, profile.StaminaDrainMult, 9);
        Assert.Equal(noiseM, profile.BaseNoiseM, 9);
        Assert.Equal(canSprint, profile.CanSprint);
    }

    [Theory]
    [InlineData(0.50, LoadTier.NIMBLE)]
    [InlineData(1.00, LoadTier.STANDARD)]
    [InlineData(1.35, LoadTier.HEAVY)]
    [InlineData(1.60, LoadTier.SEAM_STRAIN)]
    public void Evaluate_LimitReachedBySummingWeights_StaysInLowerTier(double limit, LoadTier expected)
    {
        foreach (var safeLoadKg in new[] { 18.0, 22, 24, 32, 38 })
        {
            var carriedKg = Enumerable.Repeat(limit * safeLoadKg / 30, 30).Sum();

            Assert.Equal(expected, Rules.Evaluate(carriedKg, safeLoadKg).Tier);
        }
    }

    [Fact]
    public void Evaluate_SameWeight_IsLighterForStrongerGoblin()
    {
        Assert.Equal(LoadTier.HEAVY, Rules.Evaluate(19, 18).Tier);
        Assert.Equal(LoadTier.NIMBLE, Rules.Evaluate(19, 38).Tier);
    }

    [Theory]
    [InlineData(-0.1, 18)]
    [InlineData(double.NaN, 18)]
    [InlineData(double.PositiveInfinity, 18)]
    [InlineData(5, 0)]
    [InlineData(5, -1)]
    [InlineData(5, double.NaN)]
    public void Evaluate_InvalidWeights_Throw(double carriedKg, double safeLoadKg) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Evaluate(carriedKg, safeLoadKg));

    [Fact]
    public void Constructor_LimitsOutOfOrder_Throws()
    {
        const string original = "\"load.tier.standard.maxL\": { \"value\": 1.00";
        Assert.Contains(original, TuningJson);
        var tuning = TuningLoader.Load(TuningJson.Replace(original, "\"load.tier.standard.maxL\": { \"value\": 2.00"));

        Assert.Throws<DataValidationException>(() => new LoadRules(tuning));
    }
}
