using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// A main room, side room, den or secret room. Positions and sizes are in tiles (1 tile = 2 m).
/// <paramref name="Origin"/> and <paramref name="Size"/> are the rectangle around it, which odd
/// shapes do not fill.
/// </summary>
public sealed record DungeonRoom(int Index, GridPoint Origin, GridFootprint Size, int LootBudgetGP)
{
    public required RoomShape Shape { get; init; }

    public required IReadOnlySet<GridPoint> Floor { get; init; }

    /// <summary>What a main or side room is for. Null for a den or secret room.</summary>
    public RoomArchetypeId? Archetype { get; init; }

    /// <summary>Always floor, whatever the shape.</summary>
    public GridPoint Center => new(Origin.X + ((Size.Width - 1) / 2), Origin.Y + ((Size.Height - 1) / 2));

    public bool Contains(GridPoint tile) => Floor.Contains(tile);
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
/// <paramref name="Rooms"/> runs in walking order: the entrance is first. The last one is the vault on
/// a theme's third floor, and an ordinary hall on its other floors.
/// Room indexes carry on into <paramref name="Branches"/>, the side rooms off that route, and then
/// into <paramref name="Dens"/>, which only tunnels reach. <paramref name="Corridors"/> lists the
/// main route first, then one per side room, then those that close a loop. A vault only ever has
/// one. Most floors have no hidden passage.
/// </summary>
public sealed record Dungeon(
    long Seed,
    int FloorNumber,
    FloorId Theme,
    GridFootprint Size,
    IReadOnlyList<DungeonRoom> Rooms,
    IReadOnlyList<DungeonRoom> Branches,
    IReadOnlyList<DungeonRoom> Dens,
    IReadOnlyList<Passage> Corridors,
    IReadOnlyList<Passage> Tunnels,
    HiddenPassage? HiddenPassage)
{
    /// <summary>What is odd about the floor.</summary>
    public MoodId Mood { get; init; }

    /// <summary>Every tile of a corridor that is under water. Rooms and tunnels stay dry. Empty on most floors.</summary>
    public IEnumerable<GridPoint> Flooded => Mood == MoodId.FLOODED
        ? Corridors.SelectMany(corridor => corridor.Tiles)
            .Except(Rooms.Concat(Branches).SelectMany(room => room.Floor))
        : [];

    /// <summary>True in main rooms and side rooms when the floor has its lights on.</summary>
    public bool IsLit(GridPoint tile) => Mood == MoodId.BRIGHT_LIGHTS &&
        (Rooms.Any(room => room.Contains(tile)) || Branches.Any(room => room.Contains(tile)));

    /// <summary>Main rooms, side rooms and dens, in index order. Leaves out a secret room.</summary>
    public IEnumerable<DungeonRoom> AllRooms => Rooms.Concat(Branches).Concat(Dens);
}
