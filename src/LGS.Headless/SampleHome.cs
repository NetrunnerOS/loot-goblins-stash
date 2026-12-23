using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Headless;

/// <summary>
/// A made-up home to defend: about 4,800 GP of common loot, 400 GP and a few trap parts, which is what a player has
/// when Heat first reaches 100.
/// </summary>
public sealed class SampleHome
{
    public const int PurseGP = 400;

    /// <summary>With less than this, a raid is over too soon to learn from.</summary>
    public const int EnoughGP = 2000;

    private const int StashGP = 4800;

    // Two of each, so that some traps can be set again during the raid.
    private static readonly string[] Parts = [SupplyIds.BatGrease, SupplyIds.BatGrease, TreasureIds.GoldTeeth, TreasureIds.GoldTeeth];

    private readonly CatalogBundle _catalog;
    private readonly ValuationRules _valuation;
    private readonly ItemDef[] _common;

    public SampleHome(CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _valuation = new ValuationRules(tuning);
        _common =
        [
            .. catalog.Items.Values
                .Where(item => item.Stack is null && item.Tier != ItemTier.T4 && !Parts.Contains(item.Id) &&
                    item.Category is ItemCategory.A or ItemCategory.B or ItemCategory.C or ItemCategory.D)
                .OrderBy(item => item.Id, StringComparer.Ordinal),
        ];
    }

    /// <summary>True for something that is only there to pay for a trap.</summary>
    public static bool IsPart(ItemInstance item) => Parts.Contains(item.DefId);

    public List<ItemInstance> Shelves(long seed)
    {
        var random = new RandomStream(seed, "raid.trial");
        List<ItemInstance> shelves = [.. Parts.Select((id, index) => new ItemInstance($"part{index}", id))];
        for (var worth = 0.0; worth < StashGP; worth += ValueOf(shelves[^1]))
        {
            shelves.Add(new ItemInstance($"loot{shelves.Count}", _common[random.Next(0, _common.Length - 1)].Id));
        }

        return shelves;
    }

    /// <summary>
    /// A copy of a game with raiders at the door, to practise on. A goblin with less than <see cref="EnoughGP"/> to
    /// defend borrows this home's loot and gold for it.
    /// </summary>
    public Campaign Practice(Campaign campaign, int raidLevel, int burrowLevel, long seed)
    {
        var isPoor = campaign.GoldGP + campaign.Stash.Sum(ValueOf) < EnoughGP;
        return campaign.ForPractice(
            raidLevel,
            burrowLevel,
            isPoor ? [.. Shelves(seed).Select(item => item with { InstanceId = $"loan.{item.InstanceId}" })] : null,
            isPoor ? PurseGP : 0);
    }

    private double ValueOf(ItemInstance item) => _valuation.GrossGP(new LootItem(_catalog.Items[item.DefId], item));
}
