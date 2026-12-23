using System.Text.Json.Nodes;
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
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);

    public static TheoryData<int> AllFloors
    {
        get
        {
            var data = new TheoryData<int>();
            foreach (var number in Enumerable.Range(1, FloorDef.FloorCount))
            {
                data.Add(number);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void EverySeed_GivesAValidRoute(int number)
    {
        var floor = Theme(number);
        var counts = new HashSet<int>();

        foreach (var dungeon in Many(number))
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

            Assert.Equal(floor.LootBudgetGP, rooms.Concat(dungeon.Dens).Sum(room => room.LootBudgetGP));
            Assert.Equal(0, rooms[0].LootBudgetGP);
            Assert.All(rooms.Skip(1), room => Assert.True(room.LootBudgetGP > 0));
            Assert.InRange(rooms[last].LootBudgetGP / (double)floor.LootBudgetGP, 0.249, 0.351);
        }

        Assert.Equal(Enumerable.Range(floor.MinRooms, floor.MaxRooms - floor.MinRooms + 1), counts.Order());
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Rooms_NeverTouch_AndStayOnTheMap(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var used = new HashSet<GridPoint>();
            foreach (var room in dungeon.Rooms.Concat(dungeon.Dens))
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
    public void Corridors_JoinRoomsInOrder_WithoutEnteringOthers(int number)
    {
        foreach (var dungeon in Many(number))
        {
            Assert.Equal(dungeon.Rooms.Count - 1, dungeon.Corridors.Count);
            for (var i = 0; i < dungeon.Corridors.Count; i++)
            {
                var corridor = dungeon.Corridors[i];
                Assert.Equal((i, i + 1), (corridor.FromRoom, corridor.ToRoom));
                Assert.Equal(PassageKind.CORRIDOR, corridor.Kind);
                Assert.Equal(dungeon.Rooms[i].Center, corridor.Path[0]);
                Assert.Equal(dungeon.Rooms[i + 1].Center, corridor.Path[^1]);
                AssertWalkable(corridor.Path);

                var others = AllRooms(dungeon).Where(room => room.Index != i && room.Index != i + 1).ToArray();
                Assert.DoesNotContain(corridor.Tiles, tile => others.Any(room => room.Contains(tile)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Dens_MatchTheRules(int number)
    {
        var counts = new HashSet<int>();
        foreach (var dungeon in Many(number))
        {
            counts.Add(dungeon.Dens.Count);
            Assert.Equal(Enumerable.Range(0, AllRooms(dungeon).Length), AllRooms(dungeon).Select(room => room.Index));
            Assert.All(dungeon.Dens, den =>
            {
                Assert.Null(den.Archetype);
                Assert.True(den.LootBudgetGP > 0);
                Assert.InRange(den.Size.Width, 3, 4);
                Assert.InRange(den.Size.Height, 3, 4);
            });
            Assert.Equal(
                (int)Math.Round(Theme(number).LootBudgetGP * 0.15), dungeon.Dens.Sum(den => den.LootBudgetGP));
        }

        Assert.Equal([2, 3, 4], counts.Order());
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Tunnels_TouchNothingButTheirTwoRooms(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var corridors = dungeon.Corridors.SelectMany(corridor => corridor.Tiles).ToHashSet();
            var rooms = AllRooms(dungeon);
            foreach (var tunnel in dungeon.Tunnels)
            {
                AssertWalkable(tunnel.Path);
                Assert.Contains(Around(tunnel.Path[0]), rooms[tunnel.FromRoom].Contains);
                Assert.Contains(Around(tunnel.Path[^1]), rooms[tunnel.ToRoom].Contains);

                var tiles = tunnel.Tiles.ToArray();
                Assert.All(tiles, tile => Assert.True(
                    tile.X > 0 && tile.Y > 0 && tile.X < dungeon.Size.Width - 1 && tile.Y < dungeon.Size.Height - 1));
                Assert.DoesNotContain(tiles.SelectMany(Around), corridors.Contains);

                var others = rooms.Where(room => room.Index != tunnel.FromRoom && room.Index != tunnel.ToRoom).ToArray();
                Assert.DoesNotContain(tiles.SelectMany(Around), tile => others.Any(room => room.Contains(tile)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Tunnels_AreAboutOneThirdCulverts(int number)
    {
        var culverts = 0;
        var total = 0;
        foreach (var dungeon in Many(number))
        {
            var count = dungeon.Tunnels.Count(tunnel => tunnel.Kind == PassageKind.CULVERT);
            Assert.True(count < dungeon.Tunnels.Count);
            Assert.All(dungeon.Tunnels, tunnel => Assert.Equal(tunnel.Kind == PassageKind.VENT ? 1 : 2, tunnel.Width));
            culverts += count;
            total += dungeon.Tunnels.Count;
        }

        Assert.InRange(culverts / (double)total, 0.28, 0.42);
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Tunnels_AreFew_AndEachHasAPurpose(int number)
    {
        var shortcutCounts = new HashSet<int>();
        foreach (var dungeon in Many(number))
        {
            var shortcuts = dungeon.Tunnels.Where(tunnel => tunnel.ToRoom < dungeon.Rooms.Count).ToArray();
            shortcutCounts.Add(shortcuts.Length);
            Assert.InRange(dungeon.Tunnels.Count, 2, 5);
            Assert.All(shortcuts, tunnel => Assert.InRange(
                tunnel.ToRoom - tunnel.FromRoom, 2, dungeon.Rooms.Count - 2));
            Assert.All(dungeon.Dens, den => Assert.Single(dungeon.Tunnels, tunnel => tunnel.ToRoom == den.Index));
            Assert.Equal(dungeon.Dens.Count + shortcuts.Length, dungeon.Tunnels.Count);
        }

        Assert.Equal([0, 1, 2], shortcutCounts.Order());
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void HiddenPassages_AreRare_AndStaySeparate(int number)
    {
        var found = Many(number).Where(dungeon => dungeon.HiddenPassage is not null).ToArray();

        Assert.InRange(found.Length / (double)Seeds, 0.05, 0.11);
        foreach (var dungeon in found)
        {
            var route = dungeon.HiddenPassage!.Route;
            Assert.Equal((PassageKind.HIDDEN, 2), (route.Kind, route.Width));
            if (dungeon.HiddenPassage.SecretRoom is not null)
            {
                continue;
            }

            Assert.True(route.ToRoom - route.FromRoom >= 2 && route.ToRoom < dungeon.Rooms.Count);
            AssertWalkable(route.Path);
            Assert.Contains(Around(route.Path[0]), dungeon.Rooms[route.FromRoom].Contains);
            Assert.Contains(Around(route.Path[^1]), dungeon.Rooms[route.ToRoom].Contains);

            var taken = dungeon.Corridors.Concat(dungeon.Tunnels).SelectMany(passage => passage.Tiles)
                .Concat(AllRooms(dungeon)
                    .Where(room => room.Index != route.FromRoom && room.Index != route.ToRoom)
                    .SelectMany(Tiles))
                .ToHashSet();
            Assert.DoesNotContain(route.Tiles.SelectMany(Around), taken.Contains);
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void SecretRooms_AreReachedOnlyByTheHiddenPassage(int number)
    {
        var generator = WithTuning(("procgen.hidden.chance", 1), ("procgen.secretRoom.chance", 1));
        var boons = new HashSet<SecretBoon>();
        for (var seed = 0; seed < 300; seed++)
        {
            var dungeon = generator.Generate(Theme(number), number, seed);
            if (dungeon.HiddenPassage is not { } hidden)
            {
                continue;
            }

            var secret = hidden.SecretRoom!;
            var rooms = AllRooms(dungeon);
            boons.Add(secret.Boon);
            Assert.Equal(rooms.Length, secret.Room.Index);
            Assert.Equal(secret.Room.Index, hidden.Route.ToRoom);
            Assert.InRange(hidden.Route.FromRoom, 0, dungeon.Rooms.Count - 1);
            Assert.Contains(Around(hidden.Route.Path[^1]), secret.Room.Contains);
            Assert.Equal(Theme(number).LootBudgetGP, rooms.Sum(room => room.LootBudgetGP));

            Passage[] open = [.. dungeon.Corridors, .. dungeon.Tunnels];
            var floor = rooms.SelectMany(Tiles).Concat(open.SelectMany(passage => passage.Tiles)).ToHashSet();
            Assert.DoesNotContain(TilesWithWall(secret.Room), floor.Contains);
            Assert.Contains(secret.Room.Center, Walkable(dungeon, bodyWidth: 2, [.. open, hidden.Route]));
        }

        Assert.Equal(Enum.GetValues<SecretBoon>(), boons.Order());
    }

    [Fact]
    public void SecretRooms_AreOneInAHundredHiddenPassages()
    {
        var generator = WithTuning(("procgen.hidden.chance", 1));
        var found = Enumerable.Range(0, 5000)
            .Select(seed => generator.Generate(Theme(1), 1, seed).HiddenPassage)
            .Where(hidden => hidden is not null)
            .ToArray();

        Assert.InRange(found.Count(hidden => hidden!.SecretRoom is not null) / (double)found.Length, 0.006, 0.014);
    }

    [Fact]
    public void HiddenPassages_FitTheirFloor()
    {
        HiddenPassageKind[] anywhere = [HiddenPassageKind.CRACKED_WALL, HiddenPassageKind.BOLTED_SHORTCUT];

        Assert.Equal([.. anywhere, HiddenPassageKind.CANAL], Kinds(FloorId.F1_SUNKEN_CISTERN));
        Assert.Equal([.. anywhere, HiddenPassageKind.RAFTERS], Kinds(FloorId.F2_CLOCKWORK_RELIQUARY));
        Assert.Equal([.. anywhere, HiddenPassageKind.RAFTERS], Kinds(FloorId.F3_ASHFALL_OSSUARY));
        Assert.Equal(anywhere, Kinds(FloorId.F4_SOVEREIGNS_VAULT));

        static IEnumerable<HiddenPassageKind> Kinds(FloorId theme) => Enumerable.Range(((int)theme * 3) + 1, 3)
            .SelectMany(Many)
            .Where(dungeon => dungeon.HiddenPassage is not null)
            .Select(dungeon => dungeon.HiddenPassage!.Kind)
            .Distinct()
            .Order();
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void SmallGoblins_ReachEveryRoomAndDen(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var reached = Walkable(dungeon, bodyWidth: 1, [.. dungeon.Corridors, .. dungeon.Tunnels]);
            Assert.All(AllRooms(dungeon), room => Assert.Contains(room.Center, reached));
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void Hobgoblins_ReachEveryMainRoom_ButNeverEveryDen(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var reached = Walkable(dungeon, bodyWidth: 2, [.. dungeon.Corridors, .. dungeon.Tunnels]);
            Assert.All(dungeon.Rooms, room => Assert.Contains(room.Center, reached));
            Assert.Contains(dungeon.Dens, den => !reached.Contains(den.Center));

            // Each culvert must be passable end to end for a two-tile body.
            foreach (var culvert in dungeon.Tunnels.Where(tunnel => tunnel.Kind == PassageKind.CULVERT))
            {
                var tiles = culvert.Tiles.ToHashSet();
                Assert.All(culvert.Path, tile => Assert.All(Body(tile, 2), covered => Assert.Contains(covered, tiles)));
                Assert.Contains(AllRooms(dungeon)[culvert.ToRoom].Center, reached);
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllFloors))]
    public void DifferentSeeds_GiveDifferentDungeons(int number) =>
        Assert.Equal(Seeds, Many(number).Select(Describe).Distinct().Count());

    [Fact]
    public void FloorsOfOneTheme_DifferWithinARun()
    {
        var floors = Enumerable.Range(1, 3).Select(number => Describe(Generator.Generate(Theme(number), number, 42)));

        Assert.Equal(3, floors.Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => Generator.Generate(Theme(1), 4, 42));
    }

    [Fact]
    public void SameSeed_GivesTheSameDungeon()
    {
        var theme = Theme(1);

        Assert.Equal(Describe(Generator.Generate(theme, 1, 42)), Describe(Generator.Generate(theme, 1, 42)));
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

    private static readonly Dictionary<int, Dungeon[]> Generated = [];

    private static FloorDef Theme(int number) => Catalog.ThemeOf(number)!;

    private static Dungeon[] Many(int number)
    {
        if (!Generated.TryGetValue(number, out var dungeons))
        {
            dungeons = [.. Enumerable.Range(0, Seeds).Select(seed => Generator.Generate(Theme(number), number, seed))];
            Generated[number] = dungeons;
        }

        return dungeons;
    }

    private static DungeonGenerator WithTuning(params (string Key, double Value)[] changes)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(DataRoot, "tuning", "balance.json")))!;
        foreach (var (key, value) in changes)
        {
            json["constants"]![key]!["value"] = value;
        }

        return new DungeonGenerator(TuningLoader.Load(json.ToJsonString()));
    }

    private static DungeonRoom[] AllRooms(Dungeon dungeon) => [.. dungeon.Rooms, .. dungeon.Dens];

    /// <summary>
    /// Every tile reached from the entrance by a square body that must fit wholly on open floor,
    /// using only the given passages.
    /// </summary>
    private static HashSet<GridPoint> Walkable(Dungeon dungeon, int bodyWidth, IEnumerable<Passage> passages)
    {
        DungeonRoom[] secret = dungeon.HiddenPassage?.SecretRoom is { } found ? [found.Room] : [];
        var floor = AllRooms(dungeon).Concat(secret).SelectMany(Tiles)
            .Concat(passages.SelectMany(passage => passage.Tiles))
            .ToHashSet();
        var start = dungeon.Rooms[0].Center;
        var reached = new HashSet<GridPoint> { start };
        var queue = new Queue<GridPoint>([start]);
        while (queue.TryDequeue(out var tile))
        {
            foreach (var next in Beside(tile))
            {
                if (Body(next, bodyWidth).All(floor.Contains) && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return reached;
    }

    private static void AssertWalkable(IReadOnlyList<GridPoint> path) =>
        Assert.All(path.Zip(path.Skip(1)), pair => Assert.Contains(pair.Second, Beside(pair.First)));

    private static GridPoint[] Beside(GridPoint tile) =>
        [new(tile.X + 1, tile.Y), new(tile.X - 1, tile.Y), new(tile.X, tile.Y + 1), new(tile.X, tile.Y - 1)];

    private static IEnumerable<GridPoint> Around(GridPoint tile) => Body(new GridPoint(tile.X - 1, tile.Y - 1), 3);

    private static IEnumerable<GridPoint> Body(GridPoint tile, int width) =>
        from x in Enumerable.Range(tile.X, width)
        from y in Enumerable.Range(tile.Y, width)
        select new GridPoint(x, y);

    private static string Describe(Dungeon dungeon) => string.Join(
        ';', AllRooms(dungeon)
            .Select(room => $"{room.Archetype},{room.Origin},{room.Size},{room.LootBudgetGP}")
            .Concat(dungeon.Tunnels.Select(tunnel => $"{tunnel.Kind},{string.Join(' ', tunnel.Path)}")));

    private static IEnumerable<GridPoint> Tiles(DungeonRoom room) =>
        from x in Enumerable.Range(room.Origin.X, room.Size.Width)
        from y in Enumerable.Range(room.Origin.Y, room.Size.Height)
        select new GridPoint(x, y);

    private static IEnumerable<GridPoint> TilesWithWall(DungeonRoom room) =>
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
