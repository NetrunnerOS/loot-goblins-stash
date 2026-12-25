using Godot;
using LGS.Core.Model;
using LGS.Goblins;
using LGS.Headless;
using LGS.ProcGen;

namespace LGS.Game;

/// <summary>
/// The floor the goblin knows, laid out of the painted tiles that tools/tile-maker makes. Nothing here moves, so it
/// is only drawn again when the goblin finds or sees something else.
/// </summary>
public sealed partial class Stonework : Node2D
{
    /// <summary>After how many tiles a pattern starts again: the floor of rooms, that of tunnels, and walls.</summary>
    private const int FloorRepeat = 6;
    private const int TunnelRepeat = 3;
    private const int WallRepeat = 4;

    /// <summary>How many different pictures there are of each pillar and of each sign of a fight.</summary>
    private const int Variants = 3;

    private readonly GameData _data = null!;
    private readonly HeadlessStage _stage = null!;
    private readonly List<Piece> _pieces = [];
    private readonly HashSet<GridPoint> _lit = [];

    /// <summary>Where the floor has lamps of its own, as on a floor with Bright Lights.</summary>
    private readonly HashSet<GridPoint> _lamps = [];
    private readonly List<(Vector2 At, string Name)> _doors = [];
    private (GoblinSight? Sight, int Explored, bool Door) _laid;
    private string _theme = "";

    public Stonework()
    {
    }

    public Stonework(GameData data, HeadlessStage stage)
    {
        _data = data;
        _stage = stage;
        ShowBehindParent = true;
    }

    /// <summary>The name of each hidden door the goblin has noticed and not opened yet, and where to write it.</summary>
    public IReadOnlyList<(Vector2 At, string Name)> HiddenDoors => _doors;

    /// <summary>What was seen before but is out of sight now is darker.</summary>
    public static Color OutOfSight { get; } = new(0.55f, 0.55f, 0.55f);

    private static Color LampLight { get; } = new(1.25f, 1.1f, 0.75f);

