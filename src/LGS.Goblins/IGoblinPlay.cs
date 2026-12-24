using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;

namespace LGS.Goblins;

/// <summary>What a trip and a raid have in common, for whoever steers the goblin or shows what goes on.</summary>
public interface IGoblinPlay
{
    GoblinOnFloor Goblin { get; }

    /// <summary>What the goblin's perks let it do to heroes.</summary>
    PerkTricks Tricks { get; }

    /// <summary>How the Hobgoblin fights.</summary>
    HobgoblinMoves Moves { get; }

    /// <summary>What the goblin throws, lays and wraps.</summary>
    Supplies Supplies { get; }

    IReadOnlyList<HeroSquad> Squads { get; }

    IReadOnlyList<Monster> Monsters { get; }

    /// <summary>Where trapsmiths laid traps for heroes.</summary>
    IReadOnlyList<WorldPoint> Traps { get; }

    double Seconds { get; }

    /// <summary>Drops a carried item at the goblin's feet.</summary>
    SackResult Drop(string instanceId);

    /// <summary>Moves or turns an item inside the sack.</summary>
    SackResult Rearrange(string instanceId, SackArea area, GridPoint origin, int rotation);

    /// <summary>Turns an item upside down where it lies.</summary>
    SackResult Flip(string instanceId);

    /// <summary>Stabs the nearest hero in reach. The Hobgoblin uses <see cref="Moves"/> instead.</summary>
    /// <returns>The hero it struck, or null.</returns>
    Hero? Stab();
}
