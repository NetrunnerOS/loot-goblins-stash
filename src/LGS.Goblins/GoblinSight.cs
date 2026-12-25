using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// What the player knows of a floor. A room stays dark until the goblin has been in it, and tunnels and
/// corridors until it has been near, except for a goblin with the Stolen Map trick. Loot stays where it was last seen. Only for showing the floor: it
/// changes nothing and is not saved, so a loaded floor starts dark again.
/// </summary>
public sealed class GoblinSight
{
    private readonly GoblinOnFloor _goblin;
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly double _passageM;
    private readonly double _lanternMult;
    private readonly int _peekTiles;
    private readonly bool _watchesAll;
    private readonly List<(GridPoint[] Grate, DungeonRoom Room)> _grates = [];
    private readonly Dictionary<GridPoint, DungeonRoom> _roomAt = [];
    private readonly HashSet<GridPoint> _explored = [];
    private readonly HashSet<GridPoint> _inSight = [];
    private readonly Dictionary<string, LootOnFloor> _loot = new(StringComparer.Ordinal);

    /// <param name="watchesAll">True at home, where the goblin has peepholes everywhere.</param>
    public GoblinSight(GoblinOnFloor goblin, Run run, RunFloor floor, Tuning tuning, bool watchesAll = false)
    {
        _watchesAll = watchesAll;
        _goblin = goblin;
        _run = run;
        _floor = floor;
        _passageM = tuning.Value("view.passageM");
        _lanternMult = tuning.Value("carry.lantern.viewMult");
        IEnumerable<DungeonRoom> rooms = floor.Dungeon.AllRooms;
        if (floor.Dungeon.HiddenPassage?.SecretRoom is { } secret)
        {
            rooms = rooms.Append(secret.Room);
        }

        foreach (var room in rooms)
        {
            foreach (var tile in room.Floor)
            {
                _roomAt[tile] = room;
            }
        }

        _peekTiles = (int)tuning.Value("perk.vent.peekTiles");
        if (run.Perks.Has(PerkIds.VentGremlin))
        {
            FindGrates();
        }

        if (run.Perks.Has(TrickId.STOLEN_MAP))
        {
            _explored.UnionWith(goblin.Map.Tiles);
        }

        Look();
    }

    public IReadOnlySet<GridPoint> Explored => _explored;

    /// <summary>Explored tiles with nothing solid between them and the goblin.</summary>
    public IReadOnlySet<GridPoint> InSight => _inSight;

    /// <summary>Loot in explored places, where the goblin last saw it.</summary>
    public IReadOnlyCollection<LootOnFloor> Loot => _loot.Values;

    /// <summary>Where a carried Astral Compass points: at the dumbwaiter, even before the goblin has found it. Null without a compass or a dumbwaiter that works.</summary>
    public GridPoint? CompassPoint =>
        _floor.HasWayHome && _run.Sack.Items.Any(item => item.Def.Id == TreasureIds.StarCompass) ? _floor.Population.WayHome.Tile : null;

    /// <summary>Null in a corridor, a tunnel or a hidden passage.</summary>
    public DungeonRoom? RoomAt(GridPoint tile) => _roomAt.GetValueOrDefault(tile);

    /// <summary>True when nothing solid hides someone from the goblin, however dark it is there.</summary>
    public bool CanSee(WorldPoint point) =>
        _watchesAll || _goblin.Map.CanSee(_goblin.Position, point.Tile) || Peeked.Any(room => room.Contains(point.Tile));

    /// <summary>With the perk for it, a goblin at the end of a vent sees all of the room behind the grate.</summary>
    private IEnumerable<DungeonRoom> Peeked =>
        _grates.Where(grate => grate.Grate.Contains(_goblin.Position.Tile)).Select(grate => grate.Room);

    /// <summary>Call this after every step.</summary>
    public void Look()
    {
        if (_watchesAll)
        {
            _explored.UnionWith(_goblin.Map.Tiles);
            _inSight.UnionWith(_goblin.Map.Tiles);
            LookForLoot();
            return;
        }

        if (RoomAt(_goblin.Position.Tile) is { } room)
        {
            _explored.UnionWith(room.Floor);
        }

        _inSight.Clear();
        var passageM = _passageM * (_goblin.Glows ? _lanternMult : 1);
        foreach (var tile in _goblin.Map.Tiles)
        {
            var known = _explored.Contains(tile);
            if (!known && (_roomAt.ContainsKey(tile) ||
                _goblin.Position.DistanceTo(WorldPoint.MiddleOf(tile)) > passageM))
            {
                continue;
            }

            if (_goblin.Map.CanSee(_goblin.Position, tile))
            {
                _explored.Add(tile);
                _inSight.Add(tile);
            }
        }

        foreach (var peeked in Peeked)
        {
            _explored.UnionWith(peeked.Floor);
            _inSight.UnionWith(peeked.Floor);
        }

        LookForLoot();
    }

    private void FindGrates()
    {
        var rooms = _floor.Dungeon.AllRooms.ToDictionary(room => room.Index);
        foreach (var vent in _floor.Dungeon.Tunnels.Where(tunnel => tunnel.Kind == PassageKind.VENT))
        {
            var inside = vent.Path.Where(tile => !_roomAt.ContainsKey(tile)).ToArray();
            _grates.Add(([.. inside.Take(_peekTiles)], rooms[vent.FromRoom]));
            _grates.Add(([.. inside.TakeLast(_peekTiles)], rooms[vent.ToRoom]));
        }
    }

    private void LookForLoot()
    {
        foreach (var gone in _loot.Values.Where(loot => _inSight.Contains(loot.Tile)).ToArray())
        {
            _loot.Remove(gone.Item.InstanceId);
        }

        var there = _floor.Contents.Loot
            .Where(loot => !_run.Taken.Contains(loot.Item.InstanceId))
            .Select(loot => new LootOnFloor(loot.Item, loot.Tile))
            .Concat(_run.Dropped.Select(dropped => new LootOnFloor(dropped.Item, dropped.Tile)));
        foreach (var loot in there.Where(loot => _inSight.Contains(loot.Tile)))
        {
            _loot[loot.Item.InstanceId] = loot;
        }

        // The goblin knows what is in its own sack.
        foreach (var carried in _run.Sack.Items)
        {
            _loot.Remove(carried.Instance.InstanceId);
        }
    }
}
