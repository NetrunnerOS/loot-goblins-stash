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
    NOBODY_HOME,
    QUICK_FEET,
    JUNK_THROWER,
    SHOULDER_CHARGE,
    ONE_GOBLIN_RIOT,
    STRONG_BACK,
    GOLD_NOSE,
    GREED_MOMENTUM,
    BOTTOMLESS,
    SWAMP_STINK,
    SLIPPERY,
    VENT_GREMLIN,
    KING_OF_THE_DUMP,
}

public sealed record TrickDef(TrickId Id, TrickFamily Family)
{
    /// <summary>Only offered to a goblin that holds two others of the family.</summary>
    public bool IsMaster { get; init; }

    /// <summary>The perk that does the same for good, or null.</summary>
    public int? PerkId { get; init; }
}
