using LGS.Cli;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;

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

    [Fact]
    public void ARaid_CanBePlayedWithActions_AndPlayedAgain()
    {
        var raid = Start(burrowLevel: 3, new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG));
        var grease = raid.Trip.Sack.Items.Single(item => item.Def.Id == SupplyIds.BatGrease).Instance.InstanceId;
        Assert.True(raid.Do(new PullRope()));
        Assert.False(raid.Do(new PullRope()));
        Assert.True(raid.Do(new SetTrap(RaidTrapKind.CRISPY_BOOTLEG, WithGold: true)));
        raid.Do(Go.Wait(4 * HeadlessStage.TicksPerSecond));
        Assert.Equal(RaidTrapKind.CRISPY_BOOTLEG, raid.Play.Fight.Traps[0]?.Kind);
        Assert.True(raid.Do(new Rearrange(grease, SackArea.MAIN, 2, 1, 0)));
        Assert.True(raid.Do(new Flip(grease)));
        Assert.False(raid.Do(new Stab()) || raid.Do(new MendSack()));
        Assert.True(raid.Do(new Drop(grease)));
        Assert.Contains(raid.Trip.Dropped, dropped => dropped.Item.InstanceId == grease);
        Assert.Throws<ArgumentOutOfRangeException>(() => raid.Do(new Leave(FloorExit.HOME)));
        raid = Again(raid, cut: 1);

        raid.Do(Go.Wait(900 * HeadlessStage.TicksPerSecond));
        Assert.True(raid.IsOver);
        Assert.Equal(RaidOutcome.SANCTUM_BREACH, raid.Result!.Outcome);
        Assert.Throws<InvalidOperationException>(() => raid.Do(Go.Wait(1)));
        Assert.Contains(raid.Campaign.Stash, item => item.InstanceId == grease);
        Assert.Throws<ArgumentException>(() => new HeadlessRaid(Samples.Catalog, Samples.Balance, raid.Campaign));
        Again(raid);
    }

    [Fact]
    public void Practice_LendsLootOnlyToAPoorGoblin()
    {
        var home = new SampleHome(Samples.Catalog, Samples.Balance);
        var poor = new Campaign(new CampaignState(50, 20, 0, 1000, [new ItemInstance("own", "006")], null), Samples.Catalog, Samples.Balance);
        var lent = home.Practice(poor, raidLevel: 3, burrowLevel: 2, seed: 1);
        Assert.Equal((true, 3, 2, 50 + SampleHome.PurseGP), (lent.RaidIsDue, lent.RaidLevel, lent.BurrowLevel, lent.GoldGP));
        Assert.Contains(lent.Stash, item => item.InstanceId == "own");
        Assert.True(lent.Forecast(new RaidSetup(GoblinVariantId.SNEAK)).WorthGP > SampleHome.EnoughGP);
        Assert.Equal((50, 1, 20), (poor.GoldGP, poor.Stash.Count, poor.Heat));

        var rich = home.Practice(new Campaign(poor.ToState() with { GoldGP = 2000 }, Samples.Catalog, Samples.Balance), 1, 0, seed: 1);
        Assert.Equal((2000, 1), (rich.GoldGP, rich.Stash.Count));
    }

    [Fact]
    public void AGoblinThatIsOut_CanOnlyWatch()
    {
        var raid = Start(0, new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG));
        raid.Raid.HurtDefender(1000);
        Assert.False(raid.Do(new PullRope()) || raid.Do(new Stab()) || raid.Do(new PlayDead()));
        raid.Do(new Go(1, 1, Stance.WALK, 30));
        Assert.Equal(LGS.StashRaid.Burrow.Start, raid.Play.Goblin.Position);
        Assert.Same(raid.Play.Raiders, Assert.Single(raid.Play.Squads));
        Assert.Empty(raid.Play.Monsters);
        Assert.Empty(raid.Play.Traps);
    }

    /// <summary>A game with sample loot, whose goblin has grease in its sack.</summary>
    private static HeadlessRaid Start(int burrowLevel, params TrapOrder[] traps)
    {
        var campaign = new Campaign(new CampaignState(0, 0, 0, 1, [], null), Samples.Catalog, Samples.Balance).ForPractice(
            1, burrowLevel, new SampleHome(Samples.Catalog, Samples.Balance).Shelves(1), SampleHome.PurseGP);
        campaign.StartRaid(
            new RaidSetup(GoblinVariantId.SNEAK) { Traps = traps, Pack = [new PackedLoot("part1", SackArea.MAIN, new GridPoint(0, 0), 0)] }, 1);
        return (HeadlessRaid)HeadlessStage.Open(Samples.Catalog, Samples.Balance, campaign);
    }

    /// <summary>Plays the recording, and hands over the raid at its end.</summary>
    /// <param name="cut">How many of the last actions to leave out, because the game refuses them with an error.</param>
    private static HeadlessRaid Again(HeadlessRaid raid, int cut = 0)
    {
        var replay = Replay.FromJson(raid.ToReplay().ToJson());
        var check = (replay with { Actions = [.. replay.Actions.SkipLast(cut)] }).Check(Samples.Catalog, Samples.Balance);
        Assert.True(check.Matches, $"differs after {check.DifferentAfterSeconds} s");
        Assert.Equal(raid.Ticks, check.Stage.Ticks);
        return (HeadlessRaid)check.Stage;
    }

    [Theory]
    [InlineData(0, "1", "x1")]
    [InlineData(0, "5", "x2", "16")]
    [InlineData(0, "1", "x1", "u4", "2")]
    [InlineData(2, "1", "x1", "u5")]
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
        Assert.Equal(code == 0 ? args.Length >= 3 ? 3 : 9 : 1, output.ToString().Split('\n').Count(line => line.Contains("bait")));
    }
}
