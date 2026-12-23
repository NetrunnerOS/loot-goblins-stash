using LGS.Cli;
using LGS.Core.Rules;

namespace LGS.Headless.Tests;

public sealed class RaidTests
{
    [Fact]
    public void TheSameSeed_PlaysTheSameRaid()
    {
        var trial = new RaidTrial(Samples.Catalog, Samples.Balance);
        foreach (var seed in new[] { 1, 2, 3 })
        {
            var first = trial.Play(1, DefenderSkill.Average, 0.08, seed);
            var second = trial.Play(1, DefenderSkill.Average, 0.08, seed);
            Assert.Equal((first.Raid.Outcome, first.Seconds, first.ChangeGP), (second.Raid.Outcome, second.Seconds, second.ChangeGP));
            Assert.Equal(first.Raid.Stolen, second.Raid.Stolen);
        }
    }

    [Fact]
    public void GoodTiming_BeatsRaiders_AndLotsOfBaitSavesTheHoardFromTheRest()
    {
        var trial = new RaidTrial(Samples.Catalog, Samples.Balance);
        for (var seed = 0; seed < 8; seed++)
        {
            Assert.Equal(RaidOutcome.TOTAL_REPEL, trial.Play(1, DefenderSkill.Good, 0.02, seed).Raid.Outcome);
            Assert.Equal(RaidOutcome.SANCTUM_BREACH, trial.Play(1, DefenderSkill.Clumsy, 0.02, seed).Raid.Outcome);
        }

        var baited = Enumerable.Range(0, 20).Select(seed => trial.Play(1, DefenderSkill.Clumsy, 0.16, seed)).ToArray();
        Assert.InRange(baited.Count(raid => raid.Raid.Outcome == RaidOutcome.SUCCESSFUL_CON), 11, 20);
    }

    [Theory]
    [InlineData(0, "1", "x1")]
    [InlineData(0, "5", "x2", "16")]
    [InlineData(2)]
    [InlineData(2, "1", "3")]
    [InlineData(2, "one", "x1")]
    [InlineData(2, "6", "x1")]
    [InlineData(2, "1", "x0")]
    [InlineData(2, "1", "x1", "2", "3")]
    public void TheCommand_AddsRaidsUp_OrExplainsItself(int code, params string[] args)
    {
        var output = new StringWriter();
        Assert.Equal(code, RaidCommand.Run(args, Samples.DataRoot, output));
        Assert.Equal(code == 0 ? args.Length == 3 ? 3 : 9 : 1, output.ToString().Split('\n').Count(line => line.Contains("bait")));
    }
}
