using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum UpgradePurchase { OK, NOT_ENOUGH_COGS, ALL_BUILT }

/// <content>PROPOSED: Cogs, and what they build in the burrow.</content>
public sealed partial class Campaign
{
    /// <summary>They are only good for the burrow. Getting caught and raids cannot lose them.</summary>
    public int Cogs { get; private set; }

    /// <summary>How many of the <see cref="BurrowUpgrade"/>s are built, 0 to 4.</summary>
    public int BurrowLevel { get; private set; }

    /// <summary>Null once everything is built.</summary>
    public BurrowUpgrade? NextUpgrade => BurrowLevel < RaidRules.TopBurrowLevel ? (BurrowUpgrade)(BurrowLevel + 1) : null;

    /// <summary>What an upgrade costs in Cogs.</summary>
    public int PriceOf(BurrowUpgrade upgrade) => _raids.UpgradeCogs(upgrade);

    /// <summary>What an item gives when it is broken down. 0 for things that are not clockwork.</summary>
    public int CogsIn(ItemInstance item) => _catalog.Items[item.DefId].Cogs;

    /// <summary>Breaks stash items down into Cogs. Broken clockwork gives as many as whole.</summary>
    /// <returns>The Cogs they gave.</returns>
    /// <exception cref="ArgumentException">One is not in the stash or is not clockwork. Nothing changes.</exception>
    public int BreakDown(IEnumerable<string> instanceIds)
    {
        RequireHome();
        var parts = instanceIds.Distinct().Select(id => _stash.Find(item => item.InstanceId == id) is { } item && CogsIn(item) > 0
            ? item
            : throw new ArgumentException($"Instance '{id}' cannot be broken down.", nameof(instanceIds))).ToArray();
        var cogs = parts.Sum(CogsIn);
        _stash.RemoveAll(parts.Contains);
        Cogs = checked(Cogs + cogs);
        OnChanged();
        return cogs;
    }

    /// <summary>Builds the next upgrade.</summary>
    /// <returns>OK, or why nothing was built.</returns>
    public UpgradePurchase BuyUpgrade()
    {
        RequireHome();
        if (NextUpgrade is not { } next)
        {
            return UpgradePurchase.ALL_BUILT;
        }

        var price = PriceOf(next);
        if (price > Cogs)
        {
            return UpgradePurchase.NOT_ENOUGH_COGS;
        }

        Cogs -= price;
        BurrowLevel++;
        OnChanged();
        return UpgradePurchase.OK;
    }

    /// <summary>Picks loose Cogs up from the floor. They need no room in the sack, and are safe at once.</summary>
    /// <param name="pileId">Unique within the run, like the id of an item.</param>
    /// <returns>False when the pile was already taken.</returns>
    public bool FindCogs(string pileId, int cogs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cogs);
        if (!RequireRun().MarkTaken(pileId))
        {
            return false;
        }

        Cogs = checked(Cogs + cogs);
        OnChanged();
        return true;
    }
}
