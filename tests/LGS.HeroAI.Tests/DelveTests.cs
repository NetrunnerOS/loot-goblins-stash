using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.HeroAI.Tests;

/// <summary>Fights, loot, rests and leaving, on the straight floor: room 0 is at 10 m, room 1 at 50 m.</summary>
public sealed class DelveTests
{
    private static readonly ItemInstance Sword = new("sword", "020");

    [Fact]
    public void AFight_StopsTheSquadFor30Seconds_AndHurtsThem()
    {
        var world = new World { Monsters = { [0] = new WorldPoint(16, 6) } };
        var squad = Squad(world);

        squad.Run(29);
        Assert.Equal(0, squad.ProgressM);
        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.COMBAT_ENGAGED, squad.StateOf(hero)));
        squad.Run(1.5);

        Assert.Equal(HeroState.DELVE, squad.Activity);
        Assert.Empty(world.Monsters);
        Assert.Equal(6 * 25, squad.Heroes.Sum(hero => hero.MaxHealth - hero.Health));
    }

    [Fact]
    public void FightingHeroes_NoticeAGoblinHalfAsFast()
    {
        // Not exactly 2, because heroes who are not fighting walk closer.
        Assert.InRange(Meter(fighting: false) / Meter(fighting: true), 2, 2.2);

        static double Meter(bool fighting)
        {
            var world = new World();
            if (fighting)
            {
                world.Monsters[0] = new WorldPoint(18, 6);
            }

            var squad = Squad(world, Samples.WithTuning(("detection.decayPerSecond", 0)));
            squad.Run(0.1);
            var before = squad.Heroes[0].Meter;
            squad.Run(0.1, Samples.Standing(20, 6));
            return squad.Heroes[0].Meter - before;
        }
    }

    [Fact]
    public void AFight_IsOver_OnceTheMonstersAreGone()
    {
        var world = new World { Monsters = { [0] = new WorldPoint(16, 6) } };
        var squad = Squad(world);
        squad.Run(1);
        Assert.Equal(HeroState.COMBAT_ENGAGED, squad.Activity);
        world.Monsters.Clear();
        squad.Run(0.1);

        // There is nothing to take here, so they walk on at once.
        Assert.Equal(HeroState.DELVE, squad.Activity);
        Assert.All(squad.Heroes, hero => Assert.Equal(hero.MaxHealth, hero.Health));
    }

    [Fact]
    public void OneHero_FetchesTheLoot_AndTheSquadWalksOnAndLeavesWithIt()
    {
        var world = new World { Loot = { [0] = new HeroLoot(Sword, new GridPoint(8, 4)) } };
        var squad = Squad(world);

        squad.Run(3);
        Assert.Equal(HeroState.LOOT, squad.Activity);
        Assert.Equal(0, squad.ProgressM);
        squad.Run(5);

        Assert.Equal([Sword], squad.Heroes[0].Carried);
        Assert.Empty(world.Loot);
        Assert.True(squad.ProgressM > 0);
        squad.Run(30);
        Assert.True(squad.IsOver);
        Assert.All(squad.Heroes, hero => Assert.True(hero.Gone));
        Assert.Empty(world.Dropped);
    }

    [Fact]
    public void OnlyHeroesWhoFightOrRest_AreBusy()
    {
        var world = new World { Monsters = { [0] = new WorldPoint(16, 6) } };
        var squad = Squad(world);
        Assert.DoesNotContain(squad.Heroes, squad.IsBusy);
        squad.Run(1);
        Assert.All(squad.Heroes, hero => Assert.True(squad.IsBusy(hero)));

        // One who has noticed something is not, and neither is one who has fallen.
        (squad.Heroes[1].Meter, squad.Heroes[1].LastKnown) = (50, new WorldPoint(12, 6));
        squad.Hurt(squad.Heroes[2], 9999);
        squad.Run(0.1);
        Assert.Equal([true, false, false, true], squad.Heroes.Select(squad.IsBusy));

        // Bribed monsters keep even a suspicious hero busy, but not a hunter.
        world.Held = _ => true;
        Assert.Equal([true, true, false, true], squad.Heroes.Select(squad.IsBusy));
        squad.KnockOver(squad.Heroes[1], new WorldPoint(12, 6), 1, null);
        Assert.False(squad.IsBusy(squad.Heroes[1]));
    }

    [Fact]
    public void ARobbedHero_LosesTheItem_AndStaysRobbedAfterALoad()
    {
        var world = new World { Loot = { [0] = new HeroLoot(Sword, new GridPoint(8, 4)) } };
        var squad = Squad(world);
        squad.Run(8);
        var hero = squad.Heroes[0];

        squad.Rob(hero, Sword);

        Assert.Empty(hero.Carried);
        Assert.Empty(world.Dropped);
        Assert.Throws<ArgumentException>(() => squad.Rob(hero, Sword));
        Assert.Equal([true, false, false, false], squad.Snapshot().Heroes.Select(saved => saved.Robbed));
        squad = new HeroSquad(Samples.Straight, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance, world);
        Assert.True(squad.Heroes[0].Robbed);
    }

    [Fact]
    public void AHeroRunOver_DropsTheirLoot_StaysDown_AndThenHunts()
    {
        var world = new World { Loot = { [0] = new HeroLoot(Sword, new GridPoint(8, 4)) } };
        var squad = Squad(world);
        squad.Run(8);
        var hero = squad.Heroes[0];
        var at = hero.Position;

        squad.KnockOver(hero, at, 3, Sword);

        Assert.Equal(new DroppedItem(Sword, at.Tile), Assert.Single(world.Dropped));
        Assert.Empty(hero.Carried);
        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(hero));
        squad.Run(2.9, Samples.Standing(at.X + 8, at.Y));
        Assert.Equal(at, hero.Position);
        squad.Run(0.5, Samples.Standing(at.X + 8, at.Y));
        Assert.NotEqual(at, hero.Position);
    }

    [Fact]
    public void LootTheGoblinTakesFirst_IsLeftAlone()
    {
        var world = new World { Loot = { [0] = new HeroLoot(Sword, new GridPoint(8, 4)) } };
        var squad = Squad(world);
        squad.Run(1);
        world.Loot.Clear();
        squad.Run(5);

        Assert.All(squad.Heroes, hero => Assert.Empty(hero.Carried));
        Assert.True(squad.ProgressM > 0);
    }

    [Fact]
    public void AtTheCamp_AHurtSquadRests_WithOneHeroOnWatch()
    {
        var squad = Squad(new World(), camp: true);
        squad.Get(HeroClassId.MAGE).Health = 41;
        squad.Get(HeroClassId.ROGUE).Health = 60;
        squad.Run(1);
        Assert.Equal(HeroState.CAMP_RECOVERY, squad.Activity);

        // Only the Vanguard looks around.
        for (var i = 0; i < 30 && squad.State(HeroClassId.VANGUARD) == HeroState.CAMP_RECOVERY; i++)
        {
            squad.Step(Samples.Tick * 3, Samples.Standing(16, 6));
            Assert.Equal(0, squad.Get(HeroClassId.ROGUE).Meter * (squad.State(HeroClassId.ROGUE) == HeroState.CAMP_RECOVERY ? 1 : 0));
        }

        Assert.True(squad.Get(HeroClassId.VANGUARD).Meter > 0);
        squad.Run(120);
        Assert.All(squad.Heroes, hero => Assert.Equal(hero.MaxHealth, hero.Health));
    }

    [Fact]
    public void AStench_DrivesTheSquadOutOfItsCamp_UntilItIsGone()
    {
        // The second room is the camp, so that there is somewhere to go.
        var squad = new HeroSquad(
            Samples.Straight with
            {
                Rooms = [Samples.Straight.Rooms[0], Samples.Straight.Rooms[1] with { Archetype = RoomArchetypeId.CAMP_ALCOVE }],
            },
            Samples.Catalog.Heroes,
            1,
            Samples.Balance,
            world: new World());
        squad.Get(HeroClassId.MAGE).Health = 20;
        while (squad.CampingIn is null)
        {
            squad.Step(Samples.Tick, null);
        }

        squad.Run(2);
        var health = squad.Get(HeroClassId.MAGE).Health;
        Assert.Equal(1, squad.CampingIn);
        Assert.True(squad.IsBusy(squad.Get(HeroClassId.ROGUE)));

        squad.CampStinks = true;
        squad.Run(15);
        Assert.All(squad.Heroes, hero => Assert.True(hero.Position.X <= 40));
        Assert.Equal(health, squad.Get(HeroClassId.MAGE).Health);
        Assert.False(squad.IsBusy(squad.Get(HeroClassId.ROGUE)));

        squad.CampStinks = false;
        squad.Run(10);
        Assert.Equal(1, squad.CampingIn);
        Assert.True(squad.IsBusy(squad.Get(HeroClassId.ROGUE)));
        Assert.Equal(50, squad.Heroes[0].Position.X, 6);
    }

    [Fact]
    public void AtTheCamp_NobodyRests_AboveSixtyPercent_AndNobodyHealsWithoutTheCleric()
    {
        var fit = Squad(new World(), camp: true);
        fit.Get(HeroClassId.MAGE).Health = 42;
        fit.Run(1);
        Assert.Equal(HeroState.DELVE, fit.Activity);

        var alone = Squad(new World(), camp: true);
        alone.Get(HeroClassId.CLERIC).Health = 0;
        alone.Get(HeroClassId.MAGE).Health = 5;
        alone.Run(61);
        Assert.Equal(HeroState.DELVE, alone.Activity);
        Assert.Equal(5, alone.Get(HeroClassId.MAGE).Health);
    }

    [Fact]
    public void AFallenHero_LeavesTheirLoot_AndAtTheSecondTheRestDropTheirsAndRun()
    {
        var world = new World();
        var squad = Squad(world);
        squad.Run(5);
        foreach (var hero in squad.Heroes)
        {
            hero.Health = 1;
            hero.Loot.Add(new ItemInstance(hero.Def.Id.ToString(), "002"));
        }

        var body = squad.Heroes[3].Position;
        squad.Stab(body);
        Assert.Equal([new DroppedItem(new ItemInstance("CLERIC", "002"), body.Tile)], world.Dropped);
        Assert.NotEqual(HeroState.PANIC, squad.Activity);

        squad.Stab(squad.Heroes[2].Position);
        Assert.Equal(4, world.Dropped.Count);
        Assert.Equal(HeroState.PANIC, squad.State(HeroClassId.VANGUARD));

        // Too scared to notice anything.
        squad.Hear(body, 30);
        Assert.Empty(squad.Step(Samples.Tick, Samples.Standing(squad.Heroes[0].Position.X, 6), known: true));
        Assert.False(squad.IsHunting);
        squad.Run(10);
        Assert.True(squad.IsOver);
        Assert.Equal(new WorldPoint(10, 6), squad.Heroes[0].Position);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(33)]
    [InlineData(60)]
    public void AReloadedSquad_FinishesTheFloorTheSame(double seconds)
    {
        var (first, second) = (NewWorld(), NewWorld());
        var squad = Squad(first, camp: true);
        var other = Squad(second, camp: true);
        squad.Run(seconds);
        other.Run(seconds);

        var loaded = new HeroSquad(Dungeon(camp: true), Samples.Catalog.Heroes, other.Snapshot(), Samples.Balance, second);
        squad.Run(200);
        loaded.Run(200);

        Assert.True(squad.IsOver);
        Assert.True(loaded.IsOver);
        Assert.Equal(squad.Heroes.Select(hero => (hero.Health, hero.Loot.Count)), loaded.Heroes.Select(hero => (hero.Health, hero.Loot.Count)));

        static World NewWorld() => new()
        {
            Monsters = { [0] = new WorldPoint(16, 6), [1] = new WorldPoint(56, 6) },
            Loot = { [0] = new HeroLoot(Sword, new GridPoint(8, 4)) },
        };
    }

    [Fact]
    public void ASearchingSquad_AlsoVisitsSideRooms_AndNeverLeaves()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var dungeon = Samples.Generate(5, seed);
            var squad = new HeroSquad(dungeon, Samples.Catalog.Heroes, 3, Samples.Balance, searching: true);
            var visited = new HashSet<int>();
            for (var time = 0.0; squad.ProgressM < squad.RouteLengthM; time += Samples.Tick)
            {
                Assert.True(time < 800);
                squad.Step(Samples.Tick, null);
                visited.UnionWith(dungeon.Rooms.Concat(dungeon.Branches)
                    .Where(room => room.Contains(squad.Heroes[0].Position.Tile)).Select(room => room.Index));
            }

            squad.Run(5);
            Assert.Equal(dungeon.Rooms.Count + dungeon.Branches.Count, visited.Count);
            Assert.False(squad.IsOver);
        }
    }

    [Fact]
    public void WhenItIsKnown_EveryHeroHunts_FromAnywhere()
    {
        var squad = Samples.Squad();
        squad.Step(Samples.Tick, Samples.Standing(56, 2), known: true);

        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(hero)));
        var hits = 0;
        for (var i = 0; i < 250; i++)
        {
            hits += squad.Step(Samples.Tick, Samples.Standing(56, 2), known: true).Count;
        }

        Assert.True(hits > 10);
    }

    private static HeroSquad Squad(World world, LGS.Core.Data.Tuning? tuning = null, bool camp = false) =>
        new(Dungeon(camp), Samples.Catalog.Heroes, 1, tuning ?? Samples.Balance, world: world);

    private static Dungeon Dungeon(bool camp) => camp
        ? Samples.Straight with
        {
            Rooms = [Samples.Straight.Rooms[0] with { Archetype = RoomArchetypeId.CAMP_ALCOVE }, Samples.Straight.Rooms[1]],
        }
        : Samples.Straight;

    private sealed class World : IHeroWorld
    {
        public Dictionary<int, WorldPoint> Monsters { get; } = [];

        public Dictionary<int, HeroLoot> Loot { get; } = [];

        public List<DroppedItem> Dropped { get; } = [];

        public Func<WorldPoint, bool>? Held { get; set; }

        public WorldPoint? MonstersIn(int room) => Monsters.TryGetValue(room, out var spot) ? spot : null;

        public bool IsHeld(WorldPoint hero) => Held?.Invoke(hero) == true;

        public void Beat(int room) => Monsters.Remove(room);

        public HeroLoot? BestLootIn(int room) => Loot.GetValueOrDefault(room);

        public void Take(ItemInstance item) => Loot.Remove(Loot.Single(entry => entry.Value.Item == item).Key);

        public void Drop(ItemInstance item, GridPoint tile) => Dropped.Add(new DroppedItem(item, tile));
    }
}
