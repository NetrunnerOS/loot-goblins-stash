using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.Headless.Tests;

/// <summary>
/// A player who sneaks after the heroes, or fetches broken loot, and tries every trick there is. It checks that
/// nothing breaks, that no item is ever in two places, and that a recording of it all replays exactly.
/// </summary>
public sealed class PerkRunTests
{
    private const int TicksPerFloor = 150 * HeadlessRun.TicksPerSecond;

    /// <summary>A bit longer than any trick or pick-up takes.</summary>
    private const int TrickTicks = HeadlessRun.TicksPerSecond * 11 / 10;

    private const int StepTicks = HeadlessRun.TicksPerSecond / 5;

    [Theory]
    [InlineData(GoblinVariantId.SNEAK, 2, 3, 5, 23, 25)]
    [InlineData(GoblinVariantId.HOARDER, 10, 11, 12, 25, 28)]
    [InlineData(GoblinVariantId.ALCHEMIST, 15, 16, 24, 27, 28)]
    [InlineData(GoblinVariantId.PRY_RAT, 20, 22, 23, 25, 28)]
    public void Tricks_ReplayExactly_AndNeverDuplicateLoot(GoblinVariantId goblin, params int[] perks)
    {
        var done = new HashSet<Type>();
        for (var seed = 1; seed <= 3; seed++)
        {
            var run = Play(new RunSetup(goblin, 1, seed) { Perks = perks }, done);
            var check = Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance);
            Assert.True(check.Matches, $"seed {seed} differs after {check.DifferentAfterSeconds} s.");
            Assert.Equal(
                JsonSerializer.Serialize(run.Campaign.ToState(), LgsJson.Options),
                JsonSerializer.Serialize(check.Stage.Campaign.ToState(), LgsJson.Options));
        }

        Type[] expected = goblin switch
        {
            GoblinVariantId.SNEAK => [typeof(Steal), typeof(SnuffLight), typeof(PlayDead)],
            GoblinVariantId.ALCHEMIST => [typeof(Crush)],
            _ => [typeof(PlayDead)],
        };
        Assert.All(expected, action => Assert.Contains(action, done));
    }

    private static HeadlessRun Play(RunSetup setup, HashSet<Type> done)
    {
        var random = new RandomStream(setup.Seed, "tricks");
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, setup).Enter();
        for (var start = 0; run.Result is null && run.Ticks < 3 * TicksPerFloor;)
        {
            foreach (var trick in new PlayerAction[] { new SnuffLight(), new Steal(), new PlayDead() })
            {
                if (run.Result is null && (trick is not PlayDead || random.NextDouble() < 0.05) && run.Do(trick))
                {
                    done.Add(trick.GetType());
                    run.Do(Go.Wait(trick is SnuffLight ? 1 : TrickTicks));
                }
            }

            if (run.Result is null)
            {
                PackOrCrush(run, random, done);
            }

            if (run.Result is null)
            {
                Follow(run, random);
                CheckLoot(run);
            }

            if (run.Result is null && run.Ticks - start > TicksPerFloor)
            {
                run.Do(new Leave(FloorExit.DOWN));
                run.Enter();
                start = run.Ticks;
            }
        }

        return run;
    }

    private static void PackOrCrush(HeadlessRun run, RandomStream random, HashSet<Type> done)
    {
        var trip = run.Campaign.Run!;
        foreach (var item in trip.Sack.Items)
        {
            if (run.Do(new Crush(item.Instance.InstanceId)))
            {
                done.Add(typeof(Crush));
                run.Do(Go.Wait(TrickTicks));
                return;
            }
        }

        foreach (var loot in run.Play.Goblin.LootInReach)
        {
            if (random.NextDouble() < 0.5 && trip.Sack.FindPlace(loot.Item) is { } place)
            {
                run.Do(new PickUp(loot.Item.InstanceId, place.Area, place.Origin.X, place.Origin.Y, place.Rotation));
                run.Do(Go.Wait(TrickTicks));
                return;
            }
        }
    }

    /// <summary>To loot it can crush, or up to a hero who is busy, or anywhere at all.</summary>
    private static void Follow(HeadlessRun run, RandomStream random)
    {
        var at = run.Play.Goblin.Position;
        var trip = run.Campaign.Run!;
        var heroes = run.Play.Squads
            .SelectMany(squad => squad.Heroes.Select(hero => (Squad: squad, Hero: hero)))
            .Where(entry => !entry.Hero.Fallen && !entry.Hero.Gone)
            .OrderBy(entry => entry.Hero.Position.DistanceTo(at)).ToArray();
        var nearest = heroes.Select(entry => entry.Hero.Position.DistanceTo(at)).FirstOrDefault(double.PositiveInfinity);
        var busy = heroes.FirstOrDefault(entry =>
            entry.Squad.IsBusy(entry.Hero) && entry.Hero.Carried.Count > 0 && !entry.Hero.Robbed).Hero;
        if (trip.Perks.Has(PerkIds.VelvetFingers) && busy is null && nearest < 18)
        {
            run.Do(Go.Wait(StepTicks));
            return;
        }

        var goal = trip.Perks.Has(PerkIds.VolatileRecycling)
            ? run.Floor.Contents.Loot
                .Where(loot => loot.Item.Condition == ConditionTier.SHATTERED && !trip.Taken.Contains(loot.Item.InstanceId))
                .Select(loot => (WorldPoint?)WorldPoint.MiddleOf(loot.Tile))
                .MinBy(spot => spot!.Value.DistanceTo(at))
            : null;
        goal ??= (busy ?? heroes.FirstOrDefault().Hero)?.Position;
        var path = goal is null || random.NextDouble() < 0.02
            ? []
            : new HeroMap(run.Floor.Dungeon).FindPath(at, goal.Value).ToList();

        // The path starts at the nearest corner, which may be a step back.
        if (path.Count > 1 && at.DistanceTo(path[1]) <= path[0].DistanceTo(path[1]) + 0.01)
        {
            path.RemoveAt(0);
        }

        var ahead = path.FirstOrDefault(spot => spot.DistanceTo(at) > 0.5, new WorldPoint(
            at.X + random.NextDouble() - 0.5, at.Y + random.NextDouble() - 0.5));
        run.Do(new Go(ahead.X - at.X, ahead.Y - at.Y, nearest < 20 ? Stance.CROUCH : Stance.SPRINT, StepTicks));
    }

    private static void CheckLoot(HeadlessRun run)
    {
        if (run.Campaign.Run is not { } trip)
        {
            return;
        }

        var ids = trip.Sack.Items.Select(item => item.Instance.InstanceId)
            .Concat(trip.Dropped.Select(dropped => dropped.Item.InstanceId))
            .Concat(run.Play.Squads.SelectMany(squad => squad.Heroes).SelectMany(hero => hero.Carried).Select(item => item.InstanceId))
            .ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
    }
}
