using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>A small hand-made floor, and a walker that finds its way on generated ones.</summary>
internal static class Samples
{
    public const double Tick = 0.1;

    public static readonly string DataRoot = Path.Combine(Root(), "data");
    public static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    public static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    public static readonly RunGenerator Generator = new(Catalog, Balance);

    /// <summary>
    /// Room 0 is tiles 0 to 9 across and 0 to 9 down, room 1 is tiles 30 to 39. A corridor joins them
    /// along rows 4 and 5, a tunnel along row 1 (and 2), and a hidden passage along rows 8 and 9.
    /// The goblin starts in the middle of tile (4, 4), the dumbwaiter is at (1, 4) and the stairs at (38, 4).
    /// </summary>
    public static RunFloor Floor(
        HiddenPassageKind? hidden = null, PassageKind tunnel = PassageKind.VENT, params PlacedLoot[] loot)
    {
        var dungeon = new Dungeon(
            Seed: 1,
            FloorNumber: 1,
            FloorId.F1_SUNKEN_CISTERN,
            new GridFootprint(40, 10),
            [Room(0, 0), Room(1, 30)],
            Branches: [],
            Dens: [],
            [Straight(PassageKind.CORRIDOR, 4)],
            [Straight(tunnel, 1)],
            hidden is { } kind ? new HiddenPassage(kind, Straight(PassageKind.HIDDEN, 8), null) : null);
        return new RunFloor(
            dungeon,
            new DungeonPopulation(new ExitSpot(0, new GridPoint(1, 4)), new ExitSpot(1, new GridPoint(38, 4)), []),
            new DungeonContents(loot, []));
    }

    /// <summary>A new game in which every goblin may go out.</summary>
    public static Campaign NewGame(int gold = 0, params int[] perks) => new(
        new CampaignState(gold, 0, 0, 1, [], null) { Perks = perks, Unlocked = [.. Catalog.GoblinVariants.Keys] }, Catalog, Balance);

    public static (Campaign Campaign, GoblinOnFloor Goblin) Start(
        RunFloor floor, GoblinVariantId variant = GoblinVariantId.SNEAK, params string[] carried)
    {
        var campaign = NewGame();
        var run = campaign.StartRun(variant, 1, floor.Dungeon.Seed);
        for (var i = 0; i < carried.Length; i++)
        {
            Assert.Equal(
                SackResult.OK, run.Take(new ItemInstance($"c{i}", carried[i]), SackArea.MAIN, new GridPoint(i, 0), 0));
        }

        return (campaign, new GoblinOnFloor(campaign, floor, Catalog, Balance));
    }

    public static void Run(this GoblinOnFloor goblin, double seconds, GoblinInput input = default)
    {
        for (var i = 0; i < Math.Round(seconds / Tick); i++)
        {
            goblin.Step(Tick, input);
        }
    }

    /// <summary>Walks straight at a point until it is close.</summary>
    public static bool WalkTo(this GoblinOnFloor goblin, WorldPoint point, Stance stance = Stance.WALK)
    {
        for (var i = 0; i < 600; i++)
        {
            if (goblin.Position.DistanceTo(point) < 0.3)
            {
                return true;
            }

            goblin.Step(Tick / 2, new GoblinInput(point.X - goblin.Position.X, point.Y - goblin.Position.Y, stance));
        }

        return false;
    }

    /// <summary>All spots, one per tile, that the goblin can walk to, each with the one before it.</summary>
    public static Dictionary<WorldPoint, WorldPoint> Reachable(GoblinMap map, WorldPoint start)
    {
        var from = new Dictionary<WorldPoint, WorldPoint> { [start] = start };
        var queue = new Queue<WorldPoint>([start]);
        while (queue.TryDequeue(out var spot))
        {
            foreach (var (dx, dy) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2) })
            {
                var next = new WorldPoint(spot.X + dx, spot.Y + dy);
                if (map.Fits(next) && from.TryAdd(next, spot))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return from;
    }

    private static Passage Straight(PassageKind kind, int row) =>
        new(kind, 0, 1, [.. Enumerable.Range(10, 20).Select(x => new GridPoint(x, row))]);

    private static DungeonRoom Room(int index, int left) =>
        new(index, new GridPoint(left, 0), new GridFootprint(10, 10), 0)
        {
            Shape = RoomShape.RECTANGLE,
            Archetype = RoomArchetypeId.HERO_SPINE_HUB,
            Floor = (from x in Enumerable.Range(left, 10) from y in Enumerable.Range(0, 10) select new GridPoint(x, y))
                .ToHashSet(),
        };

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
