using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum RaidOutcome { TOTAL_REPEL, SUCCESSFUL_CON, SANCTUM_BREACH }

/// <summary>
/// PROPOSED Heat math, built around the GDD §10 constants:
/// <c>dH = V_net / gpPerPoint + royalTagPerItem * royal items + spottedEscape (if spotted)</c>.
/// Heat always stays between 0 and heat.max.
/// </summary>
public sealed class HeatRules
{
    private readonly Tuning _tuning;

    public HeatRules(Tuning tuning) => _tuning = tuning;

    public double Gain(int netGP, int royalItems, bool spotted)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(netGP);
        ArgumentOutOfRangeException.ThrowIfNegative(royalItems);

        return (netGP / _tuning.Value("heat.gpPerPoint"))
            + (royalItems * _tuning.Value("heat.royalTagPerItem"))
            + (spotted ? _tuning.Value("heat.spottedEscape") : 0);
    }

    public static int CountRoyal(IEnumerable<LootItem> loot) =>
        loot.Count(item => item.Def.Tags.Contains(ItemTag.ROYAL));

    public double AfterExtraction(double currentHeat, int netGP, int royalItems, bool spotted) =>
        Math.Clamp(currentHeat + Gain(netGP, royalItems, spotted), 0, _tuning.Value("heat.max"));

    /// <summary>A raid replaces the current Heat with a fixed value.</summary>
    public double AfterRaid(RaidOutcome outcome) => _tuning.Value(outcome switch
    {
        RaidOutcome.TOTAL_REPEL => "heat.afterTotalRepel",
        RaidOutcome.SUCCESSFUL_CON => "heat.afterSuccessfulCon",
        RaidOutcome.SANCTUM_BREACH => "heat.afterSanctumBreach",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    });
}
