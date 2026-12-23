using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// Digs tunnels along lanes: the two-tile strips of rock between the plots that hold rooms. Rooms
/// and corridor bends stay clear of the lanes, so a lane is only ever blocked where a corridor
/// crosses it. The corridors form one line with no loops, so they never cut the lanes in two and
/// every room keeps a side that opens onto them.
/// </summary>
internal sealed class TunnelDigger
{
    private static readonly GridPoint[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly GridFootprint _size;
    private readonly bool[,] _closed;
    private readonly bool[,] _lanes;
    private readonly GridPoint[][][] _mouths;

    public TunnelDigger(
        GridFootprint size,
        int plotTiles,
        IReadOnlyList<DungeonRoom> rooms,
        IEnumerable<Passage> obstacles,
        RandomStream random)
    {
        _size = size;
        _closed = new bool[size.Width, size.Height];
        foreach (var tile in obstacles.SelectMany(passage => passage.Tiles))
        {
            // One tile of rock on every side of an existing passage stays solid.
            foreach (var near in Passage.Brush(new GridPoint(tile.X - 1, tile.Y - 1), 3))
            {
                _closed[near.X, near.Y] = true;
            }
        }

        _lanes = new bool[size.Width, size.Height];
        for (var x = 1; x < size.Width - 2; x++)
        {
            for (var y = 1; y < size.Height - 2; y++)
            {
                var onLane = x % plotTiles == 1 || y % plotTiles == 1;
                _lanes[x, y] = onLane && IsOpen(new GridPoint(x, y));
            }
        }

        _mouths = [.. rooms.Select(room => Mouths(room, plotTiles, random))];
    }

    /// <summary>Always finds a way when corridors are the only obstacles.</summary>
    public Passage Dig(PassageKind kind, int from, int to) => TryDig(kind, from, to)
        ?? throw new InvalidOperationException($"No tunnel fits between rooms {from} and {to}.");

    public Passage? TryDig(PassageKind kind, int from, int to)
    {
        var walkable = (bool[,])_lanes.Clone();
        foreach (var tile in _mouths[from].Concat(_mouths[to]).SelectMany(mouth => mouth))
        {
            walkable[tile.X, tile.Y] = true;
        }

        var goals = _mouths[to].Select(mouth => mouth[0]).ToHashSet();
        var cameFrom = new Dictionary<GridPoint, GridPoint>();
        var queue = new Queue<GridPoint>();
        foreach (var start in _mouths[from].Select(mouth => mouth[0]))
        {
            cameFrom[start] = start;
            queue.Enqueue(start);
        }

        while (queue.TryDequeue(out var tile))
        {
            if (goals.Contains(tile))
            {
                return new Passage(kind, from, to, Trace(cameFrom, tile));
            }

            foreach (var step in Directions)
            {
                var next = new GridPoint(tile.X + step.X, tile.Y + step.Y);
                if (walkable[next.X, next.Y] && cameFrom.TryAdd(next, tile))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return null;
    }

    private static GridPoint[] Trace(Dictionary<GridPoint, GridPoint> cameFrom, GridPoint end)
    {
        var path = new List<GridPoint> { end };
        while (cameFrom[path[^1]] != path[^1])
        {
            path.Add(cameFrom[path[^1]]);
        }

        path.Reverse();
        return [.. path];
    }

    /// <summary>One straight opening per side, from the room's edge to the lane beyond it.</summary>
    private GridPoint[][] Mouths(DungeonRoom room, int plotTiles, RandomStream random)
    {
        var x = random.Next(room.Origin.X, room.Origin.X + room.Size.Width - 2);
        var y = random.Next(room.Origin.Y, room.Origin.Y + room.Size.Height - 2);
        var left = LaneBefore(room.Origin.X, plotTiles);
        var top = LaneBefore(room.Origin.Y, plotTiles);

        GridPoint[][] sides =
        [
            [.. Between(room.Origin.X - 1, left).Select(lane => new GridPoint(lane, y))],
            [.. Between(room.Origin.X + room.Size.Width, left + plotTiles).Select(lane => new GridPoint(lane, y))],
            [.. Between(room.Origin.Y - 1, top).Select(lane => new GridPoint(x, lane))],
            [.. Between(room.Origin.Y + room.Size.Height, top + plotTiles).Select(lane => new GridPoint(x, lane))],
        ];
        return [.. sides.Where(side => side.All(IsOpen))];
    }

    private static int LaneBefore(int position, int plotTiles) =>
        ((position - 1) / plotTiles * plotTiles) + 1;

    private static IEnumerable<int> Between(int from, int to) => from <= to
        ? Enumerable.Range(from, to - from + 1)
        : Enumerable.Range(to, from - to + 1).Reverse();

    // Every opening leaves room for a culvert, so vents and culverts can share one.
    private bool IsOpen(GridPoint tile) => Passage.Brush(tile, 2).All(covered =>
        covered.X < _size.Width && covered.Y < _size.Height && !_closed[covered.X, covered.Y]);
}
