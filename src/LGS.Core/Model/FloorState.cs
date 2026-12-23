using LGS.Core.Rules;

namespace LGS.Core.Model;

/// <summary>
/// The eight things a hero can be doing. The squad shares one of them, and a hero's own suspicion
/// overrides it with INVESTIGATE or GOBLIN_HUNT.
/// </summary>
public enum HeroState
{
    /// <summary>Walking the route.</summary>
    DELVE,
    COMBAT_ENGAGED,
    LOOT,
    CAMP_RECOVERY,

    /// <summary>Checking where the goblin was last seen or heard.</summary>
    INVESTIGATE,
    GOBLIN_HUNT,
    PANIC,
    EXTRACT,
}

/// <summary>One hero, as plain data for a save.</summary>
/// <param name="Health">0 for a fallen hero.</param>
/// <param name="Meter">Suspicion, from 0 to 100.</param>
public sealed record HeroSnapshot(
    HeroClassId Class, int Health, WorldPoint Position, double FacingDegrees, double Meter)
{
    /// <summary>INVESTIGATE or GOBLIN_HUNT, or null when the hero does what the squad is doing.</summary>
    public HeroState? Alert { get; init; }

    public WorldPoint? LastKnown { get; init; }

    public bool Blinded { get; init; }

    public double SearchedSeconds { get; init; }

    /// <summary>Metres along the route, or null when away from it.</summary>
    public double? OnRoute { get; init; }

    /// <summary>Where a hero who is walking back will join the route.</summary>
    public double RejoinAt { get; init; }

    public double NextHitSeconds { get; init; }

    public double StaggeredSeconds { get; init; }

    public double SteadySeconds { get; init; }

    /// <summary>True once the hero has left the floor.</summary>
    public bool Gone { get; init; }

    /// <summary>Loot the hero has picked up.</summary>
    public IReadOnlyList<ItemInstance> Carried { get; init; } = [];
}

/// <summary>A hero squad, as plain data for a save.</summary>
/// <param name="ProgressM">How far along the route the front of the line has got.</param>
public sealed record SquadSnapshot(int Level, double ProgressM, IReadOnlyList<HeroSnapshot> Heroes)
{
    /// <summary>What heroes with nothing suspicious to check are doing.</summary>
    public HeroState Activity { get; init; }

    /// <summary>How long they have been fighting, picking up or resting.</summary>
    public double ActivitySeconds { get; init; }

    /// <summary>The next main room to stop in, or the one they are in now.</summary>
    public int NextRoom { get; init; }

    /// <summary>A second squad, which only looks for the goblin, in every room.</summary>
    public bool Searching { get; init; }
}

/// <summary>Where a hunted goblin was, so that loading a save does not shake the hunters off.</summary>
public sealed record HuntedGoblin(WorldPoint Position, Stamina Stamina);

/// <summary>What is happening on the run's current floor, besides its loot.</summary>
/// <param name="Hunted">Null when nobody is hunting. The goblin then starts from the entrance.</param>
public sealed record FloorState(IReadOnlyList<SquadSnapshot> Squads, HuntedGoblin? Hunted)
{
    /// <summary>Time since the goblin entered the floor.</summary>
    public double Seconds { get; init; }

    /// <summary>Rooms where heroes have beaten the monsters.</summary>
    public IReadOnlyList<int> BeatenRooms { get; init; } = [];
}
