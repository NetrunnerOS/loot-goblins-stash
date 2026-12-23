using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// Notices when a goblin has crawled a tunnel from one end to the other. Leaving it, even into another tunnel, starts it over.
/// Tunnels can share tiles, so more than one can be under way.
/// </summary>
internal sealed class TunnelCrawl
{
    private readonly Tunnel[] _tunnels;

    public TunnelCrawl(Dungeon dungeon, IReadOnlySet<int> crawled)
    {
        var open = dungeon.AllRooms.SelectMany(room => room.Floor).Concat(dungeon.Corridors.SelectMany(corridor => corridor.Tiles)).ToHashSet();
        _tunnels =
        [
            .. dungeon.Tunnels
                .Select((tunnel, index) => new Tunnel(index, [.. tunnel.Tiles], End(tunnel, tunnel.Path), End(tunnel, tunnel.Path.Reverse())))
                .Where(tunnel => !crawled.Contains(tunnel.Index)),
        ];

        // A path can begin on the floor of its room. The end is the first step with rock all around, which nobody can get past.
        HashSet<GridPoint> End(Passage tunnel, IEnumerable<GridPoint> path) => path
            .Select(step => (tunnel with { Path = [step] }).Tiles.ToHashSet())
            .FirstOrDefault(tiles => !tiles.Overlaps(open)) ?? [];
    }

    /// <returns>Tunnels that the goblin has now seen both ends of, by index. Each is returned once.</returns>
    public IReadOnlyList<int> Enter(GridPoint tile)
    {
        List<int>? done = null;
        foreach (var tunnel in _tunnels)
        {
            var isInside = tunnel.Tiles.Contains(tile);
            tunnel.SawStart = isInside && (tunnel.SawStart || tunnel.Start.Contains(tile));
            tunnel.SawEnd = isInside && (tunnel.SawEnd || tunnel.End.Contains(tile));
            if (tunnel is { SawStart: true, SawEnd: true, IsDone: false })
            {
                tunnel.IsDone = true;
                (done ??= []).Add(tunnel.Index);
            }
        }

        return done ?? (IReadOnlyList<int>)[];
    }

    private sealed class Tunnel(int index, HashSet<GridPoint> tiles, HashSet<GridPoint> start, HashSet<GridPoint> end)
    {
        public int Index { get; } = index;

        public HashSet<GridPoint> Tiles { get; } = tiles;

        public HashSet<GridPoint> Start { get; } = start;

        public HashSet<GridPoint> End { get; } = end;

        public bool SawStart { get; set; }

        public bool SawEnd { get; set; }

        public bool IsDone { get; set; }
    }
}
