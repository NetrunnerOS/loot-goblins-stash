using LGS.Core.Model;

namespace LGS.HeroAI;

/// <summary>
/// The monsters and loot a squad finds on its floor. Rooms go by their index in the dungeon, and the squad only
/// asks about main rooms.
/// </summary>
public interface IHeroWorld
{
    /// <summary>Where the monsters in a room are, or null when there are none to fight.</summary>
    WorldPoint? MonstersIn(int room);

    /// <summary>The squad has beaten the monsters in a room, for good.</summary>
    void Beat(int room);

    /// <summary>True for a hero who is held up by monsters that the goblin has bribed.</summary>
    bool IsHeld(WorldPoint hero);

    /// <summary>The most valuable thing lying in a room, or null when it is empty.</summary>
    HeroLoot? BestLootIn(int room);

    /// <summary>A hero picks something up.</summary>
    void Take(ItemInstance item);

    /// <summary>A hero loses what they carry.</summary>
    void Drop(ItemInstance item, GridPoint tile);
}

public sealed record HeroLoot(ItemInstance Item, GridPoint Tile);
