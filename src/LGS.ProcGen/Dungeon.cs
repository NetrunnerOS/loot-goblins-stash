using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>A room on the heroes' main route. Positions and sizes are in tiles (1 tile = 2 m).</summary>
public sealed record SpineRoom(
    int Index,
    RoomArchetypeId Archetype,
    GridPoint Origin,
    GridFootprint Size,
    int LootBudgetGP)
{
    public GridPoint Center => new(Origin.X + (Size.Width / 2), Origin.Y + (Size.Height / 2));

    public bool Contains(GridPoint tile) =>
        tile.X >= Origin.X && tile.X < Origin.X + Size.Width &&
        tile.Y >= Origin.Y && tile.Y < Origin.Y + Size.Height;
}

/// <summary>The tiles from the centre of one room to the centre of the next.</summary>
public sealed record Corridor(int FromRoom, int ToRoom, IReadOnlyList<GridPoint> Tiles);

/// <summary>Rooms run in walking order: the entrance is first and the vault is last.</summary>
public sealed record Dungeon(
    long Seed,
    FloorId Floor,
    GridFootprint Size,
    IReadOnlyList<SpineRoom> Rooms,
    IReadOnlyList<Corridor> Corridors);
