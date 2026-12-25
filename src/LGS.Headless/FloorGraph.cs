using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Headless;

/// <summary>All the spots a goblin can walk to on a floor, one per tile, starting from the entrance.</summary>
internal sealed class FloorGraph
{
    private readonly GoblinMap _map;
    private readonly double _reachM;
    private readonly Dictionary<WorldPoint, (WorldPoint To, double Cost)[]> _ways = [];
    private readonly Dictionary<GridPoint, WorldPoint[]> _near = [];

    public FloorGraph(RunFloor floor, GoblinVariantDef goblin, Tuning tuning, bool passageOpen)
    {
        // The same body, reach and starting spot as GoblinOnFloor.
        var small = goblin.Ventilation.OneTileVents;
        var width = tuning.Value(small ? "movement.bodyWidthM" : "movement.bodyWidthHobgoblinM");
        _reachM = (width / 2) + tuning.Value("movement.reachM");
        _map = new GoblinMap(floor.Dungeon, goblin.Ventilation, width, passageOpen);
        var start = WorldPoint.MiddleOf(floor.Dungeon.Rooms[0].Center);
        Entrance = small ? start : new WorldPoint(start.X + (WorldPoint.TileM / 2), start.Y + (WorldPoint.TileM / 2));

        // Walking costs seconds. Low and wet ground is about twice as slow.
        var queue = new Queue<WorldPoint>([Entrance]);
        _ways[Entrance] = [];
        while (queue.TryDequeue(out var spot))
        {
            var ways = new List<(WorldPoint, double)>();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = new WorldPoint(spot.X + (dx * WorldPoint.TileM), spot.Y + (dy * WorldPoint.TileM));
                if (!_map.Fits(next))
                {
                    continue;
                }

                var slow = GroundAt(next) is Ground.VENT or Ground.CANAL or Ground.RAFTERS or Ground.FLOODED ? 2 : 1;
                ways.Add((next, slow * WorldPoint.TileM / tuning.Value("movement.walkMetresPerSecond")));
                if (_ways.TryAdd(next, []))
                {
                    queue.Enqueue(next);
                }
            }

            _ways[spot] = [.. ways];
        }
    }

    public WorldPoint Entrance { get; }

    public IEnumerable<WorldPoint> Spots => _ways.Keys;

    public Ground GroundAt(WorldPoint spot) => _map.GroundAt(spot);

    /// <summary>Spots from which the goblin can use something on a tile.</summary>
    public IReadOnlyList<WorldPoint> SpotsNear(GridPoint tile)
    {
        if (!_near.TryGetValue(tile, out var spots))
        {
            // A little closer than needed, because a goblin stops near a spot and not exactly on it.
            var middle = WorldPoint.MiddleOf(tile);
            spots = [.. Spots.Where(spot => spot.DistanceTo(middle) <= _reachM - 0.3 && _map.CanSee(spot, tile))];
            _near[tile] = spots;
        }

        return spots;
    }

    public WorldPoint Nearest(WorldPoint position) => Spots.MinBy(spot => spot.DistanceTo(position));

    /// <summary>The cheapest way from one spot to every other.</summary>
    /// <param name="danger">Extra cost of passing through a spot.</param>
    public Routes From(WorldPoint start, Func<WorldPoint, double> danger)
    {
        var cost = new Dictionary<WorldPoint, double> { [start] = 0 };
        var before = new Dictionary<WorldPoint, WorldPoint>();
        var queue = new PriorityQueue<WorldPoint, (double, int)>();
        var order = 0;
        queue.Enqueue(start, (0, order));
        while (queue.TryDequeue(out var spot, out var priority))
        {
            if (priority.Item1 > cost[spot])
            {
                continue;
            }

            foreach (var (next, seconds) in _ways[spot])
            {
                var total = cost[spot] + seconds + danger(next);
                if (total < cost.GetValueOrDefault(next, double.PositiveInfinity))
                {
                    cost[next] = total;
                    before[next] = spot;

                    // The number breaks ties the same way every time.
                    queue.Enqueue(next, (total, ++order));
                }
            }
        }

        return new Routes(start, cost, before);
    }
}

/// <summary>The cheapest ways from one spot.</summary>
internal sealed class Routes(
    WorldPoint start, Dictionary<WorldPoint, double> cost, Dictionary<WorldPoint, WorldPoint> before)
{
    /// <returns>The cheapest of some spots to get to, or null when none can be reached.</returns>
    public (WorldPoint Spot, double Cost)? Cheapest(IEnumerable<WorldPoint> spots)
    {
        (WorldPoint Spot, double Cost)? best = null;
        foreach (var spot in spots)
        {
            if (cost.TryGetValue(spot, out var seconds) && (best is null || seconds < best.Value.Cost))
            {
                best = (spot, seconds);
            }
        }

        return best;
    }

    /// <summary>The next spot on the way. The start itself when already there.</summary>
    public WorldPoint FirstStepTo(WorldPoint goal)
    {
        while (goal != start && before[goal] != start)
        {
            goal = before[goal];
        }

        return goal;
    }
}
