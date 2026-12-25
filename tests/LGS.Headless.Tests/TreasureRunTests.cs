using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Headless.Tests;

/// <summary>Gifts and sales to the monsters of generated floors, recorded and replayed.</summary>
public sealed class TreasureRunTests
{
    private const string Mine = "mine";

    [Fact]
    public void SellingACrossbow_IsRecorded() => Check(
        DenizenId.TRAPSMITH, 1, TreasureIds.SnappedCrossbow, (_, monster) => new SellTo(monster, Mine), run => run.Campaign.GoldGP > 0);

    [Fact]
    public void SendingSkeletonsWithTheWand_IsRecorded() => Check(
        DenizenId.SKELETON_CREW,
        7,
        TreasureIds.RibWand,
        (_, monster) => new Bribe(monster, MonsterDeal.ATTACK_HEROES, BribeKind.WAND),
        run => run.Play.Monsters.Any(monster => monster.Mood == MonsterMood.ATTACKING) && !run.Play.WandReady);

    [Fact]
    public void SendingOrcsWithAHelm_IsRecorded() => Check(
        DenizenId.ORC_BRUISER,
        1,
        SupplyIds.TrophyHelm,
        (_, monster) => new Bribe(monster, MonsterDeal.ATTACK_HEROES, BribeKind.ITEM, Mine),
        run => run.Play.Monsters.Any(monster => monster.Mood == MonsterMood.ATTACKING));

    [Fact]
    public void PuttingAnOozeToSleep_IsRecorded() => Check(
        DenizenId.CRUCIBLE_OOZE,
        1,
        SupplyIds.LockAcid,
        (run, monster) => new Use(Mine, run.Play.Monsters[monster].Position.X, run.Play.Monsters[monster].Position.Y),
        run => run.Play.Monsters.Any(monster => monster.Mood == MonsterMood.ASLEEP));

    [Fact]
    public void GivingBarnabyJerky_IsRecorded() => Check(
        DenizenId.BARNABY,
        1,
        SupplyIds.TongueJerky,
        (_, _) => new GiveJerky(Mine),
        run => run.Campaign.ToState().Run!.Restocks == 1);

    private static void Check(
        DenizenId id, int floor, string item, Func<HeadlessRun, int, PlayerAction> action, Predicate<HeadlessRun> worked)
    {
        var run = NextTo(id, (floor + 2) / 3, item);
        var monster = run.Play.Monsters.Select((monster, index) => (monster, index))
            .FirstOrDefault(entry => entry.monster.Def.Id == id).index;
        Assert.True(run.Do(action(run, monster)));
        Assert.True(worked(run));
        run.Do(Go.Wait(10 * HeadlessRun.TicksPerSecond));
        var check = Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance);
        Assert.True(check.Matches);
        Assert.Equal(run.Campaign.GoldGP, check.Stage.Campaign.GoldGP);
    }

    /// <summary>The first run of a theme with this creature on its first floor, with the goblin close to it.</summary>
    private static HeadlessRun NextTo(DenizenId id, int theme, string item)
    {
        for (var seed = 1; seed <= 200; seed++)
        {
            var campaign = new Campaign(new CampaignState(0, 0, 3, 1, [], null) { Trips = 0 }, Samples.Catalog, Samples.Balance);
            var trip = campaign.StartRun(GoblinVariantId.SNEAK, theme, seed);
            var floor = new HeadlessRun(Samples.Catalog, Samples.Balance, campaign).Enter().Floor;
            if (floor.Population.Denizens.FirstOrDefault(denizen => denizen.Id == id) is not { } there)
            {
                continue;
            }

            var mine = new ItemInstance(Mine, item);
            var place = trip.Sack.FindPlace(mine)!;
            Assert.Equal(SackResult.OK, trip.Take(mine, place.Area, place.Origin, place.Rotation));
            var at = WorldPoint.MiddleOf(there.Tile);
            var map = new HeroMap(floor.Dungeon);
            var spot = floor.Dungeon.AllRooms.Single(room => room.Index == there.RoomIndex).Floor.Select(WorldPoint.MiddleOf)
                .Where(spot => map.CanSee(spot, at) && spot.DistanceTo(at) is >= 1.5 and <= 3)
                .OrderBy(spot => spot.X).ThenBy(spot => spot.Y)
                .First();
            var squad = new HeroSquad(floor.Dungeon, Samples.Catalog.Heroes, 1, Samples.Balance).Snapshot();
            trip.KeepFloor(new FloorState([squad], new HuntedGoblin(spot, new Stamina(100, 5, false))));
            return new HeadlessRun(Samples.Catalog, Samples.Balance, campaign);
        }

        throw new InvalidOperationException($"No {id} found.");
    }
}