    /// <summary>Call this after every step.</summary>
    public void Update(GoblinSight sight)
    {
        var goblin = _stage.Play.Goblin;
        var known = (sight, sight.Explored.Count, goblin.PassageSpotted && !goblin.PassageOpen);
        if (known == _laid && _lit.SetEquals(sight.InSight))
        {
            return;
        }

        if (known != _laid)
        {
            _laid = known;
            Lay(sight);
        }

        _lit.Clear();
        _lit.UnionWith(sight.InSight);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var piece in _pieces)
        {
            var light = IsLit(piece.Tile) ? Colors.White : OutOfSight;
            DrawTextureRectRegion(piece.Atlas, piece.Place, piece.Region, _lamps.Contains(piece.Tile) ? light * LampLight : light);
        }
    }

    /// <summary>Pillars and doors are as light as the floor beside them.</summary>
    private bool IsLit(GridPoint tile) =>
        _lit.Contains(tile) || (!_stage.Play.Goblin.Map.IsOpen(tile) && Around(tile).Any(_lit.Contains));

    /// <summary>Lays all floor, and then what stands on it, from the back to the front.</summary>
    private void Lay(GoblinSight sight)
    {
        var map = _stage.Play.Goblin.Map;
        var floor = _stage.Floor;
        var plan = new WallPlan(map, sight.Explored);
        _theme = $"env.{floor.Dungeon.Theme.ToString()[..2].ToLowerInvariant()}";
        _pieces.Clear();
        _doors.Clear();
        _lamps.Clear();
        _lamps.UnionWith(sight.Explored.Where(floor.Dungeon.IsLit));
        var pillars = sight.Explored.SelectMany(Around).Where(plan.IsPillar).ToHashSet();
        GridPoint[] tiles = [.. sight.Explored.Concat(pillars).OrderBy(tile => tile.X + tile.Y).ThenBy(tile => tile.X)];
        foreach (var tile in tiles)
        {
            LayFloor(tile, floor, map, plan);
        }

        var mess = floor.Contents.Mess.ToLookup(mess => mess.Tile, mess => mess.Kind.ToString().ToLowerInvariant().Replace('_', '-'));
        foreach (var tile in tiles)
        {
            foreach (var kind in mess[tile])
            {
                Add(tile, $"env.prop.{kind}.{Variant(tile)}", -24, 0);
            }

            if (pillars.Contains(tile))
            {
                Add(tile, $"{_theme}.pillar.{Variant(tile)}", -32, -44);
                continue;
            }

            LayWall(tile, WallSide.LEFT, tile.Y, plan);
            LayWall(tile, WallSide.RIGHT, tile.X, plan);
            LayGrates(tile, map);
            if (plan.IsWall(tile with { X = tile.X + 1 }))
            {
                Add(tile, $"{_theme}.edge.left.{Mod(tile.Y, WallRepeat)}", 0, 8);
            }

            if (plan.IsWall(tile with { Y = tile.Y + 1 }))
            {
                Add(tile, $"{_theme}.edge.right.{Mod(tile.X, WallRepeat)}", -32, 8);
            }
        }

        if (_laid.Door)
        {
            LayHiddenDoor(sight, map, floor.Dungeon.HiddenPassage!.Kind);
        }
    }

    private void LayFloor(GridPoint tile, RunFloor floor, GoblinMap map, WallPlan plan)
    {
        if (tile == floor.Population.WayDown?.Tile)
        {
            Add(tile, $"{_theme}.stairs", -32, -6);
            return;
        }

        // Water looks the same wherever it stands.
        var ground = map.GroundAt(WorldPoint.MiddleOf(tile));
        ground = ground == Ground.FLOODED ? Ground.CANAL : ground;
        var repeat = ground == Ground.FLOOR ? FloorRepeat : TunnelRepeat;
        var number = (Mod(tile.Y, repeat) * repeat) + Mod(tile.X, repeat);
        Add(tile, $"{_theme}.{ground.ToString().ToLowerInvariant()}.{number}", -32, 0);
        if (plan.IsWall(tile with { X = tile.X - 1 }))
        {
            Add(tile, "env.prop.shadow.left", -32, 0);
        }

        if (plan.IsWall(tile with { Y = tile.Y - 1 }))
        {
            Add(tile, "env.prop.shadow.right", -32, 0);
        }
    }

    private void LayWall(GridPoint tile, WallSide side, int along, WallPlan plan)
    {
        if (plan.At(tile, side) is not { } wall)
        {
            return;
        }

        var name = $"{wall.Height.ToString().ToLowerInvariant()}.{NameOf(side)}";
        Add(tile, $"{_theme}.wall.{name}.{Mod(along, WallRepeat)}{(wall.Starts ? "-start" : "")}", side == WallSide.LEFT ? -32 : 0, -80);
        if (wall.Ends)
        {
            Add(tile, $"{_theme}.cap.{name}", side == WallSide.LEFT ? -48 : 32, -72);
        }
    }

    /// <summary>A grate where a vent leaves a room at its back.</summary>
    private void LayGrates(GridPoint tile, GoblinMap map)
    {
        if (GroundAt(tile) == Ground.VENT)
        {
            return;
        }

        if (GroundAt(tile with { X = tile.X - 1 }) == Ground.VENT)
        {
            Add(tile, $"{_theme}.grate.left", -32, -80);
        }

        if (GroundAt(tile with { Y = tile.Y - 1 }) == Ground.VENT)
        {
            Add(tile, $"{_theme}.grate.right", 0, -80);
        }

        Ground GroundAt(GridPoint at) => map.GroundAt(WorldPoint.MiddleOf(at));
    }

    /// <summary>Where a wall shows its face the door is in it. Elsewhere it lies flat behind the edge of the floor.</summary>
    private void LayHiddenDoor(GoblinSight sight, GoblinMap map, HiddenPassageKind kind)
    {
        var (picture, name) = kind == HiddenPassageKind.CRACKED_WALL ? ("cracked", "Cracked wall") : ("bolted", "Bolted door");
        foreach (var mouth in map.PassageMouths)
        {
            GridPoint[] seen = [.. mouth.Where(tile => Around(tile).Any(sight.Explored.Contains))];
            if (seen.Length == 0)
            {
                continue;
            }

            // Above a door in a wall, and below one in front of the floor, so that the goblin does not cover it.
            var inWall = false;
            foreach (var tile in seen)
            {
                inWall |= LayHiddenDoor(tile, picture, sight.Explored);
            }

            var middles = seen.Select(Look.MiddleOf).ToArray();
            _doors.Add((new Vector2(middles.Average(at => at.X), middles.Average(at => at.Y) + (inWall ? -40 : 32)), name));
        }
    }

    /// <summary>True when the door is in a wall.</summary>
    private bool LayHiddenDoor(GridPoint tile, string picture, IReadOnlySet<GridPoint> explored)
    {
        var (right, below) = (tile with { X = tile.X + 1 }, tile with { Y = tile.Y + 1 });
        if (explored.Contains(right))
        {
            Add(right, $"{_theme}.door.{picture}.left", -32, -80);
        }

        if (explored.Contains(below))
        {
            Add(below, $"{_theme}.door.{picture}.right", 0, -80);
        }

        if (explored.Contains(tile with { X = tile.X - 1 }) || explored.Contains(tile with { Y = tile.Y - 1 }))
        {
            Add(tile, $"{_theme}.slab.{picture}", -32, 0);
        }

        return explored.Contains(right) || explored.Contains(below);
    }

    /// <param name="x">Pixels from the corner of the tile that is at the top of the screen.</param>
    /// <param name="y">The same, downwards.</param>
    private void Add(GridPoint tile, string key, float x, float y)
    {
        var (atlas, region) = _data.Picture(key);
        var corner = Look.MiddleOf(tile) - new Vector2(0, Look.HalfTile.Y);
        _pieces.Add(new Piece(atlas, region, new Rect2(corner + new Vector2(x, y), region.Size), tile));
    }

    private static IEnumerable<GridPoint> Around(GridPoint tile) =>
    [
        tile with { X = tile.X - 1 }, tile with { X = tile.X + 1 }, tile with { Y = tile.Y - 1 }, tile with { Y = tile.Y + 1 },
    ];

    private static string NameOf(WallSide side) => side == WallSide.LEFT ? "left" : "right";

    private static int Variant(GridPoint tile) => Mod((tile.X * 7) + (tile.Y * 5), Variants);

    private static int Mod(int number, int by) => ((number % by) + by) % by;

    private readonly record struct Piece(Texture2D Atlas, Rect2 Region, Rect2 Place, GridPoint Tile);
}
