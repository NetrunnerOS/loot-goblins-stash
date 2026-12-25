using LGS.Core.Rules;

namespace LGS.Core.Model;

/// <summary>
/// The things a hero can be doing. The squad shares one of them, and a hero's own suspicion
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

    /// <summary>Leaving. Raiders walk out the way they came in.</summary>
    EXTRACT,

    /// <summary>Raiders only: looking for the hidden door, and then breaking it.</summary>
    BREAK_IN,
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

    /// <summary>How long they still see nothing.</summary>
    public double BlindSeconds { get; init; }

    /// <summary>Until a hero lights their torch again.</summary>
    public double LightOutSeconds { get; init; }

    public double SearchedSeconds { get; init; }

    /// <summary>Metres along the route, or null when away from it.</summary>
    public double? OnRoute { get; init; }

    /// <summary>Where a hero who is walking back will join the route.</summary>
    public double RejoinAt { get; init; }

    public double NextHitSeconds { get; init; }

    public double StaggeredSeconds { get; init; }

    public double SteadySeconds { get; init; }

    /// <summary>How long they still walk slower, after stepping in dust.</summary>
    public double SlowSeconds { get; init; }

    /// <summary>How long tar still holds them.</summary>
    public double StuckSeconds { get; init; }

    /// <summary>How long they still pick up gold teeth.</summary>
    public double BaitedSeconds { get; init; }

    /// <summary>How long a hex still makes them hit each other.</summary>
    public double RageSeconds { get; init; }

    /// <summary>How long they still notice nothing, after a trick made them forget the goblin.</summary>
    public double DazedSeconds { get; init; }

    /// <summary>True once the goblin has picked their pocket.</summary>
    public bool Robbed { get; init; }

    /// <summary>How long they are still knocked out.</summary>
    public double KnockedOutSeconds { get; init; }

    /// <summary>True once they have been knocked out on this floor.</summary>
    public bool WasKnockedOut { get; init; }

    /// <summary>How long they are still off balance after a parry.</summary>
    public double OffBalanceSeconds { get; init; }

    /// <summary>Until their blow lands, or null while their weapon is down.</summary>
    public double? RaiseSeconds { get; init; }

    /// <summary>True once the hero has left the floor.</summary>
    public bool Gone { get; init; }

    /// <summary>Loot the hero has picked up.</summary>
    public IReadOnlyList<ItemInstance> Carried { get; init; } = [];
}

/// <summary>A hero squad, as plain data for a save.</summary>
/// <param name="ProgressM">How far along the route the front of the line has got.</param>
public sealed record SquadSnapshot(int Level, double ProgressM, IReadOnlyList<HeroSnapshot> Heroes)
{
    /// <summary>Which squad this is. Older saves leave it out, when there was only one kind.</summary>
    public SquadId Squad { get; init; }

    /// <summary>What heroes with nothing suspicious to check are doing.</summary>
    public HeroState Activity { get; init; }

    /// <summary>How long they have been fighting, picking up or resting.</summary>
    public double ActivitySeconds { get; init; }

    /// <summary>The next main room to stop in, or the one they are in now.</summary>
    public int NextRoom { get; init; }

    /// <summary>How many things they have taken from the room they are in.</summary>
    public int TookHere { get; init; }

    /// <summary>A second squad, which only looks for the goblin, in every room.</summary>
    public bool Searching { get; init; }
}

public enum MonsterMood
{
    /// <summary>At its post. It leaves the goblin alone unless provoked.</summary>
    CALM,

    /// <summary>Chasing the goblin.</summary>
    ANGRY,

    /// <summary>Holding up heroes who come into its room.</summary>
    GUARDING,

    /// <summary>On its way to fight the heroes, or fighting them.</summary>
    ATTACKING,

    /// <summary>Beaten by heroes, for good.</summary>
    BEATEN,

    /// <summary>Asleep until the goblin has left the floor. Heroes walk past it.</summary>
    ASLEEP,
}

/// <summary>A group of monsters, or a lair's owner, as plain data for a save.</summary>
/// <param name="Bribed">It makes one deal per floor, and then leaves the goblin alone.</param>
public sealed record MonsterSnapshot(MonsterMood Mood, WorldPoint Position, bool Bribed)
{
    /// <summary>Where its chase began. It gives up too far from here.</summary>
    public WorldPoint Anchor { get; init; }

    /// <summary>How long it has been waiting for its toll, looking for the goblin, guarding or fighting.</summary>
    public double Seconds { get; init; }

    public double NextHitSeconds { get; init; }

    /// <summary>It was fed well enough to stand guard for longer.</summary>
    public bool LongGuard { get; init; }

    /// <summary>How long it still stands there blinded, stuck or stunned.</summary>
    public double StunSeconds { get; init; }

    /// <summary>The hero it goes for first, such as "hero0.MAGE", or null for whoever is nearest.</summary>
    public string? Prey { get; init; }
}

/// <summary>Sharp dust that the goblin has left on the floor. It slows heroes who cross it.</summary>
public sealed record DustPatch(WorldPoint At, double SecondsLeft);

public enum HazardKind
{
    /// <summary>Hides the goblin from everyone who looks through it.</summary>
    SMOKE,

    /// <summary>Drives heroes out of their camp. The goblin cannot catch its breath in it.</summary>
    STENCH,

    /// <summary>Makes whoever runs through it fall.</summary>
    GREASE,

    /// <summary>Holds whoever steps in it.</summary>
    TAR,

    /// <summary>Trips one hero.</summary>
    WIRE,
}

/// <summary>Something the goblin has thrown or laid on the floor.</summary>
/// <param name="SecondsLeft">Null for a wire, which stays until someone trips.</param>
public sealed record FloorHazard(HazardKind Kind, WorldPoint At, double? SecondsLeft)
{
    /// <summary>Who it has already caught, because it catches everyone only once.</summary>
    public IReadOnlyList<string> Caught { get; init; } = [];
}

/// <summary>Where a hunted goblin was, so that loading a save does not shake the hunters off.</summary>
public sealed record HuntedGoblin(WorldPoint Position, Stamina Stamina);

/// <summary>What is happening on the run's current floor, besides its loot.</summary>
/// <param name="Hunted">Null when neither heroes nor monsters are after it. The goblin then starts from the entrance.</param>
public sealed record FloorState(IReadOnlyList<SquadSnapshot> Squads, HuntedGoblin? Hunted)
{
    /// <summary>Time since the goblin entered the floor.</summary>
    public double Seconds { get; init; }

    /// <summary>In the order they were placed. Empty while none has done anything yet.</summary>
    public IReadOnlyList<MonsterSnapshot> Monsters { get; init; } = [];

    /// <summary>Armed traps that trapsmiths have laid for heroes.</summary>
    public IReadOnlyList<WorldPoint> Traps { get; init; } = [];

    public IReadOnlyList<DustPatch> Dust { get; init; } = [];

    public IReadOnlyList<FloorHazard> Hazards { get; init; } = [];

    /// <summary>Spots the goblin has marked with chalk, the newest last.</summary>
    public IReadOnlyList<WorldPoint> Marks { get; init; } = [];

    /// <summary>True once the Rib-Wand has sent skeletons at the heroes, which works once per floor.</summary>
    public bool WandUsed { get; init; }

    /// <summary>True once <see cref="TrickId.NOBODY_HOME"/> has made the heroes forget the goblin, which works once per floor.</summary>
    public bool Forgotten { get; init; }
}
