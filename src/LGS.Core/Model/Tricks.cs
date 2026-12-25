namespace LGS.Core.Model;

/// <summary>Tricks of one family help each other. Two of them bring up the family's master trick.</summary>
public enum TrickFamily
{
    /// <summary>Not being seen.</summary>
    SHADOW,

    /// <summary>Making noise work for the goblin.</summary>
    RACKET,

    /// <summary>Carrying more.</summary>
    GREED,

    /// <summary>Monsters and curses.</summary>
    FILTH,
}

/// <summary>Powers that a goblin picks during a trip and loses when it ends. What each does is in docs/contracts/tricks.md.</summary>
public enum TrickId
{
    PAPER_SKIN,
    STOLEN_MAP,
    PLAY_POSSUM,
    LIVING_SHADOW,
    SNUFF_DART,
    NOBODY_HOME,
    QUICK_FEET,
    JUNK_THROWER,
    SHOULDER_CHARGE,
    LOUD_MOUTH,
    VOLATILE_RECYCLING,
    ONE_GOBLIN_RIOT,
    STRONG_BACK,
    GOLD_NOSE,
    GREED_MOMENTUM,
    SECOND_BASKET,
    DUMBWAITER_OVERDRIVE,
    BOTTOMLESS,
    SWAMP_STINK,
    SLIPPERY,
    VENT_GREMLIN,
    CURSE_LOVER,
    OLD_FRIENDS,
    KING_OF_THE_DUMP,
}

public sealed record TrickDef(TrickId Id, TrickFamily Family)
{
    /// <summary>Only offered to a goblin that holds two others of the family.</summary>
    public bool IsMaster { get; init; }

    /// <summary>The perk that does the same for good, or null.</summary>
    public int? PerkId { get; init; }

    /// <summary>The tuning constant with how much it takes to earn it, or null for a trick that is open from the start.</summary>
    public string? FeatKey { get; init; }
}

/// <summary>How far the player is with earning one trick. All goblins count together.</summary>
/// <param name="Done">Never more than it takes.</param>
/// <param name="Earned">Stays, even when what it takes changes later.</param>
public sealed record TrickFeat(TrickId Trick, int Done, bool Earned);
