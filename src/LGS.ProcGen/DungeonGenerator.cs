using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// PROPOSED stages 1 and 2 of dungeon generation: the seed and loot budget, then the heroes'
/// main route. The route is a random walk over a coarse grid that never revisits a cell, with
/// one room of random size and position in each cell it visits.
/// </summary>
public sealed class DungeonGenerator
{
    private static readonly GridPoint[] Directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly int _firstFloorMinRooms;
    private readonly int _roomsPerFloor;
    private readonly int _extraRooms;
    private readonly int _cell;
    private readonly int _minRoom;
    private readonly int _maxRoom;
    private readonly double _campMin;
    private readonly double _campMax;
    private readonly double _vaultMin;
    private readonly double _vaultMax;

    public DungeonGenerator(Tuning tuning)
    {
        _firstFloorMinRooms = (int)tuning.Value("procgen.spine.firstFloorMinRooms");
        _roomsPerFloor = (int)tuning.Value("procgen.spine.roomsPerFloor");
        _extraRooms = (int)tuning.Value("procgen.spine.extraRoomsMax");
        _cell = (int)tuning.Value("procgen.room.cellTiles");
        _minRoom = (int)tuning.Value("procgen.room.minTiles");
        _maxRoom = (int)tuning.Value("procgen.room.maxTiles");
        _campMin = tuning.Value("procgen.camp.positionMin");
        _campMax = tuning.Value("procgen.camp.positionMax");
        _vaultMin = tuning.Value("procgen.vault.lootShareMin");
        _vaultMax = tuning.Value("procgen.vault.lootShareMax");

        // A route needs an entrance, a fight, a camp and a vault. Rooms keep a one-tile wall.
        if (_firstFloorMinRooms < 4 || _minRoom < 3 || _maxRoom < _minRoom || _maxRoom > _cell - 2)
        {
            throw new DataValidationException(
                "Tuning data is invalid.", ["procgen: room counts or sizes do not fit together."]);
        }
    }

    /// <summary>Use <see cref="RandomStream.FreshSeed"/> for a new run, or an old seed to replay one.</summary>
    public Dungeon Generate(FloorDef floor, long seed)
    {
        var layout = new RandomStream(seed, $"{floor.Id}.layout");
        var minRooms = _firstFloorMinRooms + (_roomsPerFloor * (floor.Index - 1));
        var count = layout.Next(minRooms, minRooms + _extraRooms);

        var cells = Walk(count, layout);
        var archetypes = Archetypes(count, layout);
        var loot = Loot(archetypes, floor.LootBudgetGP, new RandomStream(seed, $"{floor.Id}.loot"));

        var rooms = cells.Select((cell, index) =>
        {
            var size = new GridFootprint(layout.Next(_minRoom, _maxRoom), layout.Next(_minRoom, _maxRoom));
            var origin = new GridPoint(
                (cell.X * _cell) + layout.Next(1, _cell - size.Width - 1),
                (cell.Y * _cell) + layout.Next(1, _cell - size.Height - 1));
            return new SpineRoom(index, archetypes[index], origin, size, loot[index]);
        }).ToArray();

        var corridors = rooms.Zip(rooms.Skip(1), Connect).ToArray();
        var bounds = new GridFootprint(
            (cells.Max(cell => cell.X) + 1) * _cell,
            (cells.Max(cell => cell.Y) + 1) * _cell);
        return new Dungeon(seed, floor.Id, bounds, rooms, corridors);
    }

    /// <summary>Visits <paramref name="count"/> different cells, backing out of dead ends.</summary>
    private static GridPoint[] Walk(int count, RandomStream random)
    {
        var path = new List<GridPoint> { new(0, 0) };
        var visited = new HashSet<GridPoint>(path);
        Extend();

        var left = path.Min(cell => cell.X);
        var top = path.Min(cell => cell.Y);
        return [.. path.Select(cell => new GridPoint(cell.X - left, cell.Y - top))];

        bool Extend()
        {
            if (path.Count == count)
            {
                return true;
            }

            var last = path[^1];
            var order = Directions.ToArray();
            random.Shuffle(order);
            foreach (var step in order)
            {
                var next = new GridPoint(last.X + step.X, last.Y + step.Y);
                if (!visited.Add(next))
                {
                    continue;
                }

                path.Add(next);
                if (Extend())
                {
                    return true;
                }

                path.RemoveAt(path.Count - 1);
                visited.Remove(next);
            }

            return false;
        }
    }

    private RoomArchetypeId[] Archetypes(int count, RandomStream random)
    {
        var last = count - 1;
        var campFrom = Math.Clamp((int)Math.Ceiling(last * _campMin), 2, last - 1);
        var campTo = Math.Clamp((int)Math.Floor(last * _campMax), campFrom, last - 1);
        var camp = random.Next(campFrom, campTo);

        // Room 1 is always a fight, so heroes have a reason to need the camp.
        return [.. Enumerable.Range(0, count).Select(index =>
            index == last ? RoomArchetypeId.HIGH_SECURITY_VAULT
            : index == camp ? RoomArchetypeId.CAMP_ALCOVE
            : index == 0 ? RoomArchetypeId.HERO_SPINE_HUB
            : index == 1 || random.Next(0, 1) == 0 ? RoomArchetypeId.SKIRMISH
            : RoomArchetypeId.HERO_SPINE_HUB)];
    }

    /// <summary>Splits the whole budget: none at the entrance, a big share in the vault.</summary>
    private int[] Loot(RoomArchetypeId[] rooms, int budget, RandomStream random)
    {
        var loot = new int[rooms.Length];
        var vaultShare = _vaultMin + (random.NextDouble() * (_vaultMax - _vaultMin));
        loot[^1] = (int)Math.Round(budget * vaultShare);

        var weights = rooms.Select((_, index) => index == 0 || index == rooms.Length - 1 ? 0 : random.Next(50, 150))
            .ToArray();
        var remaining = budget - loot[^1];
        var weightLeft = weights.Sum();
        for (var index = 1; index < rooms.Length - 1; index++)
        {
            loot[index] = (int)((long)remaining * weights[index] / weightLeft);
            remaining -= loot[index];
            weightLeft -= weights[index];
        }

        return loot;
    }

    // Leaves along the axis that joins the two cells, so it stays inside those cells.
    private Corridor Connect(SpineRoom from, SpineRoom to)
    {
        var (start, end) = (from.Center, to.Center);
        var sideways = start.X / _cell != end.X / _cell;
        var corner = sideways ? new GridPoint(end.X, start.Y) : new GridPoint(start.X, end.Y);
        return new Corridor(from.Index, to.Index, [.. Line(start, corner), .. Line(corner, end).Skip(1)]);
    }

    private static IEnumerable<GridPoint> Line(GridPoint from, GridPoint to)
    {
        var step = new GridPoint(Math.Sign(to.X - from.X), Math.Sign(to.Y - from.Y));
        for (var tile = from; tile != to; tile = new GridPoint(tile.X + step.X, tile.Y + step.Y))
        {
            yield return tile;
        }

        yield return to;
    }
}
