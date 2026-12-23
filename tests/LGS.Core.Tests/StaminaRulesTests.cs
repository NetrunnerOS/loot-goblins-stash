using LGS.Core.Data;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class StaminaRulesTests
{
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));

    private static readonly StaminaRules Rules = new(Balance);

    [Theory]
    [InlineData(0.4, 9.4)] // Nimble
    [InlineData(1.0, 8.0)]
    [InlineData(1.2, 5.0)] // Heavy
    public void ASprint_LastsAsLongAsTheLoadAllows(double loadRatio, double expectedSeconds)
    {
        var load = Load(loadRatio);
        var stamina = Rules.Full;
        var steps = 0;
        while (StaminaRules.CanSprint(stamina, load))
        {
            stamina = Rules.Step(stamina, 0.1, Stance.SPRINT, load, 1);
            steps++;
        }

        Assert.Equal(expectedSeconds, steps / 10.0, 0.101);
        Assert.Equal(0, stamina.Value);
    }

    [Theory]
    [InlineData(Stance.STILL, 1, 10)]
    [InlineData(Stance.CROUCH, 1, 10)]
    [InlineData(Stance.WALK, 1, 20)]
    [InlineData(Stance.STILL, 1.25, 8)] // The Pry-Rat.
    public void Resting_RefillsAfterAOneSecondPause(Stance stance, double regenMult, double seconds)
    {
        var empty = new Stamina(0, 0, true);
        var load = Load(1);

        Assert.Equal(0, Rules.Step(empty, 1, stance, load, regenMult).Value);
        Assert.Equal(100, Rules.Step(empty, 1 + seconds, stance, load, regenMult).Value, 9);
        Assert.InRange(Rules.Step(empty, 0.9 + seconds, stance, load, regenMult).Value, 90, 99.6);
        Assert.Equal(100, Rules.Step(Rules.Full, 60, stance, load, regenMult).Value);
    }

    [Fact]
    public void AWornOutGoblin_CannotSprintBelow30()
    {
        var load = Load(1);
        var stamina = Rules.Step(new Stamina(0, 0, true), 3.9, Stance.STILL, load, 1);
        Assert.False(StaminaRules.CanSprint(stamina, load));
        stamina = Rules.Step(stamina, 0.1, Stance.STILL, load, 1);
        Assert.True(StaminaRules.CanSprint(stamina, load));

        // One that never ran out can sprint on what it has left.
        Assert.True(StaminaRules.CanSprint(new Stamina(5, 0, false), load));
        Assert.False(StaminaRules.CanSprint(Rules.Full, Load(1.3)));
    }

    [Fact]
    public void Restoring_GivesStaminaBack_WhateverTheGoblinDoes()
    {
        Assert.Equal(new Stamina(25, 0, true), Rules.Restore(new Stamina(0, 0, true), 25));
        Assert.Equal(new Stamina(30, 0, false), Rules.Restore(new Stamina(25, 0, true), 5));
        Assert.Equal(100, Rules.Restore(new Stamina(90, 2, false), 50).Value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void BadTime_IsRefused(double seconds) => Assert.Throws<ArgumentOutOfRangeException>(
        () => Rules.Step(Rules.Full, seconds, Stance.WALK, Load(1), 1));

    [Fact]
    public void Crouching_IsHalfAsFastAsWalking()
    {
        var movement = new MovementRules(Balance);
        Assert.Equal(1.5, movement.Crouch(Load(1)), 9);
        Assert.Equal(movement.Walk(Load(1.2)) / 2, movement.Crouch(Load(1.2)), 9);
    }

    private static LoadProfile Load(double ratio) => new LoadRules(Balance).Evaluate(ratio, 1);
}
