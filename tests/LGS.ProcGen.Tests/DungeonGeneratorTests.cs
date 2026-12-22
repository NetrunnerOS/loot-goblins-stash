using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen.Tests;

public sealed class DungeonGeneratorTests
{
    private const int Seeds = 1000;

    private static readonly string DataRoot = Path.Combine(Root(), "data");
    private static readonly DungeonGenerator Generator = new(
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json")));
    private static readonly IReadOnlyDictionary<FloorId, FloorDef> Floors =
        CatalogLoader.LoadFromDirectory(DataRoot).Floors;

    public static TheoryData<FloorId> AllFloors
    {
        get
        {
            var data = new TheoryData<FloorId>();
            foreach (var id in Enum.GetValues<FloorId>())
            {
                data.Add(id);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void EverySeed_GivesAValidRoute(FloorId id)
    {
        var floor = Floors[id];
        var counts = new HashSet<int>();

        foreach (var dungeon in Many(id))
        {
            var rooms = dungeon.Rooms;
            var last = rooms.Count - 1;
            counts.Add(rooms.Count);

            Assert.Equal(RoomArchetypeId.HERO_SPINE_HUB, rooms[0].Archetype);
            Assert.Equal(RoomArchetypeId.SKIRMISH, rooms[1].Archetype);
            Assert.Equal(RoomArchetypeId.HIGH_SECURITY_VAULT, rooms[last].Archetype);
            Assert.Single(rooms, room => room.Archetype == RoomArchetypeId.HIGH_SECURITY_VAULT);
            var camp = Assert.Single(rooms, room => room.Archetype == RoomArchetypeId.CAMP_ALCOVE);
            Assert.InRange(camp.Index / (double)last, 0.5, 0.8);

            Assert.Equal(floor.LootBudgetGP, rooms.Sum(room => room.LootBudgetGP));
            Assert.Equal(0, rooms[0].LootBudgetGP);
            Assert.All(rooms.Skip(1), room => Assert.True(room.LootBudgetGP > 0));
            Assert.InRange(rooms[last].LootBudgetGP / (double)floor.LootBudgetGP, 0.249, 0.351);
        }

        Assert.Equal(Enumerable.Range(4 + floor.Index, 3), counts.Order());
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Rooms_NeverTouch_AndStayOnTheMap(FloorId id)
    {
        foreach (var dungeon in Many(id))
        {
            var used = new HashSet<GridPoint>();
            foreach (var room in dungeon.Rooms)
            {
                Assert.True(room.Origin.X > 0 && room.Origin.X + room.Size.Width < dungeon.Size.Width);
                Assert.True(room.Origin.Y > 0 && room.Origin.Y + room.Size.Height < dungeon.Size.Height);
                Assert.DoesNotContain(TilesWithWall(room), used.Contains);
                used.UnionWith(Tiles(room));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Corridors_JoinRoomsInOrder_WithoutEnteringOthers(FloorId id)
    {
        foreach (var dungeon in Many(id))
        {
            Assert.Equal(dungeon.Rooms.Count - 1, dungeon.Corridors.Count);
            for (var i = 0; i < dungeon.Corridors.Count; i++)
            {
                var corridor = dungeon.Corridors[i];
                Assert.Equal((i, i + 1), (corridor.FromRoom, corridor.ToRoom));
                Assert.Equal(dungeon.Rooms[i].Center, corridor.Tiles[0]);
                Assert.Equal(dungeon.Rooms[i + 1].Center, corridor.Tiles[^1]);
                Assert.All(corridor.Tiles.Zip(corridor.Tiles.Skip(1)), pair => Assert.Equal(
                    1, Math.Abs(pair.First.X - pair.Second.X) + Math.Abs(pair.First.Y - pair.Second.Y)));

                var others = dungeon.Rooms.Where(room => room.Index != i && room.Index != i + 1).ToArray();
                Assert.DoesNotContain(corridor.Tiles, tile => others.Any(room => room.Contains(tile)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void DifferentSeeds_GiveDifferentDungeons(FloorId id) =>
        Assert.Equal(Seeds, Many(id).Select(Describe).Distinct().Count());

    [Fact]
    public void SameSeed_GivesTheSameDungeon()
    {
        var floor = Floors[FloorId.F1_SUNKEN_CISTERN];

        Assert.Equal(Describe(Generator.Generate(floor, 42)), Describe(Generator.Generate(floor, 42)));
    }

    [Fact]
    public void FreshSeeds_DoNotRepeat()
    {
        var seeds = Enumerable.Range(0, Seeds).Select(_ => RandomStream.FreshSeed()).ToArray();

        Assert.Equal(Seeds, seeds.Distinct().Count());
        Assert.All(seeds, seed => Assert.InRange(seed, 0, 999_999_999_999));
    }

    [Fact]
    public void RandomStream_IsFrozen_SoOldSeedsKeepWorking()
    {
        var stream = new RandomStream(42, "test");

        Assert.Equal(ExpectedRolls, Enumerable.Range(0, 5).Select(_ => stream.Next(1, 1000)));
        Assert.NotEqual(
            new RandomStream(42, "test").NextDouble(),
            new RandomStream(42, "other").NextDouble());
    }

    private static readonly int[] ExpectedRolls = [800, 932, 773, 485, 508];

    [Fact]
    public void RandomStream_CoversItsWholeRangeEvenly()
    {
        var stream = new RandomStream(7, "range");
        var counts = Enumerable.Range(0, 60_000).GroupBy(_ => stream.Next(-2, 3)).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal([-2, -1, 0, 1, 2, 3], counts.Keys.Order());
        Assert.All(counts.Values, count => Assert.InRange(count, 9_500, 10_500));
        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Next(2, 1));
    }

    private static IEnumerable<Dungeon> Many(FloorId id) =>
        Enumerable.Range(0, Seeds).Select(seed => Generator.Generate(Floors[id], seed));

    private static string Describe(Dungeon dungeon) => string.Join(
        ';', dungeon.Rooms.Select(room => $"{room.Archetype},{room.Origin},{room.Size},{room.LootBudgetGP}"));

    private static IEnumerable<GridPoint> Tiles(SpineRoom room) =>
        from x in Enumerable.Range(room.Origin.X, room.Size.Width)
        from y in Enumerable.Range(room.Origin.Y, room.Size.Height)
        select new GridPoint(x, y);

    private static IEnumerable<GridPoint> TilesWithWall(SpineRoom room) =>
        from x in Enumerable.Range(room.Origin.X - 1, room.Size.Width + 2)
        from y in Enumerable.Range(room.Origin.Y - 1, room.Size.Height + 2)
        select new GridPoint(x, y);

    private static string Root()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(current.FullName, "LootGoblinsStash.sln")))
        {
            current = current.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return current.FullName;
    }
}
