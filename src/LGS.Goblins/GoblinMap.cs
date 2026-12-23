using LGS.Core.Model;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

public enum Ground
{
    FLOOR,
    CULVERT,

    /// <summary>Too low to stand up in.</summary>
    VENT,

    /// <summary>Water, which slows a goblin down.</summary>
    CANAL,

    /// <summary>Beams that are only safe to cross crouched.</summary>
    RAFTERS,
}

/// <summary>
/// Where one goblin can go on a floor: rooms, corridors, the tunnels it fits in, and a hidden
/// passage once it is open.
/// </summary>
public sealed class GoblinMap
{
    private const double ThrowStepM = 0.1;

    private readonly Dictionary<GridPoint, Ground> _open = [];
    private readonly HiddenPassage? _hidden;
    private readonly double _halfBody;

    /// <param name="bodyWidthM">A little less than the narrowest way it fits through.</param>
    public GoblinMap(Dungeon dungeon, VentilationProfile fits, double bodyWidthM, bool passageOpen)
    {
        _halfBody = bodyWidthM / 2;
        _hidden = dungeon.HiddenPassage;
        PassageOpen = passageOpen || _hidden?.Kind is HiddenPassageKind.CANAL or HiddenPassageKind.RAFTERS;

        var rooms = dungeon.AllRooms.SelectMany(room => room.Floor)
            .Concat(_hidden?.SecretRoom?.Room.Floor ?? Enumerable.Empty<GridPoint>())
            .ToHashSet();
        PassageMouths = _hidden is null
            ? []
            : [.. new[] { _hidden.Route.Path[0], _hidden.Route.Path[^1] }
                .Select(end => (IReadOnlyList<GridPoint>)
                    [.. Brush(end, _hidden.Route.Width).Where(tile => !rooms.Contains(tile))])];

        // Where kinds share a tile, the later and roomier one counts.
        if (PassageOpen && _hidden is not null)
        {
            AddPassage();
        }

        foreach (var tunnel in dungeon.Tunnels.Where(tunnel => tunnel.Kind == PassageKind.VENT && fits.OneTileVents))
        {
            Add(tunnel.Tiles, Ground.VENT);
        }

        foreach (var tunnel in dungeon.Tunnels.Where(tunnel => tunnel.Kind == PassageKind.CULVERT && fits.TwoTileCulverts))
        {
            Add(tunnel.Tiles, Ground.CULVERT);
        }

        Add(dungeon.Corridors.SelectMany(corridor => corridor.Tiles).Concat(rooms), Ground.FLOOR);
    }

    public IReadOnlyCollection<GridPoint> Tiles => _open.Keys;

    /// <summary>False when it still has to be opened, or when there is none.</summary>
    public bool PassageOpen { get; private set; }

    /// <summary>The tiles at each end of the hidden passage, just outside the rooms it joins. Empty when there is none.</summary>
    public IReadOnlyList<IReadOnlyList<GridPoint>> PassageMouths { get; }

    public Ground GroundAt(WorldPoint point) => _open.GetValueOrDefault(point.Tile);

    public void OpenPassage()
    {
        if (!PassageOpen && _hidden is not null)
        {
            PassageOpen = true;
            AddPassage();
        }
    }

    /// <summary>True when nothing solid is between a point and the middle of a tile. The tile itself may be solid.</summary>
    public bool CanSee(WorldPoint from, GridPoint tile) =>
        from.CanSee(WorldPoint.MiddleOf(tile), passed => passed == tile || _open.ContainsKey(passed));

    /// <summary>True when nothing solid is between two spots.</summary>
    public bool CanSee(WorldPoint from, WorldPoint to) => from.CanSee(to, _open.ContainsKey);

    /// <summary>The last spot on a straight line before anything solid.</summary>
    internal WorldPoint LastOpenSpot(WorldPoint from, WorldPoint to)
    {
        var last = from;
        while (last != to)
        {
            var next = last.Toward(to, ThrowStepM);
            if (!CanSee(last, next))
            {
                break;
            }

            last = next;
        }

        return last;
    }

    /// <param name="vents">False for a goblin that a curse keeps out of vents.</param>
    public bool Fits(WorldPoint position, bool vents = true) =>
        TilesUnder(position).All(tile => _open.TryGetValue(tile, out var ground) && (vents || ground != Ground.VENT));

    /// <summary>True when any part of the body is in a vent.</summary>
    public bool IsInVent(WorldPoint position) => TilesUnder(position).Any(tile => _open.GetValueOrDefault(tile) == Ground.VENT);

    private IEnumerable<GridPoint> TilesUnder(WorldPoint position)
    {
        var (left, right) = (TileAt(position.X - _halfBody), LastTileAt(position.X + _halfBody));
        var (top, bottom) = (TileAt(position.Y - _halfBody), LastTileAt(position.Y + _halfBody));
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                yield return new GridPoint(x, y);
            }
        }
    }

    /// <summary>Moves as far as walls allow. Walking into one at an angle slides along it.</summary>
    /// <param name="vents">False for a goblin that a curse keeps out of vents.</param>
    public WorldPoint Move(WorldPoint origin, double dx, double dy, bool vents = true)
    {
        // Short steps, so that nothing solid is ever skipped.
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)) / (WorldPoint.TileM / 2)));
        var position = origin;
        for (var i = 0; i < steps; i++)
        {
            position = Slide(position, dx / steps, alongX: true, vents);
            position = Slide(position, dy / steps, alongX: false, vents);
        }

        return position;
    }

    private WorldPoint Slide(WorldPoint origin, double by, bool alongX, bool vents)
    {
        var start = alongX ? origin.X : origin.Y;
        if (Fits(At(start + by), vents))
        {
            return At(start + by);
        }

        // Stops against the wall it would have entered.
        var wall = by > 0
            ? Math.Floor((start + by + _halfBody) / WorldPoint.TileM) * WorldPoint.TileM
            : Math.Ceiling((start + by - _halfBody) / WorldPoint.TileM) * WorldPoint.TileM;
        var touching = At(by > 0 ? wall - _halfBody : wall + _halfBody);
        return Fits(touching, vents) ? touching : origin;

        WorldPoint At(double value) => alongX ? origin with { X = value } : origin with { Y = value };
    }

    private void AddPassage() => Add(_hidden!.Route.Tiles, _hidden.Kind switch
    {
        HiddenPassageKind.CANAL => Ground.CANAL,
        HiddenPassageKind.RAFTERS => Ground.RAFTERS,
        _ => Ground.FLOOR,
    });

    private void Add(IEnumerable<GridPoint> tiles, Ground ground)
    {
        foreach (var tile in tiles)
        {
            // Opening a passage later must not flood the rooms it joins.
            if (ground == Ground.FLOOR || _open.GetValueOrDefault(tile, Ground.CULVERT) != Ground.FLOOR)
            {
                _open[tile] = ground;
            }
        }
    }

    // A body that only touches the edge of a tile is not in it.
    private static int TileAt(double metres) => (int)Math.Floor((metres + 1e-9) / WorldPoint.TileM);

    private static int LastTileAt(double metres) => (int)Math.Ceiling((metres - 1e-9) / WorldPoint.TileM) - 1;

    private static IEnumerable<GridPoint> Brush(GridPoint tile, int width) =>
        from y in Enumerable.Range(tile.Y, width)
        from x in Enumerable.Range(tile.X, width)
        select new GridPoint(x, y);
}
