using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <param name="Slot">Counted from 0. Pass it to <see cref="BarnabyShop.Buy"/>.</param>
public sealed record ShopItem(int Slot, ItemDef Def, int PriceGP);

/// <summary>
/// PROPOSED: Barnaby's shop during a run. He pays credit for cursed items and sells supplies, mends the
/// sack and reveals bonuses. Credit is spent before gold. Check that the goblin is next to him first.
/// </summary>
public sealed class BarnabyShop
{
    private readonly Campaign _campaign;
    private readonly Run _run;
    private readonly ValuationRules _valuation;
    private readonly Tuning _tuning;
    private readonly ItemDef[] _supplies;

    public BarnabyShop(Campaign campaign, CatalogBundle catalog, Tuning tuning)
    {
        _campaign = campaign;
        _run = campaign.Run ?? throw new ArgumentException("The goblin is at home.", nameof(campaign));
        _valuation = new ValuationRules(tuning);
        _tuning = tuning;

        // Not his jerky: that is a gift for him.
        _supplies = [.. catalog.Items.Values.Where(item => item.Tier == ItemTier.UTIL && item.Id != SupplyIds.TongueJerky)
            .OrderBy(item => item.Id, StringComparer.Ordinal)];
        new RandomStream(_run.Seed, "run.barnaby.stock").Shuffle(_supplies);
    }

    /// <summary>What he still has. The same run always has the same stock, and the same one after each jerky.</summary>
    public IReadOnlyList<ShopItem> Stock =>
    [
        .. Enumerable.Range(0, _run.Perks.ShopStock).Where(slot => !_run.Sold.Contains(slot)).Select(slot =>
        {
            // Carries on where the last stock ended, so that nothing comes back before he has had everything.
            var item = _supplies[((_run.Restocks * _run.Perks.ShopStock) + slot) % _supplies.Length];
            return new ShopItem(slot, item, (int)Math.Round(item.BaseGP * _tuning.Value("barnaby.markup"), MidpointRounding.AwayFromZero));
        }),
    ];

    /// <summary>0 for a sack with no wear.</summary>
    public int MendPriceGP => (int)Math.Ceiling(
        Math.Round(Math.Max(0, _run.Perks.NewSack - _run.SackDurability) * 100, 6) * _tuning.Value("barnaby.mendGPPerPercent"));

    public int AppraisePriceGP => (int)_tuning.Value("barnaby.appraiseGP");

    /// <summary>What he pays for a carried item, or null when he does not want it or it cannot be let go.</summary>
    public int? CreditFor(string instanceId)
    {
        var item = Carried(instanceId);
        return !CurseRules.IsCursed(item.Def, item.Instance) || item.Placement.Locked
            ? null
            : (int)Math.Floor((_valuation.BarnabyCreditGP(new LootItem(item.Def, item.Instance)) * _run.Perks.CursedCreditMult) + 1e-9);
    }

    /// <summary>Trades a cursed item for credit.</summary>
    /// <returns>False when he does not want it.</returns>
    public bool Sell(string instanceId)
    {
        if (CreditFor(instanceId) is not { } credit)
        {
            return false;
        }

        _run.Sack.Remove(instanceId, out _);
        _campaign.Trade(credit, gold: 0);
        return true;
    }

    /// <summary>Gives him Tongue-Jerky, and he puts out new things for sale.</summary>
    /// <returns>False for anything else.</returns>
    public bool GiveJerky(string instanceId)
    {
        if (Carried(instanceId).Def.Id != SupplyIds.TongueJerky)
        {
            return false;
        }

        _run.Restock(instanceId);
        return true;
    }

    /// <summary>Buys an item straight into the sack.</summary>
    /// <returns>Null when the goblin cannot afford it, and otherwise how it fitted.</returns>
    public SackResult? Buy(int slot, SackArea area, GridPoint origin, int rotation)
    {
        var item = Stock.FirstOrDefault(item => item.Slot == slot)
            ?? throw new ArgumentOutOfRangeException(nameof(slot), slot, "Not for sale.");
        if (!CanAfford(item.PriceGP))
        {
            return null;
        }

        var result = _run.Buy(slot, item.Def.Id, area, origin, rotation);
        if (result == SackResult.OK)
        {
            Charge(item.PriceGP);
        }

        return result;
    }

    /// <summary>Makes the sack as good as new.</summary>
    /// <returns>False when it has no wear or the goblin cannot afford it.</returns>
    public bool MendSack()
    {
        var price = MendPriceGP;
        if (price == 0 || !CanAfford(price))
        {
            return false;
        }

        _run.MendFully();
        Charge(price);
        return true;
    }

    /// <summary>Reveals the bonus of an unidentified item.</summary>
    /// <returns>False when it has no hidden bonus or the goblin cannot afford it.</returns>
    public bool Appraise(string instanceId)
    {
        if (Carried(instanceId).Instance is not { AffixTier: not null, Identified: false } || !CanAfford(AppraisePriceGP))
        {
            return false;
        }

        _run.Appraise(instanceId);
        Charge(AppraisePriceGP);
        return true;
    }

    private bool CanAfford(int price) => (long)_campaign.BarnabyCredit + _campaign.GoldGP >= price;

    private void Charge(int price)
    {
        var credit = Math.Min(price, _campaign.BarnabyCredit);
        _campaign.Trade(-credit, credit - price);
    }

    private SackItem Carried(string instanceId) =>
        _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId)
        ?? throw new ArgumentException($"Instance '{instanceId}' is not in the sack.", nameof(instanceId));
}
