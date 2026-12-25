using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;

namespace LGS.Headless.Tests;

/// <summary>Picking tricks between floors, in runs that are recorded.</summary>
public sealed class TrickRunTests
{
    [Fact]
    public void UntilATrickIsPicked_ThereIsNoFloor_AndNothingMoves()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1));
        Assert.True(run.Choosing);
        Assert.Throws<InvalidOperationException>(() => run.Floor);
        Assert.Throws<InvalidOperationException>(() => run.Play);

        var offer = run.Campaign.TrickOffer;
        Assert.False(run.Do(Go.Wait(10)));
        Assert.False(run.Do(new Leave(FloorExit.HOME)));
        Assert.False(run.Do(new PickTrick(TrickRules.All.First(trick => trick.IsMaster).Id)));
        Assert.Equal(0, run.Ticks);

        Assert.True(run.Do(new PickTrick(offer[2])));
        Assert.False(run.Choosing);
        Assert.Equal(1, run.Floor.Dungeon.FloorNumber);
        Assert.False(run.Do(new PickTrick(offer[0])));
        Assert.True(run.Do(Go.Wait(10)));
        Assert.True(Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Fact]
    public void TheTestPlayer_PicksOneTrickPerFloor_AndTheRulesKeepThem()
    {
        var asked = new List<IReadOnlyList<TrickId>>();
        for (var seed = 1; asked.Count < 3; seed++)
        {
            Assert.True(seed < 20);
            asked.Clear();
            var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, seed));
            new AutoPlayer(run, Samples.Catalog, Samples.Balance, pickTrick: offer =>
            {
                asked.Add(offer);
                return offer[0];
            }).PlayToEnd();
            if (run.Result!.End == RunEnd.FINISHED)
            {
                Assert.Equal(asked.Select(offer => offer[0]), run.Campaign.Streak);
            }
        }

        Assert.All(asked, offer => Assert.Equal(TrickRules.Offered, offer.Distinct().Count()));
    }

    [Theory]
    [InlineData(TrickId.JUNK_THROWER)]
    [InlineData(TrickId.SNUFF_DART)]
    [InlineData(TrickId.LOUD_MOUTH)]
    [InlineData(TrickId.SECOND_BASKET)]
    [InlineData(TrickId.OLD_FRIENDS)]
    public void TricksWithAnActionOfTheirOwn_AreUsedInRuns_AndReplayExactly(TrickId trick)
    {
        for (var seed = 1; ; seed++)
        {
            Assert.True(seed < 30);
            var home = new Campaign(
                new CampaignState(0, 0, 0, 1, [], null) { Streak = [trick], KeptTrick = trick },
                Samples.Catalog,
                Samples.Balance);
            home.StartRun(GoblinVariantId.SNEAK, 1, seed);
            var run = new HeadlessRun(Samples.Catalog, Samples.Balance, home);
            new AutoPlayer(run, Samples.Catalog, Samples.Balance).PlayToEnd();
            var replay = Replay.FromJson(run.ToReplay().ToJson());
            if (replay.Actions.Any(action => trick switch
            {
                TrickId.JUNK_THROWER => action is ThrowJunk,
                TrickId.SNUFF_DART => action is SnuffLight,
                TrickId.LOUD_MOUTH => action is ThrowVoice,
                TrickId.SECOND_BASKET => action is SendBasket,
                _ => action is Bribe { Pay: BribeKind.FREE },
            }))
            {
                Assert.True(replay.Check(Samples.Catalog, Samples.Balance).Matches);
                return;
            }
        }
    }
}
