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
    private const double SightStepM = 0.25;

    private static readonly GridPoint[] Neighbours =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)];

    private readonly HashSet<GridPoint> _open;
    private readonly GridPoint[] _spots;
    private readonly HashSet<GridPoint> _spotSet;

    public HeroMap(Dungeon dungeon)
    {
        _open = dungeon.Rooms.Concat(dungeon.Branches).SelectMany(room => room.Floor)
            .Concat(dungeon.Corridors.SelectMany(corridor => corridor.Tiles))
            .ToHashSet();
        _spots = [.. _open.Where(Fits).OrderBy(tile => tile.Y).ThenBy(tile => tile.X)];
        _spotSet = [.. _spots];

        var route = new List<WorldPoint> { ToWorld(dungeon.Rooms[0].Center) };
        foreach (var (from, to) in dungeon.Rooms.Zip(dungeon.Rooms.Skip(1)))
        {
            route.AddRange(FindPath(ToWorld(from.Center), ToWorld(to.Center)).Skip(1));
        }

        Route = route;
    }

    /// <summary>The squad's way from the middle of the first main room to the middle of the last.</summary>
    public IReadOnlyList<WorldPoint> Route { get; }

    /// <summary>True when nothing solid is between two spots.</summary>
    public bool CanSee(WorldPoint from, WorldPoint to)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(to) / SightStepM));
        for (var i = 0; i <= steps; i++)
        {
            var share = (double)i / steps;
            var point = new WorldPoint(from.X + ((to.X - from.X) * share), from.Y + ((to.Y - from.Y) * share));
            if (!_open.Contains(point.Tile))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The shortest walk to the spot nearest <paramref name="to"/>, starting with the spot nearest <paramref name="from"/>.</summary>
    public IReadOnlyList<WorldPoint> FindPath(WorldPoint from, WorldPoint to)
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
                if (!_spotSet.Contains(next) ||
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
            spot = cameFrom.TryGetValue(spot, out var previous)
                ? previous
                : throw new InvalidOperationException("Heroes cannot reach every part of this floor.");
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
