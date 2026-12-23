using LGS.Core.Model;

namespace LGS.ProcGen;

/// <param name="Bonus">True in a secret room, whose loot comes on top of the floor's budget.</param>
public sealed record PlacedLoot(ItemInstance Item, int RoomIndex, GridPoint Tile, bool Bonus);

public enum FightMessKind { BODY, BROKEN_GEAR, SCORCH_MARK }

/// <summary>A sign of an earlier fight. Scenery only: the loot beside it is separate.</summary>
public sealed record FightMess(FightMessKind Kind, int RoomIndex, GridPoint Tile);

/// <summary>What lies on one floor. No two things share a tile, and none blocks a doorway.</summary>
public sealed record DungeonContents(IReadOnlyList<PlacedLoot> Loot, IReadOnlyList<FightMess> Mess);

public sealed record RunFloor(Dungeon Dungeon, DungeonContents Contents);
