namespace LGS.Core.Model;

/// <summary>An item lying on the floor that was not there when the floor was generated.</summary>
public sealed record DroppedItem(ItemInstance Item, GridPoint Tile);

/// <summary>An item in the sack or secret pocket. Its position is in the instance's placement.</summary>
public sealed record CarriedItem(ItemInstance Item, bool InPocket)
{
    /// <summary>True in one of the Alchemist's potion slots.</summary>
    public bool InPotionSlot { get; init; }

    /// <summary>True in the hand that the item is made for.</summary>
    public bool InHand { get; init; }
}

/// <summary>The perks a goblin takes on its trips, without its starting perk.</summary>
public sealed record EquippedPerks(GoblinVariantId Goblin, IReadOnlyList<int> PerkIds);

/// <summary>
/// Everything needed to carry on with a run. The seed and starting Heat rebuild its floors and loot;
/// <paramref name="Taken"/> and <paramref name="Dropped"/> say how the floor has changed since.
/// </summary>
/// <param name="Packed">Instance ids of items brought from the stash, which have already added their Heat.</param>
/// <param name="Taken">Instance ids of generated loot that is no longer where it was placed.</param>
public sealed record RunState(
    long Seed,
    double StartHeat,
    int Floor,
    GoblinVariantId Goblin,
    int Hp,
    bool Spotted,
    IReadOnlyList<CarriedItem> Carried,
    IReadOnlyList<string> Packed,
    IReadOnlyList<string> Taken,
    IReadOnlyList<DroppedItem> Dropped)
{
    /// <summary>True once the goblin has opened this floor's hidden passage. Older saves leave it out.</summary>
    public bool PassageOpen { get; init; }

    /// <summary>1 is a new sack and 0 is in rags. Older saves leave it out.</summary>
    public double SackDurability { get; init; } = 1;

    /// <summary>How many tear checks the run has had, so that loading a save never rolls one again.</summary>
    public int TearChecks { get; init; }

    /// <summary>Time until poison wears off, or 0. Quitting does not cure it.</summary>
    public double PoisonSeconds { get; init; }

    /// <summary>What the goblin ate or drank and still feels.</summary>
    public FoodEffects Food { get; init; } = new();

    /// <summary>Loot that Murk has already taken home. Getting caught does not lose it.</summary>
    public IReadOnlyList<ItemInstance> SentHome { get; init; } = [];

    /// <summary>How many items monsters and Barnaby have handed over, to keep their ids unique.</summary>
    public int Handed { get; init; }

    /// <summary>Which of Barnaby's items are sold, counted from 0.</summary>
    public IReadOnlyList<int> Sold { get; init; } = [];

    /// <summary>How often Barnaby has been given jerky and put out new things. <see cref="Sold"/> starts over each time.</summary>
    public int Restocks { get; init; }

    /// <summary>What the goblin had equipped when it left. It cannot swap perks before it is home.</summary>
    public IReadOnlyList<int> Perks { get; init; } = [];

    /// <summary>True once a hero has hunted the goblin on the current floor.</summary>
    public bool SpottedHere { get; init; }

    /// <summary>Floors already left on which no hero hunted the goblin.</summary>
    public int UnseenFloors { get; init; }

    /// <summary>Tunnels on the current floor that the goblin has crawled from end to end, by their index.</summary>
    public IReadOnlyList<int> Crawled { get; init; } = [];

    /// <summary>The trick kept from the last trip, if any, and then those picked on this one, in order.</summary>
    public IReadOnlyList<TrickId> Tricks { get; init; } = [];

    /// <summary>How many tricks the goblin still has to pick before it goes on.</summary>
    public int PicksLeft { get; init; }

    /// <summary>How many it has picked, so that every pick gets its own offer and quitting never changes one.</summary>
    public int Picked { get; init; }

    /// <summary>True once <see cref="TrickId.SLIPPERY"/> has saved the goblin, which it does once per trip.</summary>
    public bool Slipped { get; init; }

    /// <summary>True once the dumbwaiter has taken loot home from this floor without the goblin.</summary>
    public bool BasketSent { get; init; }

    /// <summary>
    /// The way into each floor of the trip so far. One short while the player still has to choose the next. Null in older
    /// saves, whose floors were all <see cref="Way.Usual"/>.
    /// </summary>
    public IReadOnlyList<Way>? Ways { get; init; }

    /// <summary>Null on a floor nothing has happened on yet, and in older saves.</summary>
    public FloorState? FloorNow { get; init; }
}

/// <summary>All of a player's progress, as plain data for a save.</summary>
/// <param name="NextItemNumber">Keeps stash ids unique, because item ids can repeat between runs.</param>
/// <param name="Run">Null while the goblin is at home.</param>
public sealed record CampaignState(
    int GoldGP,
    double Heat,
    int FinishedThemes,
    int NextItemNumber,
    IReadOnlyList<ItemInstance> Stash,
    RunState? Run)
{
    /// <summary>Trade credit that only Barnaby accepts. It lasts between runs.</summary>
    public int BarnabyCredit { get; init; }

    /// <summary>Unspent XP, which all goblins share.</summary>
    public int Xp { get; init; }

    /// <summary>Perks that have been bought.</summary>
    public IReadOnlyList<int> Perks { get; init; } = [];

    /// <summary>Goblins that take nothing along can be left out.</summary>
    public IReadOnlyList<EquippedPerks> Equipped { get; init; } = [];

    /// <summary>True when the last goblin to come home had the Tax-Dodger perk, which then counts for sales too.</summary>
    public bool DodgesTax { get; init; }

    /// <summary>True once a Debt Ledger has been sold, until the next trip starts.</summary>
    public bool LedgerSold { get; init; }

    /// <summary>True on the trip after a Debt Ledger was sold, and for sales after that trip.</summary>
    public bool LedgerCounts { get; init; }

    /// <summary>Goblins that were earned. They stay, even when what it takes to earn them changes later.</summary>
    public IReadOnlyList<GoblinVariantId> Unlocked { get; init; } = [];

    /// <summary>Different tunnels crawled from end to end, over all trips.</summary>
    public int TunnelsCrawled { get; init; }

    /// <summary>Null when no raid is under way.</summary>
    public RaidState? Raid { get; init; }

    /// <summary>The level of the next raiders.</summary>
    public int RaidLevel { get; init; } = 1;

    public int RaidsSurvived { get; init; }

    /// <summary>Trips without tax that are still to come.</summary>
    public int TaxFreeTrips { get; init; }

    /// <summary>True until the first trip after those begins.</summary>
    public bool TaxFree { get; init; }

    public int Cogs { get; init; }

    /// <summary>How many of the <see cref="BurrowUpgrade"/>s are built.</summary>
    public int BurrowLevel { get; init; }

    /// <summary>Tricks held when a goblin last came home from a third floor. One of them goes along on the next trip.</summary>
    public IReadOnlyList<TrickId> Streak { get; init; } = [];

    /// <summary>The one of <see cref="Streak"/> that goes along, or null when that is empty.</summary>
    public TrickId? KeptTrick { get; init; }

    /// <summary>Trips started, the one under way included. Null in older saves, which did not count them.</summary>
    public int? Trips { get; init; }

    /// <summary>The squad on the last floor the goblin was on, or null when there was none yet.</summary>
    public SquadId? LastSquad { get; init; }

    /// <summary>What has been done so far to earn tricks. Those with nothing done can be left out.</summary>
    public IReadOnlyList<TrickFeat> Feats { get; init; } = [];
}
