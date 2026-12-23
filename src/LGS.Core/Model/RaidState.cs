namespace LGS.Core.Model;

/// <summary>From the entrance inwards.</summary>
public enum RaidZone { MUD_CHUTE, FALSE_VAULT, TRUE_HOARD }

public enum RaidTrapKind
{
    /// <summary>Burning grease that hurts and trips.</summary>
    CRISPY_BOOTLEG,

    /// <summary>Eats armour, so that later traps hurt more.</summary>
    OOZE_GRATE,

    /// <summary>Rusts weapons, and the tools for breaking into the True Hoard.</summary>
    RUST_AND_RUIN,

    /// <summary>A stone that falls on whoever lifts the best piece of bait. It needs no rope.</summary>
    FOOLS_JACKPOT,

    /// <summary>Barnaby hides among the decoy chests. He needs no rope.</summary>
    MIMIC_ROULETTE,

    /// <summary>Rooks that blind heroes and put out their light.</summary>
    ROOK_NEST_CHANDELIER,
}

/// <summary>A trap that is ready to go off.</summary>
public sealed record RaidTrap(RaidTrapKind Kind)
{
    /// <summary>For a Fool's Jackpot, the piece of bait it hangs over.</summary>
    public string? BaitId { get; init; }

    /// <summary>The piece itself was the price of the trap, so the stone smashes it.</summary>
    public bool SmashesBait { get; init; }
}

/// <summary>How a raid is going, besides where everyone stands.</summary>
public sealed record RaidFight
{
    /// <summary>One for each trap place, or null where it is empty.</summary>
    public IReadOnlyList<RaidTrap?> Traps { get; init; } = [null, null, null, null];

    /// <summary>The whole squad's, from 100 to 0.</summary>
    public double Morale { get; init; } = 100;

    /// <summary>Time since the last trap went off, or null before the first one.</summary>
    public double? SinceTrapSeconds { get; init; }

    /// <summary>He only plays once per raid.</summary>
    public bool BarnabyPlayed { get; init; }

    /// <summary>Raiders whose armour is eaten away.</summary>
    public IReadOnlyList<HeroClassId> Corroded { get; init; } = [];

    /// <summary>Raiders whose weapons have rusted.</summary>
    public IReadOnlyList<HeroClassId> Rusted { get; init; } = [];

    /// <summary>Raiders with a bag full of the True Hoard.</summary>
    public IReadOnlyList<HeroClassId> Loaded { get; init; } = [];
}

/// <summary>A raid under way, as plain data for a save.</summary>
/// <param name="WorthGP">What the stash was worth when it began, without the lockbox.</param>
/// <param name="WantsGP">The bait that sends the raiders home happy.</param>
/// <param name="Defender">The goblin on floor 0, which is its own burrow. Bait lies there as dropped items.</param>
public sealed record RaidState(long Seed, int Level, int WorthGP, int WantsGP, RunState Defender)
{
    /// <summary>Stash items in the lockbox.</summary>
    public IReadOnlyList<string> Locked { get; init; } = [];

    public int LockedGold { get; init; }

    public RaidFight Fight { get; init; } = new();
}
