using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.Headless.Tests;

/// <summary>
/// A player with a sack full of supplies, who walks at the heroes and uses everything at random. It checks that nothing
/// breaks, that a save loses nothing, and that a recording of it all replays exactly.
/// </summary>
public sealed class SupplyRunTests
{
    private const int MostTicks = 150 * HeadlessRun.TicksPerSecond;

    [Fact]
    public void Supplies_ReplayExactly_AndKeepEveryoneOnTheFloor()
    {
        var used = new HashSet<string>();
        for (var seed = 1; seed <= 18; seed++)
        {
            var run = Play((GoblinVariantId)(seed % 4), seed, used);
            var check = Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance);
            Assert.True(check.Matches, $"seed {seed} differs after {check.DifferentAfterSeconds} s.");
            Assert.Equal(Json(run.Campaign.ToState()), Json(check.Stage.Campaign.ToState()));
        }

        // The moss only works on a poisoned goblin, which few of them stay for long, and acid only near an Ooze.
        Assert.Empty(Samples.Catalog.Items.Keys.Where(IsSupply).Except(used).Except([SupplyIds.AntivenomMoss, SupplyIds.LockAcid]));
    }

    private static bool IsSupply(string id) => FoodRules.IsFood(id) || Supplies.IsThrown(id) || Supplies.IsPutOn(id) ||
        Supplies.IsUsedInPlace(id) || id is SupplyIds.EffigyHex or TreasureIds.RoyalWrit;

    private static HeadlessRun Play(GoblinVariantId goblin, int seed, HashSet<string> used)
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 1, [], null) { Unlocked = [goblin] }, Samples.Catalog, Samples.Balance);
        var trip = campaign.StartRun(goblin, 1, seed);
        var supplies = Samples.Catalog.Items.Keys.Where(IsSupply).Order().Concat(["068", "002", "002", "068"]).ToArray();
        for (var i = 0; i < supplies.Length; i++)
        {
            var item = new ItemInstance($"mine{i}", supplies[(i + (5 * seed)) % supplies.Length]);
            if (trip.Sack.FindPlace(item) is { } place)
            {
                Assert.Equal(SackResult.OK, trip.Take(item, place.Area, place.Origin, place.Rotation));
            }
        }

        campaign.Hurt(20, new TaxStatus());
        trip.Poison(8);
        var random = new RandomStream(seed, "supplies");
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, campaign).Enter();
        while (run.Result is null && run.Ticks < MostTicks)
        {
            var carried = trip.Sack.Items.ToArray();
            if (carried.Length > 0 && random.NextDouble() < 0.3)
            {
                UseSomething(run, carried[random.Next(0, carried.Length - 1)], carried, random, used);
            }

            if (run.Result is null)
            {
                Walk(run, random);
            }

            Check(run);
        }

        return run;
    }

    private static void UseSomething(
        HeadlessRun run, SackItem item, SackItem[] carried, RandomStream random, HashSet<string> used)
    {
        var id = item.Instance.InstanceId;
        var at = Nearest(run)?.Position ?? run.Play.Goblin.Position;
        var other = carried[random.Next(0, carried.Length - 1)].Instance.InstanceId;
        var done = run.Do(new UseOn(id, other)) || run.Do(new Use(id, at.X, at.Y)) ||
            run.Do(new CastHex(id, (HexKind)random.Next(0, 2))) || (item.Def.Id == TreasureIds.RoyalWrit && run.Do(new Drop(id)));
        if (!done && run.Do(new Consume(id)))
        {
            run.Do(Go.Wait(HeadlessRun.TicksPerSecond + 1));
            done = true;
        }

        if (done)
        {
            used.Add(item.Def.Id);
        }
    }

    private static void Walk(HeadlessRun run, RandomStream random)
    {
        var from = run.Play.Goblin.Position;
        var ahead = Nearest(run) is { } hero && random.NextDouble() < 0.8
            ? new HeroMap(run.Floor.Dungeon).FindPath(from, hero.Position).FirstOrDefault(spot => spot.DistanceTo(from) > 1.5, from)
            : from;
        var aside = (X: random.Next(-1, 1), Y: random.Next(-1, 1));
        run.Do(ahead == from
            ? new Go(aside.X, aside.Y, Stance.WALK, HeadlessRun.TicksPerSecond / 2)
            : new Go(ahead.X - from.X, ahead.Y - from.Y, random.NextDouble() < 0.3 ? Stance.SPRINT : Stance.WALK, HeadlessRun.TicksPerSecond / 2));
    }

    private static void Check(HeadlessRun run)
    {
        if (run.Campaign.Run is not { } trip)
        {
            return;
        }

        var map = new HeroMap(run.Floor.Dungeon);
        Assert.InRange(trip.Hp, 1, Samples.Catalog.GoblinVariants[trip.Goblin].HpMax);
        Assert.InRange(run.Play.Goblin.Stamina.Value, 0, 100);
        Assert.All(run.Play.Squads.SelectMany(squad => squad.Heroes), hero => Assert.True(map.CanSee(hero.Position, hero.Position)));
        Assert.All(run.Play.Supplies.Hazards, hazard => Assert.True(run.Play.Goblin.Map.CanSee(hazard.At, hazard.At)));
        var loaded = new Campaign(
            JsonSerializer.Deserialize<CampaignState>(Json(run.Campaign.ToState()), LgsJson.Options)!, Samples.Catalog, Samples.Balance);
        Assert.Equal(Json(run.Campaign.ToState()), Json(loaded.ToState()));
    }

    private static Hero? Nearest(HeadlessRun run) => run.Play.Squads.SelectMany(squad => squad.Heroes)
        .Where(hero => !hero.Fallen && !hero.Gone)
        .MinBy(hero => hero.Position.DistanceTo(run.Play.Goblin.Position));

    private static string Json(object value) => JsonSerializer.Serialize(value, LgsJson.Options);
}
