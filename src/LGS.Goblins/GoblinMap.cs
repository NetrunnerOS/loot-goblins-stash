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

    /// <summary>A corridor under water, which slows everyone down.</summary>
    FLOODED,
}

/// <summary>
/// Where one goblin can go on a floor: rooms, corridors, the tunnels it fits in, and a hidden
/// passage once it is open.
/// </summary>
public sealed class GoblinMap
{
    /// <summary>How far beside an opening a goblin that walks straight at the wall still gets in.</summary>
    private const double CornerHelpM = 0.8;

    private const double CornerStepM = 0.1;

    private const double Tolerance = 1e-9;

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
        foreach (var tile in dungeon.Flooded.Where(tile => !rooms.Contains(tile)))
        {
            _open[tile] = Ground.FLOODED;
        }
    }

    public IReadOnlyCollection<GridPoint> Tiles => _open.Keys;

    /// <summary>False when it still has to be opened, or when there is none.</summary>
    public bool PassageOpen { get; private set; }

    /// <summary>The tiles at each end of the hidden passage, just outside the rooms it joins. Empty when there is none.</summary>
    public IReadOnlyList<IReadOnlyList<GridPoint>> PassageMouths { get; }

    public bool IsOpen(GridPoint tile) => _open.ContainsKey(tile);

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

    /// <summary>
    /// Moves as far as walls allow. Walking into one at 45 degrees or less slides along it at full speed, and
    /// walking straight into one just beside an opening slips into the opening.
    /// </summary>
    /// <param name="vents">False for a goblin that a curse keeps out of vents.</param>
    public WorldPoint Move(WorldPoint origin, double dx, double dy, bool vents = true)
    {
        // Short steps, so that nothing solid is ever skipped.
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)) / (WorldPoint.TileM / 2)));
        var position = origin;
        for (var i = 0; i < steps; i++)
        {
            position = Step(position, dx / steps, dy / steps, vents);
        }

        return position;
    }

    private WorldPoint Step(WorldPoint origin, double dx, double dy, bool vents)
    {
        var position = Slide(Slide(origin, dx, alongX: true, vents), dy, alongX: false, vents);
        var (movedX, movedY) = (Math.Abs(position.X - origin.X), Math.Abs(position.Y - origin.Y));
        var stoppedX = movedX < Math.Abs(dx) - Tolerance;
        var stoppedY = movedY < Math.Abs(dy) - Tolerance;
        if (stoppedX == stoppedY)
        {
            // Free, or stuck in a corner.
            return position;
        }

        // What the wall took goes into the way that is still open.
        var (along, done, into) = stoppedX ? (dy, movedX, dx) : (dx, movedY, dy);
        var left = Math.Sqrt(Math.Max(0, (dx * dx) + (dy * dy) - (done * done)));
        if (along == 0)
        {
            return SlipIn(position, into, left, intoX: stoppedX, vents);
        }

        var more = Math.Min(left, Math.Abs(along) * Math.Sqrt(2)) - Math.Abs(along);
        return more > 0 ? Slide(position, Math.Sign(along) * more, alongX: !stoppedX, vents) : position;
    }

    /// <summary>Goes sideways, towards the nearest opening in the wall ahead.</summary>
    private WorldPoint SlipIn(WorldPoint origin, double into, double metres, bool intoX, bool vents)
    {
        var (left, right) = (true, true);
        for (var aside = CornerStepM; aside <= CornerHelpM + Tolerance; aside += CornerStepM)
        {
            left = left && Fits(At(-aside, 0), vents);
            right = right && Fits(At(aside, 0), vents);
            var ahead = Math.Sign(into) * CornerStepM;
            if (left && Fits(At(-aside, ahead), vents))
            {
                return At(-Math.Min(aside, metres), 0);
            }

            if (right && Fits(At(aside, ahead), vents))
            {
                return At(Math.Min(aside, metres), 0);
            }
        }

        return origin;

        WorldPoint At(double aside, double ahead) => intoX
            ? new WorldPoint(origin.X + ahead, origin.Y + aside)
            : new WorldPoint(origin.X + aside, origin.Y + ahead);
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
            if (ground == Ground.FLOOR || _open.GetValueOrDefault(tile, Ground.CULVERT) is not (Ground.FLOOR or Ground.FLOODED))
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
