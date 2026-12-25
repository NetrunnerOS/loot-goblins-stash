using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.HeroAI.Tests;

/// <summary>What sets each kind of squad apart, on the straight floor: room 0 is at 10 m, room 1 at 50 m.</summary>
public sealed class SquadTests
{
    [Fact]
    public void EverySquad_HasItsMembers_AndComesBackFromASave()
    {
        foreach (var def in WayRules.Squads)
        {
            var squad = Squad(def.Id);
            Assert.Equal(def.Id, squad.Squad);
            Assert.Equal(def.Members, squad.Heroes.Select(hero => hero.Def.Id));
            squad.Run(4);

            var saved = squad.Snapshot();
            Assert.Equal(def.Id, saved.Squad);
            var again = new HeroSquad(Samples.Straight, Samples.Catalog.Heroes, saved, Samples.Balance);
            Assert.Equal(def.Id, again.Squad);
            squad.Run(2);
            again.Run(2);
            Assert.Equal(squad.Heroes.Select(hero => hero.Position), again.Heroes.Select(hero => hero.Position));
        }
    }

    [Fact]
    public void Rookies_AreWeak_AndAllRunOnceOneFalls()
    {
        var usual = Squad(SquadId.USUAL_FOUR);
        var rookies = Squad(SquadId.ROOKIES);
        Assert.Equal(usual.Heroes[0].MaxHealth * 0.6, rookies.Heroes[0].MaxHealth, 0.5);

        usual.Hurt(usual.Heroes[0], 9999);
        rookies.Hurt(rookies.Heroes[0], 9999);
        usual.Run(0.2);
        rookies.Run(0.2);

        Assert.NotEqual(HeroState.PANIC, usual.Activity);
        Assert.Equal(HeroState.PANIC, rookies.Activity);
    }

    [Fact]
    public void GoldDiggers_WalkFaster_AndTakeUpToThreeThingsFromARoom()
    {
        var plain = Squad(SquadId.USUAL_FOUR);
        var hurried = Squad(SquadId.GOLD_DIGGERS);
        plain.Run(5);
        hurried.Run(5);
        Assert.Equal(plain.ProgressM * 1.35, hurried.ProgressM, 0.3);

        Assert.Equal(1, Taken(SquadId.USUAL_FOUR));
        Assert.Equal(3, Taken(SquadId.GOLD_DIGGERS));
        Assert.Equal(3, Taken(SquadId.GOLD_DIGGERS, reload: true));

        static int Taken(SquadId id, bool reload = false)
        {
            var room = new Room();
            var squad = Squad(id, room);
            for (var i = 0; i < 400 && squad.ProgressM < 20; i++)
            {
                squad.Run(0.1);
                if (reload && i % 17 == 0)
                {
                    squad = new HeroSquad(Samples.Straight, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance, room);
                }
            }

            Assert.True(squad.ProgressM >= 20);
            Assert.Equal(5, room.Loot.Count + squad.Heroes.Sum(hero => hero.Carried.Count));
            return squad.Heroes.Sum(hero => hero.Carried.Count);
        }
    }

    [Fact]
    public void QuietKnives_SpreadOut_WithoutALight_AndHearTwiceAsFar()
    {
        var knives = InTheSecondRoom(SquadId.QUIET_KNIVES);
        var usual = InTheSecondRoom(SquadId.USUAL_FOUR);
        Assert.Equal(3, Gap(knives), 0.5);
        knives.Run(8);
        usual.Run(8);
        Assert.Equal(8, Gap(knives), 0.5);
        Assert.Equal(2, Gap(usual), 0.5);
        Assert.Equal(TileLight.DARK, knives.LightAt(knives.Heroes[1].Position));
        Assert.Equal(TileLight.TORCHLIT, usual.LightAt(usual.Heroes[1].Position));

        // Just out of earshot for others.
        var noise = Ahead(usual.Heroes[0], 10.5);
        Assert.Equal(0, usual.Hear(noise, 10));
        Assert.DoesNotContain(usual.Heroes, hero => hero.Alert is not null);
        Assert.Equal(1, knives.Hear(Ahead(knives.Heroes[0], 19), 10));
        Assert.Equal(HeroState.INVESTIGATE, knives.Heroes[0].Alert);

        static HeroSquad InTheSecondRoom(SquadId id) =>
            new(Long, Samples.Catalog.Heroes, 1, Samples.Balance, startRoom: 1, squad: id);
        static double Gap(HeroSquad squad) => squad.Heroes[0].Position.DistanceTo(squad.Heroes[1].Position);
        static WorldPoint Ahead(Hero hero, double metres) => new(hero.Position.X + metres, hero.Position.Y);
    }

