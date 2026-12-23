using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.ProcGen.Tests;

/// <summary>Generated dungeons and map helpers shared by the test classes.</summary>
public static class DungeonSamples
{
    public const int Seeds = 1000;

    public static readonly string DataRoot = Path.Combine(Root(), "data");
    public static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    public static readonly DungeonGenerator Generator = new(
        Catalog, TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json")));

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

    public static FloorDef Theme(int number) => Catalog.ThemeOf(number)!;

    private static readonly ConcurrentDictionary<int, Lazy<Dungeon[]>> Generated = new();

    /// <summary>The first 1,000 seeds of a floor, generated once and shared by all test classes.</summary>
    public static Dungeon[] Many(int number) => Generated.GetOrAdd(number, floor => new Lazy<Dungeon[]>(() =>
        [.. Enumerable.Range(0, Seeds).Select(seed => Generator.Generate(Theme(floor), floor, seed))])).Value;

    public static DungeonGenerator WithTuning(params (string Key, double Value)[] changes) =>
        new(Catalog, ChangedTuning(changes));

    public static Tuning ChangedTuning(params (string Key, double Value)[] changes)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(DataRoot, "tuning", "balance.json")))!;
        foreach (var (key, value) in changes)
        {
            json["constants"]![key]!["value"] = value;
        }

        return TuningLoader.Load(json.ToJsonString());
    }

    /// <summary>The rooms of a floor that belong to a special monster.</summary>
    public static DungeonRoom[] Lairs(Dungeon dungeon) => [.. dungeon.AllRooms.Where(room =>
        room.Archetype is { } archetype && archetype != RoomArchetypeId.HIGH_SECURITY_VAULT &&
        Theme(dungeon.FloorNumber).SpecialistLairs.Contains(archetype))];

    public static DungeonRoom[] AllRooms(Dungeon dungeon) => [.. dungeon.AllRooms];

    public static HashSet<GridPoint> OutsideRooms(Dungeon dungeon, IEnumerable<Passage> passages) =>
        passages.SelectMany(passage => passage.Tiles).Except(dungeon.AllRooms.SelectMany(room => room.Floor)).ToHashSet();

    /// <summary>
    /// Every tile reached from the entrance by a square body that must fit wholly on open floor,
    /// using only the given passages.
    /// </summary>
    public static HashSet<GridPoint> Walkable(Dungeon dungeon, int bodyWidth, IEnumerable<Passage> passages)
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

    public static void AssertWalkable(IReadOnlyList<GridPoint> path) =>
        Assert.All(path.Zip(path.Skip(1)), pair => Assert.Contains(pair.Second, Beside(pair.First)));

    public static GridPoint[] Beside(GridPoint tile) =>
        [new(tile.X + 1, tile.Y), new(tile.X - 1, tile.Y), new(tile.X, tile.Y + 1), new(tile.X, tile.Y - 1)];

    public static IEnumerable<GridPoint> Around(GridPoint tile) => Body(new GridPoint(tile.X - 1, tile.Y - 1), 3);

    public static IEnumerable<GridPoint> Body(GridPoint tile, int width) =>
        from x in Enumerable.Range(tile.X, width)
        from y in Enumerable.Range(tile.Y, width)
        select new GridPoint(x, y);

    public static string Describe(Dungeon dungeon) => string.Join(
        ';', AllRooms(dungeon)
            .Select(room => $"{room.Archetype},{room.Origin},{room.Size},{room.LootBudgetGP}")
            .Concat(dungeon.Tunnels.Select(tunnel => $"{tunnel.Kind},{string.Join(' ', tunnel.Path)}")));

    public static IEnumerable<GridPoint> Tiles(DungeonRoom room) => room.Floor;

    public static IEnumerable<GridPoint> TilesWithWall(DungeonRoom room) =>
        from x in Enumerable.Range(room.Origin.X - 1, room.Size.Width + 2)
        from y in Enumerable.Range(room.Origin.Y - 1, room.Size.Height + 2)
        select new GridPoint(x, y);

    public static string Root()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(current.FullName, "LootGoblinsStash.sln")))
        {
            current = current.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return current.FullName;
    }
}
