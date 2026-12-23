using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public sealed record LootItem(ItemDef Def, ItemInstance Instance);

/// <param name="HasDebtLedger">True on the trip after a Guildmaster's Debt Ledger was sold.</param>
/// <param name="RebateActive">True on the tax-free run earned by a Total Repel.</param>
public sealed record TaxStatus(bool HasTaxDodger = false, bool HasDebtLedger = false, bool RebateActive = false)
{
    /// <summary>True while a whole Jade Serpent stands on the shelf at home, which brings in more gold.</summary>
    public bool HasJadeSerpent { get; init; }
}

/// <param name="NetGP">V_net, rounded down to whole gold.</param>
public sealed record ExtractionValue(double GrossGP, double TaxRate, int NetGP);

/// <summary>
/// PROPOSED loot valuation, built around the GDD §6 multipliers:
/// <c>V_net = sum(base * units * M_cond * M_affix) * (1 - tax)</c>.
/// </summary>
public sealed class ValuationRules
{
    // Stops rounding from turning an exact 85 GP into 84.
    private const double Tolerance = 1e-9;

    private readonly Tuning _tuning;

    public ValuationRules(Tuning tuning) => _tuning = tuning;

    /// <summary>What the Syndicate pays for one item, before tax.</summary>
    public double GrossGP(LootItem item)
    {
        var (def, instance) = item;
        RequireValid(def, instance);

        // A gold stack holds coins, so it is worth its face value.
        if (def.Stack?.Unit == StackUnit.GOLD)
        {
            return instance.StackUnits;
        }

        return (ConditionedGP(def, instance) * AffixMultiplier(def, instance)) + instance.BonusGP;
    }

    /// <summary>Untaxed trade credit from Barnaby, who only takes items that are still cursed.</summary>
    public double BarnabyCreditGP(LootItem item)
    {
        var (def, instance) = item;
        RequireValid(def, instance);

        if (def.Curse is null || !CurseRules.IsCursed(def, instance))
        {
            throw new ArgumentException($"Barnaby only takes cursed items, not {def.Id}.", nameof(item));
        }

        return (ConditionedGP(def, instance) * def.Curse.BarnabyMultiplier) + instance.BonusGP;
    }

    public double TaxRate(TaxStatus status)
    {
        if (status.RebateActive)
        {
            return _tuning.Value("valuation.tax.rateDuringRebate");
        }

        var rate = _tuning.Value(status.HasTaxDodger
            ? "valuation.tax.rateWithTaxDodger"
            : "valuation.tax.baseRate");
        return status.HasDebtLedger
            ? Math.Max(0, rate - _tuning.Value("valuation.tax.debtLedgerReduction"))
            : rate;
    }

    public ExtractionValue Extract(IEnumerable<LootItem> loot, TaxStatus status)
    {
        var gross = loot.Sum(GrossGP);
        var rate = TaxRate(status);
        var income = status.HasJadeSerpent ? 1 + _tuning.Value("valuation.serpentIncome") : 1;
        return new ExtractionValue(gross, rate, (int)Math.Floor((gross * (1 - rate) * income) + Tolerance));
    }

    private static double ConditionedGP(ItemDef def, ItemInstance instance) =>
        def.BaseGP * instance.StackUnits * def.Condition.For(instance.Condition);

    // A curse replaces any affix. An item with no curse and no affix sells at its plain value.
    private double AffixMultiplier(ItemDef def, ItemInstance instance)
    {
        if (def.Curse is not null)
        {
            return CurseRules.IsCursed(def, instance)
                ? _tuning.Value("valuation.affix.standardCursed")
                : def.Curse.HexWeaverPurifiedMultiplier;
        }

        return instance switch
        {
            { AffixTier: null } => 1,
            { Identified: false } => _tuning.Value("valuation.affix.unidentified"),
            { AffixTier: 1 or 2 or 3 } => _tuning.Value($"valuation.affix.appraisedT{instance.AffixTier}"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(instance), instance.AffixTier, "Affix tier must be 1, 2 or 3."),
        };
    }

    private static void RequireValid(ItemDef def, ItemInstance instance)
    {
        if (instance.DefId != def.Id)
        {
            throw new ArgumentException($"Instance '{instance.InstanceId}' is not item {def.Id}.", nameof(instance));
        }

        if (instance.StackUnits < 1 || instance.StackUnits > (def.Stack?.MaxUnits ?? 1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(instance), instance.StackUnits, $"Invalid stack size for item {def.Id}.");
        }

        if (instance.BonusGP < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(instance), instance.BonusGP, "bonusGP cannot be negative.");
        }
    }
}
