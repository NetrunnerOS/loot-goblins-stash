using LGS.Core.Model;

namespace LGS.ProcGen;

/// <param name="Bonus">True in a secret room, whose loot comes on top of the floor's budget.</param>
public sealed record PlacedLoot(ItemInstance Item, int RoomIndex, GridPoint Tile, bool Bonus);

public enum FightMessKind { BODY, BROKEN_GEAR, SCORCH_MARK }

/// <summary>A sign of an earlier fight. Scenery only: the loot beside it is separate.</summary>
public sealed record FightMess(FightMessKind Kind, int RoomIndex, GridPoint Tile);

/// <summary>PROPOSED: loose Cogs, which need no room in the sack. They are not part of the floor's loot budget.</summary>
/// <param name="Id">Unique within the run, like the id of an item.</param>
public sealed record CogPile(string Id, int Cogs, GridPoint Tile);

/// <summary>Loot and mess on one floor. No two things share a tile, and none blocks a doorway.</summary>
public sealed record DungeonContents(IReadOnlyList<PlacedLoot> Loot, IReadOnlyList<FightMess> Mess)
{
    /// <summary>Null on most floors.</summary>
    public CogPile? Cogs { get; init; }

    /// <summary>Corners count too.</summary>
    public bool IsBesideABody(GridPoint tile) => Mess.Any(mess =>
        mess.Kind == FightMessKind.BODY && Math.Abs(mess.Tile.X - tile.X) <= 1 && Math.Abs(mess.Tile.Y - tile.Y) <= 1);
}

public sealed record ExitSpot(int RoomIndex, GridPoint Tile);

/// <summary>A monster or trader, or one group of ordinary monsters.</summary>
public sealed record PlacedDenizen(DenizenId Id, int RoomIndex, GridPoint Tile);

/// <param name="WayHome">The dumbwaiter. Every floor has one.</param>
/// <param name="WayDown">The stairs. Null on a theme's third floor, which ends the run.</param>
public sealed record DungeonPopulation(ExitSpot WayHome, ExitSpot? WayDown, IReadOnlyList<PlacedDenizen> Denizens)
{
    public IEnumerable<GridPoint> Tiles => Denizens.Select(denizen => denizen.Tile)
        .Append(WayHome.Tile)
        .Concat(WayDown is null ? [] : [WayDown.Tile]);
}

public sealed record RunFloor(Dungeon Dungeon, DungeonPopulation Population, DungeonContents Contents);
