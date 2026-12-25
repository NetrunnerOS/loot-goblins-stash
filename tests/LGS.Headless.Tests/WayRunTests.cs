using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Headless.Tests;

/// <summary>Choosing a way down between floors, in runs that are recorded.</summary>
public sealed class WayRunTests
{
    [Fact]
    public void FirstTheTrick_ThenTheWay_ThenTheFloorOfThatWay()
    {
        var run = Second(1);
        Assert.Empty(run.Campaign.WayOffer);
        Assert.False(run.Do(new TakeWay(SquadId.USUAL_FOUR, MoodId.CALM)));
        Assert.True(run.Do(new PickTrick(run.Campaign.TrickOffer[0])));

        Assert.True(run.Choosing);
        Assert.Throws<InvalidOperationException>(() => run.Floor);
        var ways = run.Campaign.WayOffer;
        Assert.Equal(2, ways.Count);

        // The squad of one way with the mood of the other was not on offer.
        Assert.False(run.Do(new TakeWay(ways[0].Squad, ways[1].Mood)));
        Assert.False(run.Do(Go.Wait(10)));
        Assert.True(run.Do(new TakeWay(ways[1].Squad, ways[1].Mood)));

        Assert.False(run.Choosing);
        Assert.Equal(ways[1], run.Trip!.Way);
        Assert.Equal(ways[1].Mood, run.Floor.Dungeon.Mood);
        Assert.False(run.Do(new TakeWay(ways[0].Squad, ways[0].Mood)));
        Assert.True(run.Do(Go.Wait(10)));
        Assert.True(Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Fact]
    public void OnTheFirstTrip_NoWayIsOffered()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1));
        Assert.True(run.Do(new PickTrick(run.Campaign.TrickOffer[0])));
        Assert.False(run.Choosing);
        Assert.Equal(MoodId.CALM, run.Floor.Dungeon.Mood);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheTestPlayer_TakesAWayOnEveryFloor_AndTheRunReplays(bool danger)
    {
        for (var seed = 1; seed <= 3; seed++)
        {
            var taken = new List<Way>();
            var run = Second(seed);
            new AutoPlayer(run, Samples.Catalog, Samples.Balance, takeWay: ways =>
            {
                taken.Add(ways[danger ? 1 : 0]);
                return taken[^1];
            }).PlayToEnd();

            Assert.NotNull(run.Result);
            Assert.InRange(taken.Count, 1, 3);
            Assert.All(taken, way => Assert.Equal(danger, way.Prize is not null));
            Assert.True(Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance).Matches);
        }
    }

    [Fact]
    public void WithTheDumbwaiterBroken_TheTestPlayerGoesDown()
    {
        for (var seed = 1; ; seed++)
        {
            Assert.True(seed < 60);
            var run = Second(seed);
            var broken = new List<int>();
            new AutoPlayer(run, Samples.Catalog, Samples.Balance, takeWay: ways =>
            {
                var way = ways.FirstOrDefault(way => way.Mood == MoodId.NO_WAY_HOME);
                if (way is not null)
                {
                    broken.Add(run.Trip!.Floor);
                }

                return way ?? ways[0];
            }).PlayToEnd();
            if (broken.Count > 0 && run.Result!.End != RunEnd.CAUGHT)
            {
                // Nobody goes home from the floor where the dumbwaiter is broken.
                Assert.True(run.Floor.Dungeon.FloorNumber > broken[^1]);
                return;
            }
        }
    }

    private static HeadlessRun Second(int seed) =>
        new(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 3, seed) { TripsBefore = 1 });
}
