using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.HeroAI;

/// <summary>
/// Where heroes can walk and see on one floor: main rooms, side rooms and corridors. Dens, tunnels
/// and hidden passages count as solid, so a goblin inside one cannot be seen. Heroes are two tiles
/// wide, so they walk between the corners where four open tiles meet.
/// </summary>
public sealed class HeroMap
{
    private static readonly GridPoint[] Neighbours =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)];

    private readonly HashSet<GridPoint> _open;
    private readonly GridPoint[] _spots;
    private readonly HashSet<GridPoint> _spotSet;
    private readonly HashSet<GridPoint>[] _corridors;

    /// <param name="everyRoom">Also takes the route into each side room and back out.</param>
    public HeroMap(Dungeon dungeon, bool everyRoom = false)
    {
        _open = dungeon.Rooms.Concat(dungeon.Branches).SelectMany(room => room.Floor)
            .Concat(dungeon.Corridors.SelectMany(corridor => corridor.Tiles))
            .ToHashSet();
        var rooms = dungeon.Rooms.Concat(dungeon.Branches).SelectMany(room => room.Floor).ToHashSet();
        _corridors = [.. dungeon.Corridors.Select(corridor => corridor.Tiles.Except(rooms).ToHashSet())];
        _spots = [.. _open.Where(Fits).OrderBy(tile => tile.Y).ThenBy(tile => tile.X)];
        _spotSet = [.. _spots];

        var route = new List<WorldPoint> { ToWorld(dungeon.Rooms[0].Center) };
        var stops = new List<int> { 0 };
        foreach (var room in dungeon.Rooms)
        {
            if (room.Index > 0)
            {
                WalkTo(room);
                stops.Add(route.Count - 1);
            }

            // The corridors after the main route's lead to each side room in turn.
            foreach (var side in dungeon.Branches.Where((_, index) =>
                everyRoom && dungeon.Corridors[dungeon.Rooms.Count - 1 + index].FromRoom == room.Index))
            {
                WalkTo(side);
                WalkTo(room);
            }
        }

        void WalkTo(DungeonRoom room) => route.AddRange(FindPath(route[^1], ToWorld(room.Center)).Skip(1));

        Route = route;
        Stops = stops;
    }

    /// <summary>The squad's way from the middle of the first main room to the middle of the last.</summary>
    public IReadOnlyList<WorldPoint> Route { get; }

    /// <summary>For each main room, the index in <see cref="Route"/> of its middle.</summary>
    public IReadOnlyList<int> Stops { get; }

    /// <summary>True when nothing solid is between two spots.</summary>
    public bool CanSee(WorldPoint from, WorldPoint to) => from.CanSee(to, _open.Contains);

    /// <summary>The shortest walk to the spot nearest <paramref name="to"/>, starting with the spot nearest <paramref name="from"/>.</summary>
    public IReadOnlyList<WorldPoint> FindPath(WorldPoint from, WorldPoint to) =>
        FindPath(from, to, _ => false)
        ?? throw new InvalidOperationException("Heroes cannot reach every part of this floor.");

    /// <summary>
    /// The shortest walk that comes at <paramref name="to"/> from another side than a chaser does: it stays out
    /// of the last corridor the chaser will run through.
    /// </summary>
    /// <returns>Null when there is no other way, or no corridor between the chaser and the goal.</returns>
    public IReadOnlyList<WorldPoint>? FindWayAround(WorldPoint from, WorldPoint to, WorldPoint chaser)
    {
        var goal = NearestSpot(to);
        var chase = FindPath(chaser, to).Select(NearestSpot).ToArray();
        var last = chase.Select(spot => Array.FindIndex(_corridors, corridor => corridor.Contains(spot)))
            .LastOrDefault(index => index >= 0, -1);
        if (last < 0)
        {
            return null;
        }

        // The goal itself stays open, for a goblin caught between two hunters in one corridor.
        var closed = chase.Where(spot => _corridors[last].Contains(spot) && Apart(spot, goal) > 1).ToArray();
        return closed.Length == 0 ? null : FindPath(from, to, spot => closed.Any(taken => Apart(spot, taken) <= 1) && Apart(spot, goal) > 0);

        static int Apart(GridPoint a, GridPoint b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    /// <summary>A path starts at the nearest spot, which may be a step back. This leaves that step out.</summary>
    public static Queue<WorldPoint> WithoutStepBack(WorldPoint from, IReadOnlyList<WorldPoint> path) =>
        new(path.Count > 1 && from.DistanceTo(path[1]) <= path[0].DistanceTo(path[1]) ? path.Skip(1) : path);

    private List<WorldPoint>? FindPath(WorldPoint from, WorldPoint to, Func<GridPoint, bool> isClosed)
    {
        var start = NearestSpot(from);
        var goal = NearestSpot(to);
        var cameFrom = new Dictionary<GridPoint, GridPoint>();
        var costs = new Dictionary<GridPoint, int> { [start] = 0 };
        var queue = new PriorityQueue<GridPoint, (int Cost, int Order)>();
        var order = 0;
        queue.Enqueue(start, (0, order));

        while (queue.TryDequeue(out var spot, out var priority) && spot != goal)
        {
            if (priority.Cost > costs[spot])
            {
                continue;
            }

            foreach (var direction in Neighbours)
            {
                var next = new GridPoint(spot.X + direction.X, spot.Y + direction.Y);
                var diagonal = direction.X != 0 && direction.Y != 0;
                if (!_spotSet.Contains(next) || isClosed(next) ||
                    (diagonal && (!_spotSet.Contains(new(next.X, spot.Y)) || !_spotSet.Contains(new(spot.X, next.Y)))))
                {
                    continue;
                }

                // 7 to 5 is close to a diagonal's real length, and whole numbers never drift.
                var cost = priority.Cost + (diagonal ? 7 : 5);
                if (!costs.TryGetValue(next, out var known) || cost < known)
                {
                    costs[next] = cost;
                    cameFrom[next] = spot;
                    queue.Enqueue(next, (cost, ++order));
                }
            }
        }

        var path = new List<WorldPoint> { ToWorld(goal) };
        for (var spot = goal; spot != start;)
        {
            if (!cameFrom.TryGetValue(spot, out var previous))
            {
                return null;
            }

            spot = previous;
            path.Add(ToWorld(spot));
        }

        path.Reverse();
        return path;
    }

    private static WorldPoint ToWorld(GridPoint spot) =>
        new((spot.X + 1) * WorldPoint.TileM, (spot.Y + 1) * WorldPoint.TileM);

    private GridPoint NearestSpot(WorldPoint point) => _spots.MinBy(spot => ToWorld(spot).DistanceTo(point));

    private bool Fits(GridPoint tile) =>
        _open.Contains(new(tile.X + 1, tile.Y)) &&
        _open.Contains(new(tile.X, tile.Y + 1)) &&
        _open.Contains(new(tile.X + 1, tile.Y + 1));
}
