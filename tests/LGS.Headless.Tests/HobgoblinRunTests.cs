using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;

namespace LGS.Headless.Tests;

/// <summary>Whole runs with the Hobgoblin, by a test player who knocks out, robs and parries.</summary>
public sealed class HobgoblinRunTests
{
    private const int MostRuns = 25;

    [Fact]
    public void BothMovesAndRobbing_HappenInRuns_AndReplayExactly()
    {
        var (knockOuts, robberies, parries) = (0, 0, 0);
        for (var seed = 1; knockOuts == 0 || robberies == 0 || parries == 0; seed++)
        {
            Assert.True(seed <= MostRuns, $"{knockOuts} knock-outs, {robberies} robberies and {parries} parries in {MostRuns} runs.");
            var run = Armed(seed);
            new AutoPlayer(run, Samples.Catalog, Samples.Balance).PlayToEnd();
            var replay = Replay.FromJson(run.ToReplay().ToJson());
            var check = replay.Check(Samples.Catalog, Samples.Balance);
            Assert.True(check.Matches, $"seed {seed} differs after {check.DifferentAfterSeconds} s.");
            var more = WhatHappens(Armed(seed), replay.Actions);
            (knockOuts, robberies, parries) = (knockOuts + more.KnockOuts, robberies + more.Robberies, parries + more.Parries);
        }
    }

    [Fact]
    public void OtherGoblins_CannotStrike()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1)).Enter();

        Assert.False(run.Do(new Strike()));
        Assert.Equal(StrikeResult.NOT_THIS_GOBLIN, run.Play.Moves.Check().Result);
    }

    /// <summary>With the Sap-Cudgel, because it is the Vanguard who carries loot, and a buckler.</summary>
    private static HeadlessRun Armed(long seed)
    {
        ItemInstance[] gear = [new("cudgel", GearIds.SapCudgel), new("buckler", GearIds.OakBuckler)];
        var home = new Campaign(
            new CampaignState(0, 0, 0, 1, gear, null) { Unlocked = [GoblinVariantId.HOBGOBLIN] }, Samples.Catalog, Samples.Balance);
        home.StartRun(GoblinVariantId.HOBGOBLIN, 1, seed, home.FindRoom(GoblinVariantId.HOBGOBLIN, [.. gear.Select(item => item.InstanceId)]));
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, home);
        Assert.Equal(2, run.Trip!.Sack.Held.Count());
        return run;
    }

    /// <summary>Does the same again, and counts. Nothing may ever be in two places.</summary>
    private static (int KnockOuts, int Robberies, int Parries) WhatHappens(HeadlessRun run, IReadOnlyList<PlayerAction> actions)
    {
        var (knockOuts, robberies, parries) = (0, 0, 0);
        foreach (var action in actions)
        {
            var playing = !run.Choosing;
            var next = action is Strike ? run.Play.Moves.Check().Result : StrikeResult.NOBODY;
            var stolen = playing ? run.Play.Tricks.Stolen : null;
            if (!run.Do(action) || run.Result is not null || run.Choosing)
            {
                continue;
            }

            knockOuts += next == StrikeResult.KNOCK_OUT ? 1 : 0;
            parries += action is Go && run.Play.Moves.JustParried is not null ? 1 : 0;
            if (run.Play.Tricks.Stolen is { } loot && loot != stolen)
            {
                robberies++;
                var places = run.Trip!.Sack.Items.Select(item => item.Instance.InstanceId)
                    .Concat(run.Trip.Dropped.Select(dropped => dropped.Item.InstanceId))
                    .Concat(run.Play.Squads.SelectMany(squad => squad.Heroes).SelectMany(hero => hero.Carried).Select(item => item.InstanceId));
                Assert.Single(places, id => id == loot.InstanceId);
            }
        }

        return (knockOuts, robberies, parries);
    }
}
