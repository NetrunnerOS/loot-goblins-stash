using LGS.Cli;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;

namespace LGS.Headless.Tests;

public sealed class ReplayTests
{
    private static readonly Replay Recorded = Samples.Play(new RunSetup(GoblinVariantId.SNEAK, 1, 1)).ToReplay();

    [Fact]
    public void ASmallChange_IsNoticed_AndPlaced()
    {
        // One move goes on for a tick longer. It is one before a stop, because a longer step on the way makes no difference.
        var at = Enumerable.Range(0, Recorded.Actions.Count)
            .First(i => i > 100 && Recorded.Actions[i] is Go && Recorded.Actions[i + 1] is PickUp);
        var actions = Recorded.Actions.ToArray();
        actions[at] = (Go)actions[at] with { Ticks = ((Go)actions[at]).Ticks + 1 };
        var ticks = Recorded.Actions.Take(at).OfType<Go>().Sum(go => go.Ticks);

        var check = (Recorded with { Actions = actions }).Check(Samples.Catalog, Samples.Balance);

        Assert.False(check.Matches);
        var seconds = ticks / HeadlessRun.TicksPerSecond;
        Assert.InRange(check.DifferentAfterSeconds!.Value, seconds - 10, seconds + 1);
    }

    [Fact]
    public void ARecordingThatStopsEarlyOrGoesOn_DoesNotMatch()
    {
        var early = Recorded with { Actions = [.. Recorded.Actions.Take(200)] };
        Assert.False(early.Check(Samples.Catalog, Samples.Balance).Matches);

        var shorter = Recorded with { Fingerprints = [.. Recorded.Fingerprints.SkipLast(1)] };
        Assert.False(shorter.Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Fact]
    public void ARunCutShortInItsFirstSeconds_CanBePlayedAgain()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1)).Enter();
        run.Do(new Go(1, 0, Stance.WALK, 5));
        Assert.Empty(run.Fingerprints);

        var check = Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance);

        Assert.True(check.Matches);
        Assert.Equal(5, check.Stage.Ticks);
        Assert.Equal(run.Play.Goblin.Position, check.Stage.Play.Goblin.Position);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"version":3,"actions":[{"do":"fly"}]}""")]
    public void SomethingElse_IsRefused(string json) => Assert.Throws<ReplayException>(() => Replay.FromJson(json));

    [Fact]
    public void AnotherVersion_IsRefused() => Assert.Throws<ReplayException>(
        () => Replay.FromJson((Recorded with { Version = Replay.CurrentVersion + 1 }).ToJson()));

    [Fact]
    public void BribesAndTrades_AreRecorded_EvenWhenRefused()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1)).Enter();
        var deal = FloorPlay.DealsWith(run.Play.Monsters[0])[0];
        PlayerAction[] refused =
        [
            new Bribe(0, deal, BribeKind.GOLD),
            new Bribe(0, deal, BribeKind.HEALTH, ForItems: ["a"]),
            new Bribe(0, deal, BribeKind.ITEM, "a"),
            new Bribe(0, deal, BribeKind.WAND),
            new SellTo(0, "a"),
            new GiveJerky("a"),
            new CastHex("a", HexKind.RED_MIST),
            new SellCursed("a"),
            new Buy(0, SackArea.MAIN, 0, 0, 90),
            new MendAtBarnaby(),
            new Appraise("a"),
        ];
        Assert.All(refused, action => Assert.False(run.Do(action)));
        run.Do(Go.Wait(100));

        var replay = Replay.FromJson(run.ToReplay().ToJson());
        Assert.Equal(refused.Length + 2, replay.Actions.Count); // with the first trick and the wait
        Assert.Equal(["a"], ((Bribe)replay.Actions[2]).ForItems);
        Assert.True(replay.Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Fact]
    public void ACurseThatBitesInTheSack_CanEndTheRun_AndIsRecorded()
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 10, [new ItemInstance("kris", "065"), new ItemInstance("glass", "068")], null) { Trips = 0 },
            Samples.Catalog,
            Samples.Balance);
        campaign.StartRun(
            GoblinVariantId.SNEAK,
            1,
            1,
            [
                new PackedLoot("kris", SackArea.MAIN, new GridPoint(0, 0), 0),
                new PackedLoot("glass", SackArea.MAIN, new GridPoint(4, 0), 0),
            ]);
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, campaign).Enter();
        var ids = campaign.Run!.Sack.Items.ToDictionary(item => item.Def.Id, item => item.Instance.InstanceId);
        Assert.True(run.Do(new Flip(ids["068"])));
        for (var i = 0; run.Result is null; i++)
        {
            Assert.True(i < 100 && run.Do(new Rearrange(ids["065"], SackArea.MAIN, i % 2, 1, 0)));
        }

        Assert.Equal(RunEnd.CAUGHT, run.Result.End);
        var replay = Replay.FromJson(run.ToReplay().ToJson());
        Assert.True(replay.Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Fact]
    public void Commands_RecordReplayAndCheck()
    {
        var file = Path.GetTempFileName();
        try
        {
            var played = Command(0, "play", "sneak", "1", "1", file);
            Assert.Contains(Recorded.Fingerprints[^1], played);
            Assert.Contains("The replay matches.", Command(0, "replay", file));

            File.WriteAllText(file, (Recorded with { Actions = [.. Recorded.Actions.Take(200)] }).ToJson());
            Assert.Contains("The replay differs after", Command(1, "replay", file));

            File.WriteAllText(file, "?");
            Command(2, "replay", file);
        }
        finally
        {
            File.Delete(file);
        }

        Assert.Contains("0 problems on 48 floors", Command(0, "check", "2"));
        Assert.Contains("of 2 runs", Command(0, "play", "sneak", "1", "x2"));
        Command(2, "play", "sneak", "5");
        Command(2, "play", "nobody", "1");
        Command(2, "check", "0");
        Command(2, "replay", file + ".missing");
    }

    private static string Command(int code, params string[] args)
    {
        var output = new StringWriter();
        Assert.Equal(code, RunCommand.Run(args, Samples.DataRoot, output));
        return output.ToString();
    }
}
