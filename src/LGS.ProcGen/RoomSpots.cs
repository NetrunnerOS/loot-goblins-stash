using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// Free floor tiles of one room, leaving out the ones that would block a way in and corners too
/// tight for the Hobgoblin.
/// </summary>
internal sealed class RoomSpots
{
    private readonly DungeonRoom _room;
    private readonly List<GridPoint> _free;
    private readonly HashSet<GridPoint> _preferred = [];

    public RoomSpots(DungeonRoom room, Dungeon dungeon)
    {
        _room = room;
        var hidden = dungeon.HiddenPassage is null ? [] : new[] { dungeon.HiddenPassage.Route };
        var outside = dungeon.Corridors.Concat(dungeon.Tunnels).Concat(hidden)
            .Where(passage => passage.FromRoom == room.Index || passage.ToRoom == room.Index)
            .SelectMany(passage => passage.Tiles)
            .Where(tile => !room.Contains(tile))
            .ToHashSet();
        _free = [.. room.Floor
            .Where(tile => FitsHobgoblin(tile) && !Beside(tile).Any(outside.Contains))
            .OrderBy(tile => tile.Y)
            .ThenBy(tile => tile.X)];
    }

    public int Count => _free.Count;

    /// <summary>Later things land beside this tile while there is room, like gear by a body.</summary>
    public void PreferBeside(GridPoint tile) => _preferred.UnionWith(Beside(tile));

    public void Remove(GridPoint tile) => _free.Remove(tile);

    public GridPoint? Take(RandomStream random)
    {
        var near = _free.Where(_preferred.Contains).ToArray();
        return TakeFrom(near.Length > 0 ? near : _free, random);
    }

    /// <summary>A tile against a wall while there is one, so that exits do not stand in the way.</summary>
    public GridPoint? TakeForExit(RandomStream random)
    {
        var byWall = _free.Where(tile => Beside(tile).Any(next => !_room.Contains(next))).ToArray();
        return TakeFrom(byWall.Length > 0 ? byWall : _free, random);
    }

    private bool FitsHobgoblin(GridPoint tile) => Passage.Brush(new GridPoint(tile.X - 1, tile.Y - 1), 2)
        .Any(corner => Passage.Brush(corner, 2).All(_room.Contains));

    private GridPoint? TakeFrom(IReadOnlyList<GridPoint> pool, RandomStream random)
    {
        if (pool.Count == 0)
        {
            return null;
        }

        var tile = pool[random.Next(0, pool.Count - 1)];
        _free.Remove(tile);
        return tile;
    }

    private static GridPoint[] Beside(GridPoint tile) =>
        [new(tile.X + 1, tile.Y), new(tile.X - 1, tile.Y), new(tile.X, tile.Y + 1), new(tile.X, tile.Y - 1)];
}
