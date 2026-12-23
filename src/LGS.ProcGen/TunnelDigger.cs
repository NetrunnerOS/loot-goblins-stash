using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// Digs tunnels along lanes: the two-tile strips of rock between the plots that hold rooms. Rooms
/// stay clear of the lanes, so a lane is only ever blocked where a corridor crosses it. Corridors
/// that close a loop cut the lanes inside it off from those outside, so some pairs of rooms cannot
/// be joined.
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
        var floor = rooms.SelectMany(room => room.Floor).ToHashSet();
        foreach (var tile in obstacles.SelectMany(passage => passage.Tiles).Where(tile => !floor.Contains(tile)))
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

    /// <summary>
    /// Up to one straight opening per side, at a random spot, from the room's floor to the lane
    /// beyond it. A two-tile body can always get from the opening to the middle of the room.
    /// </summary>
    private GridPoint[][] Mouths(DungeonRoom room, int plotTiles, RandomStream random)
    {
        var (left, top) = (room.Origin.X, room.Origin.Y);
        var (right, bottom) = (left + room.Size.Width - 1, top + room.Size.Height - 1);
        var laneX = LaneBefore(left, plotTiles);
        var laneY = LaneBefore(top, plotTiles);
        var columns = Enumerable.Range(left, room.Size.Width - 1).ToArray();
        var rows = Enumerable.Range(top, room.Size.Height - 1).ToArray();
        random.Shuffle(columns);
        random.Shuffle(rows);

        var (rightward, down) = (new GridPoint(1, 0), new GridPoint(0, 1));
        var wide = WideFloor(room);
        GridPoint[]?[] sides =
        [
            FirstOpen(rows, y => Opening(Between(left, right), laneX, down, x => new GridPoint(x, y))),
            FirstOpen(rows, y => Opening(Between(right, left), laneX + plotTiles, down, x => new GridPoint(x, y))),
            FirstOpen(columns, x => Opening(Between(top, bottom), laneY, rightward, y => new GridPoint(x, y))),
            FirstOpen(columns, x => Opening(Between(bottom, top), laneY + plotTiles, rightward, y => new GridPoint(x, y))),
        ];
        return [.. sides.OfType<GridPoint[]>()];

        GridPoint[]? FirstOpen(int[] spots, Func<int, GridPoint[]?> opening) =>
            spots.Select(opening).FirstOrDefault(tiles => tiles is not null && tiles.All(IsOpen));

        // Looks inward for the first floor wide enough, then leads back out to the lane.
        GridPoint[]? Opening(IEnumerable<int> inward, int lane, GridPoint across, Func<int, GridPoint> tileAt)
        {
            var steps = inward.ToArray();
            var first = steps.First(step =>
                room.Contains(tileAt(step)) &&
                room.Contains(new GridPoint(tileAt(step).X + across.X, tileAt(step).Y + across.Y)));
            var outside = first + Math.Sign(steps[0] - steps[^1]);
            var bodyAt = tileAt(steps[0] < steps[^1] ? first : first - 1);
            return wide.Contains(bodyAt) ? [.. Between(outside, lane).Select(tileAt)] : null;
        }
    }

    /// <summary>Where a two-tile body can stand after walking from the middle of the room.</summary>
    private static HashSet<GridPoint> WideFloor(DungeonRoom room)
    {
        var reached = new HashSet<GridPoint> { room.Center };
        var queue = new Queue<GridPoint>([room.Center]);
        while (queue.TryDequeue(out var tile))
        {
            foreach (var step in Directions)
            {
                var next = new GridPoint(tile.X + step.X, tile.Y + step.Y);
                if (Passage.Brush(next, 2).All(room.Contains) && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return reached;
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
