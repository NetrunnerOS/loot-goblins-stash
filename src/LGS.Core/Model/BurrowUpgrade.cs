namespace LGS.Core.Model;

/// <summary>
/// PROPOSED: what Cogs buy for the burrow. They are built in this order, stay for good, and raiders cannot break them.
/// The number is the burrow level that comes with it.
/// </summary>
public enum BurrowUpgrade
{
    /// <summary>The goblin sets traps faster during a raid.</summary>
    OILED_ROPES = 1,

    BIGGER_LOCKBOX = 2,

    /// <summary>A trap place right behind the entrance.</summary>
    SECOND_CHUTE_TRAP = 3,

    /// <summary>Every trap scares raiders more.</summary>
    MEANER_TRAPS = 4,
}
