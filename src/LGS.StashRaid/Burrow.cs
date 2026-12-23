using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.StashRaid;

/// <summary>Where a trap goes off, and where its rope hangs in the wall tunnel.</summary>
/// <param name="Index">Also its index in <see cref="RaidRules.Places"/>.</param>
public sealed record TrapPlace(int Index, WorldPoint At, GridPoint Rope)
{
    public RaidZone Zone => RaidRules.Places[Index];
}

/// <summary>
/// PROPOSED: the goblin's burrow, floor 0. It is always the same. The entrance, the Mud-Chute, the False Vault and
/// the True Hoard lie in a row, with a hidden door before the last. Wall tunnels run above them, and open into the
/// three zones. Every goblin fits in those and no hero does.
/// </summary>
public static class Burrow
{
    public const int FloorNumber = 0;
    public const int MudChute = 1;

    private const int MiddleRow = 8;
    private const int TunnelRow = 1;

    private static readonly DungeonRoom[] Zones =
    [
        Room(0, 0, MiddleRow, 2, 2),
        Room(MudChute, 2, 7, 14, 4),
        Room(RaiderSquad.FalseVault, 20, 4, 14, 10),
        Room(RaiderSquad.TrueHoard, 37, 4, 10, 10),
    ];

    /// <summary>
    /// By <see cref="TrapPlace.Index"/>. The third also catches the two who work on the hidden door, and the fourth comes
    /// with an upgrade.
    /// </summary>
    public static readonly IReadOnlyList<TrapPlace> Places =
    [
        new(0, Corner(10, 9), new GridPoint(9, 5)),
        new(1, Corner(23, 9), new GridPoint(23, TunnelRow)),
        new(2, Corner(32, 9), new GridPoint(32, TunnelRow)),
        new(3, Corner(5, 9), new GridPoint(9, 2)),
    ];

    /// <summary>The trap places a burrow of some level has, in the order raiders reach them.</summary>
    public static IReadOnlyList<TrapPlace> PlacesAt(int burrowLevel) =>
        [.. Places.Where(place => RaidRules.IsBuilt(place.Index, burrowLevel)).OrderBy(place => place.At.X)];

    /// <summary>Spots for bait around the two trap places of the False Vault, the best ones first.</summary>
    public static readonly IReadOnlyList<GridPoint> BaitTiles =
    [
        .. new (int X, int Y)[]
            {
                (-1, -1), (0, 0), (0, -1), (-1, 0), (-2, -1), (1, 0), (1, -1), (-2, 0), (-1, -2), (0, 1), (0, -2), (-1, 1),
            }
            .SelectMany(by => new[] { new GridPoint(23 + by.X, 9 + by.Y), new GridPoint(32 + by.X, 9 + by.Y) }),
    ];

    /// <summary>Decoy chests in the False Vault, one for each raider.</summary>
    public static readonly IReadOnlyList<WorldPoint> Chests = [Corner(22, 5), Corner(31, 5), Corner(22, 13), Corner(31, 13)];

    /// <summary>The goblin starts at the first rope.</summary>
    public static readonly WorldPoint Start = Corner(10, 5);

    /// <summary>What raiders see of it, before and after they break the hidden door.</summary>
    public static RaidPlan PlanFor(long seed) => new(
        Shut(seed),
        Shut(seed) with
        {
            Rooms = Zones,
            Dens = [],
            Corridors = [WayIn, Door(PassageKind.CORRIDOR)],
            HiddenPassage = null,
        },
        Corner(1, 9),
        Chests,
        [Corner(33, 8), Corner(33, 10), Corner(31, 9), Corner(33, 12)],
        DoorM: (33 - 27) * WorldPoint.TileM);

    /// <summary>The burrow as the goblin knows it.</summary>
    public static RunFloor FloorFor(long seed) => new(
        Shut(seed),
        new DungeonPopulation(new ExitSpot(0, new GridPoint(0, MiddleRow)), null, []),
        new DungeonContents([], []));

    /// <summary>Lays bait on the best spots, in the order given.</summary>
    public static IReadOnlyList<BaitSpot> LayOut(IEnumerable<string> instanceIds) =>
        [.. instanceIds.Select((id, index) => new BaitSpot(id, BaitTiles[index % BaitTiles.Count]))];

    /// <summary>The first and the last column of tiles of each zone, from the Mud-Chute inwards.</summary>
    public static IReadOnlyList<(RaidZone Zone, int From, int To)> Columns { get; } =
        [.. Zones.Skip(1).Select((zone, index) => ((RaidZone)index, zone.Origin.X, zone.Origin.X + zone.Size.Width - 1))];

    public static bool IsIn(int room, WorldPoint point) => Zones[room].Contains(point.Tile);

    private static Passage WayIn => new(PassageKind.CORRIDOR, MudChute, RaiderSquad.FalseVault, Row(16, 19, MiddleRow));

    private static Passage Door(PassageKind kind) =>
        new(kind, RaiderSquad.FalseVault, RaiderSquad.TrueHoard, Row(34, 36, MiddleRow));

    // The hoard counts as a den at first, so that heroes cannot see or walk into it.
    private static Dungeon Shut(long seed) => new(
        seed,
        FloorNumber,
        FloorId.F1_SUNKEN_CISTERN,
        new GridFootprint(47, 14),
        Zones[..RaiderSquad.TrueHoard],
        Branches: [],
        Dens: [Zones[RaiderSquad.TrueHoard]],
        [WayIn],
        Tunnels:
        [
            new Passage(PassageKind.CULVERT, MudChute, RaiderSquad.FalseVault, [.. Column(9, 6, TunnelRow), .. Row(10, 26, TunnelRow), .. Column(26, 2, 3)]),
            new Passage(PassageKind.CULVERT, RaiderSquad.FalseVault, RaiderSquad.TrueHoard, [.. Column(26, 3, TunnelRow), .. Row(27, 41, TunnelRow), .. Column(41, 2, 3)]),
        ],
        new HiddenPassage(HiddenPassageKind.CRACKED_WALL, Door(PassageKind.HIDDEN), null));

    private static GridPoint[] Row(int from, int to, int y) =>
        [.. Enumerable.Range(from, to - from + 1).Select(x => new GridPoint(x, y))];

    private static GridPoint[] Column(int x, int from, int to) =>
        [.. Enumerable.Range(0, Math.Abs(to - from) + 1).Select(step => new GridPoint(x, from + (step * Math.Sign(to - from))))];

    /// <summary>The top left corner of a tile. Heroes are two tiles wide, so they stand on corners.</summary>
    private static WorldPoint Corner(int x, int y) => new(x * WorldPoint.TileM, y * WorldPoint.TileM);

    private static DungeonRoom Room(int index, int left, int top, int width, int height) =>
        new(index, new GridPoint(left, top), new GridFootprint(width, height), 0)
        {
            Shape = RoomShape.RECTANGLE,
            Floor = (from x in Enumerable.Range(left, width) from y in Enumerable.Range(top, height) select new GridPoint(x, y))
                .ToHashSet(),
        };
}
