using LGS.Core.Data;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class SeamTearRulesTests
{
    private static readonly SeamTearRules Rules = new(
        TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json")));

    [Theory]
    [InlineData(1.00, 1.0, 0.00)]
    [InlineData(1.35, 1.0, 0.00)]
    [InlineData(1.36, 1.0, 0.05)]
    [InlineData(1.40, 1.0, 0.12)]
    [InlineData(1.50, 1.0, 0.36)]
    [InlineData(1.60, 1.0, 0.60)]
    [InlineData(1.80, 1.0, 0.85)]
    [InlineData(1.50, 0.6, 0.504)]
    [InlineData(1.50, 0.0, 0.72)]
    [InlineData(1.50, 1.5, 0.18)]
    [InlineData(1.50, 5.0, 0.05)]
    public void Probability_FollowsLoadAndWear(double ratio, double durability, double expected) =>
        Assert.Equal(expected, Rules.Probability(ratio, durability), 9);

    [Fact]
    public void Probability_SharpItems_AddOnlyWhenOverloaded()
    {
        Assert.Equal(0.51, Rules.Probability(1.5, 1, sharpPenalty: 0.15), 9);
        Assert.Equal(0, Rules.Probability(1.35, 1, sharpPenalty: 0.15));
        Assert.Equal(0.85, Rules.Probability(1.6, 1, sharpPenalty: 0.40), 9);
    }

    [Fact]
    public void Probability_ShiftedThreshold_ReplacesBase()
    {
        Assert.Equal(0, Rules.Probability(1.5, 1.5, thresholdL: 1.5));
        Assert.Equal(0.12, Rules.Probability(1.6, 1.5, thresholdL: 1.5), 9);
    }

    [Fact]
    public void Advance_ChecksEveryFifteenMetres_AndCarriesTheRest()
    {
        Assert.Equal(0, Rules.Advance(0, 0).Count);

        var first = Rules.Advance(0, 14);
        Assert.Equal(0, first.Count);
        var second = Rules.Advance(first.CarryM, 19);
        Assert.Equal(2, second.Count);
        Assert.Equal(3, second.CarryM, 9);
    }

    [Fact]
    public void Advance_SmallSteps_MatchOneLongMove()
    {
        var checks = 0;
        var carry = 0.0;
        for (var i = 0; i < 1500; i++)
        {
            var step = Rules.Advance(carry, 0.1);
            checks += step.Count;
            carry = step.CarryM;
        }

        Assert.Equal(10, checks);
    }

    [Fact]
    public void Resolve_Miss_ChangesNothing() =>
        Assert.Equal(new SeamTearOutcome(false, 1, 0, 0), Rules.Resolve(0.36, 1, 0.36, 0));

    [Theory]
    [InlineData(1.0, 0.0, 0.8, 1)]
    [InlineData(1.0, 0.99, 0.8, 2)]
    [InlineData(0.1, 0.5, 0.0, 2)]
    public void Resolve_Tear_WearsSackAndSpills(double durability, double spillRoll, double after, int spill)
    {
        var outcome = Rules.Resolve(0.36, durability, 0.35, spillRoll);

        Assert.True(outcome.Torn);
        Assert.Equal(after, outcome.DurabilityAfter, 9);
        Assert.Equal(spill, outcome.SpillCount);
        Assert.Equal(15, outcome.CrashRadiusM);
    }

    [Fact]
    public void InvalidInputs_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Probability(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Probability(1.5, -0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Advance(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Resolve(1.1, 1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Resolve(0.5, 1, 1, 0));
    }
}
