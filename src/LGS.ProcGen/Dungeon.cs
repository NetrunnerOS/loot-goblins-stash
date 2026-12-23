using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>A main room or a den. Positions and sizes are in tiles (1 tile = 2 m).</summary>
public sealed record DungeonRoom(int Index, GridPoint Origin, GridFootprint Size, int LootBudgetGP)
{
    /// <summary>What a main room is for. Null for a den.</summary>
    public RoomArchetypeId? Archetype { get; init; }

    public GridPoint Center => new(Origin.X + (Size.Width / 2), Origin.Y + (Size.Height / 2));

    public bool Contains(GridPoint tile) =>
        tile.X >= Origin.X && tile.X < Origin.X + Size.Width &&
        tile.Y >= Origin.Y && tile.Y < Origin.Y + Size.Height;
}

public enum PassageKind
{
    /// <summary>Two tiles wide. Everyone fits.</summary>
    CORRIDOR,

    /// <summary>Two tiles wide. Every goblin fits, heroes do not.</summary>
    CULVERT,

    /// <summary>One tile wide. Every goblin but the Hobgoblin fits.</summary>
    VENT,

    /// <summary>Two tiles wide. See <see cref="HiddenPassage"/>.</summary>
    HIDDEN,
}

public enum HiddenPassageKind
{
    /// <summary>Must be smashed open.</summary>
    CRACKED_WALL,

    /// <summary>Must be unbolted.</summary>
    BOLTED_SHORTCUT,

    /// <summary>Open, but home to Sump-Warden Murk.</summary>
    CANAL,

    /// <summary>Open, but home to the Carrion Rooks.</summary>
    RAFTERS,
}

public enum SecretBoon
{
    GOLD_HOARD,
    RARE_ITEM,

    /// <summary>The corpse of a famous hero, still wearing their gear.</summary>
    FALLEN_LEGEND,
}

/// <summary>
/// A super secret room. What it holds comes on top of the floor's loot budget and is filled in
/// with the rest of the loot, so <see cref="DungeonRoom.LootBudgetGP"/> is 0 here.
/// </summary>
public sealed record SecretRoom(SecretBoon Boon, DungeonRoom Room);

/// <summary>
/// A rare secret way between two main rooms that skips at least one other, or from a main room to
/// a <see cref="ProcGen.SecretRoom"/>. It never joins a tunnel. Finding, opening and guarding it
/// are for the turns that add movement and monsters.
/// </summary>
public sealed record HiddenPassage(HiddenPassageKind Kind, Passage Route, SecretRoom? SecretRoom);

/// <summary>
/// A way between two rooms. <paramref name="Path"/> is in walking order; a passage two tiles wide
/// also covers the tiles right of and below its path.
/// </summary>
public sealed record Passage(PassageKind Kind, int FromRoom, int ToRoom, IReadOnlyList<GridPoint> Path)
{
    public int Width => Kind == PassageKind.VENT ? 1 : 2;

    /// <summary>All tiles covered, which can include floor of the two rooms it joins.</summary>
    public IEnumerable<GridPoint> Tiles => Path.SelectMany(tile => Brush(tile, Width)).Distinct();

    internal static IEnumerable<GridPoint> Brush(GridPoint tile, int width)
    {
        for (var y = 0; y < width; y++)
        {
            for (var x = 0; x < width; x++)
            {
                yield return new GridPoint(tile.X + x, tile.Y + y);
            }
        }
    }
}

/// <summary>
/// <paramref name="Rooms"/> runs in walking order: the entrance is first and the vault is last.
/// Room indexes carry on into <paramref name="Dens"/>, which only tunnels reach. Most floors
/// have no hidden passage.
/// </summary>
public sealed record Dungeon(
    long Seed,
    int FloorNumber,
    FloorId Theme,
    GridFootprint Size,
    IReadOnlyList<DungeonRoom> Rooms,
    IReadOnlyList<DungeonRoom> Dens,
    IReadOnlyList<Passage> Corridors,
    IReadOnlyList<Passage> Tunnels,
    HiddenPassage? HiddenPassage);
