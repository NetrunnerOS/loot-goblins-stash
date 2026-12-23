namespace LGS.Core.Model;

/// <summary>An item lying on the floor that was not there when the floor was generated.</summary>
public sealed record DroppedItem(ItemInstance Item, GridPoint Tile);

/// <summary>An item in the sack or secret pocket. Its position is in the instance's placement.</summary>
public sealed record CarriedItem(ItemInstance Item, bool InPocket);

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

    /// <summary>Loot that Murk has already taken home. Getting caught does not lose it.</summary>
    public IReadOnlyList<ItemInstance> SentHome { get; init; } = [];

    /// <summary>How many items monsters and Barnaby have handed over, to keep their ids unique.</summary>
    public int Handed { get; init; }

    /// <summary>Which of Barnaby's items are sold, counted from 0.</summary>
    public IReadOnlyList<int> Sold { get; init; } = [];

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
}