    [Fact]
    public void ALongLine_StartsNoFurtherBackThanOthers()
    {
        foreach (var id in Enum.GetValues<SquadId>())
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var dungeon = Samples.Generate(4, seed);
                var squad = new HeroSquad(dungeon, Samples.Catalog.Heroes, 1, Samples.Balance, startRoom: 1, squad: id);
                var entrance = WorldPoint.MiddleOf(dungeon.Rooms[0].Center);
                Assert.All(squad.Heroes, hero => Assert.True(hero.Position.DistanceTo(entrance) > 12));
                Assert.All(squad.Heroes, hero => Assert.False(dungeon.Rooms[0].Contains(hero.Position.Tile)));
            }
        }
    }

    [Theory]
    [InlineData(SquadId.USUAL_FOUR, true)]
    [InlineData(SquadId.VETERANS, true)]
    [InlineData(SquadId.QUIET_KNIVES, false)]
    [InlineData(SquadId.HOUND, false)]
    public void SomeSquads_WalkPastMonsters(SquadId id, bool fights)
    {
        var squad = Squad(id, new Room { Monsters = new WorldPoint(16, 6) });
        squad.Run(3);

        Assert.Equal(fights ? HeroState.COMBAT_ENGAGED : HeroState.DELVE, squad.Activity);
        Assert.Equal(fights, squad.ProgressM == 0);
    }

    [Fact]
    public void TheHound_WaitsAtTheEnd_WhereOthersLeave()
    {
        var room = new Room { InRoom = 1 };
        var hound = Squad(SquadId.HOUND, room);
        var usual = Squad(SquadId.USUAL_FOUR);
        hound.Run(60);
        usual.Run(60);

        Assert.True(usual.IsOver);
        Assert.False(hound.IsOver);
        Assert.Equal(HeroState.DELVE, hound.Activity);
        Assert.Equal(new WorldPoint(50, 6), hound.Heroes[0].Position);
        Assert.Single(hound.Heroes[0].Carried);
    }

    [Fact]
    public void TheHound_IsSlowerThanAWalk_WhileHeFollows()
    {
        var hound = Squad(SquadId.HOUND);
        var goblin = Samples.Standing(50, 6);
        hound.Step(Samples.Tick, goblin, known: true);
        Assert.Equal(HeroState.GOBLIN_HUNT, hound.Heroes[0].Alert);
        var before = hound.Heroes[0].Position;
        for (var i = 0; i < 50; i++)
        {
            hound.Step(Samples.Tick, goblin, known: true);
        }

        var speed = before.DistanceTo(hound.Heroes[0].Position) / 5;
        Assert.InRange(speed, 1.5, Samples.Balance.Value("movement.walkMetresPerSecond") - 0.5);
        Assert.True(hound.Heroes[0].ChaseMetresPerSecond > speed * 1.5);
    }

    [Fact]
    public void LightsAndWater_ChangeTheFloorForHeroes()
    {
        var bright = Samples.Straight with { Mood = MoodId.BRIGHT_LIGHTS };
        var flooded = Samples.Straight with { Mood = MoodId.FLOODED };
        Assert.Equal(TileLight.TORCHLIT, Samples.Squad(bright).LightAt(new WorldPoint(58, 2)));
        Assert.Equal(TileLight.DARK, Samples.Squad().LightAt(new WorldPoint(58, 2)));
        Assert.Equal(TileLight.DARK, Samples.Squad(bright).LightAt(new WorldPoint(35, 5)));

        // The corridor runs from 20 to 40 m, and the squad starts at 10 m.
        Assert.Equal(Seconds(Samples.Straight, 10), Seconds(flooded, 10), 0.3);
        Assert.Equal(Seconds(Samples.Straight, 30) + (20 / 2.8), Seconds(flooded, 30), 0.5);

        static double Seconds(Dungeon dungeon, double metres)
        {
            var squad = Samples.Squad(dungeon);
            var seconds = 0.0;
            for (; squad.ProgressM < metres; seconds += Samples.Tick)
            {
                Assert.True(seconds < 60);
                squad.Run(Samples.Tick);
            }

            return seconds;
        }
    }

    /// <summary>The straight floor with one more room at its end, 90 m along.</summary>
    private static readonly Dungeon Long = Samples.Straight with
    {
        Size = new GridFootprint(50, 6),
        Rooms =
        [
            .. Samples.Straight.Rooms,
            Samples.Straight.Rooms[1] with
            {
                Index = 2,
                Origin = new GridPoint(40, 0),
                Floor = Samples.Straight.Rooms[1].Floor.Select(tile => tile with { X = tile.X + 20 }).ToHashSet(),
            },
        ],
        Corridors =
        [
            .. Samples.Straight.Corridors,
            new Passage(PassageKind.CORRIDOR, 1, 2, [.. Enumerable.Range(30, 10).Select(x => new GridPoint(x, 2))]),
        ],
    };

    private static HeroSquad Squad(SquadId id, IHeroWorld? world = null) =>
        new(Samples.Straight, Samples.Catalog.Heroes, 1, Samples.Balance, world: world, squad: id);

    /// <summary>Five rings and perhaps monsters, all in the first room.</summary>
    private sealed class Room : IHeroWorld
    {
        public List<HeroLoot> Loot { get; } = [.. Enumerable.Range(0, 5)
            .Select(i => new HeroLoot(new ItemInstance($"ring{i}", "046"), new GridPoint(4 + i, 4)))];

        public int InRoom { get; init; }

        public WorldPoint? Monsters { get; set; }

        public WorldPoint? MonstersIn(int room) => room == 0 ? Monsters : null;

        public bool IsHeld(WorldPoint hero) => false;

        public void Beat(int room) => Monsters = null;

        public HeroLoot? BestLootIn(int room) => room == InRoom ? Loot.FirstOrDefault() : null;

        public void Take(ItemInstance item) => Loot.RemoveAll(loot => loot.Item == item);

        public void Drop(ItemInstance item, GridPoint tile) => Assert.Fail("Nobody fell.");
    }
}
