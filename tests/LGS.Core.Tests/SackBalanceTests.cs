using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>
/// Fills sacks with real items to check that greed is risky: a goblin that takes the best
/// loot it can fit should usually be slowed down, and should often risk a seam tear.
/// Every item is equally common here, so sacks are much heavier than in play. <c>LootTests</c>
/// checks the same with loot from real floors.
/// </summary>
public sealed class SackBalanceTests
{
    private const int Sacks = 300;
    private const int ItemsOnOffer = 40;

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly LoadRules Load = new(
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json")));
    private static readonly ItemDef[] Items =
        [.. Catalog.Items.Values.OrderBy(item => item.Id, StringComparer.Ordinal)];

    [Theory]
    [InlineData(GoblinVariantId.SNEAK)]
    [InlineData(GoblinVariantId.HOARDER)]
    [InlineData(GoblinVariantId.ALCHEMIST)]
    [InlineData(GoblinVariantId.PRY_RAT)]
    [InlineData(GoblinVariantId.HOBGOBLIN)]
    public void GreedyFullSack_IsUsuallyHeavy_AndOftenRisksATear(GoblinVariantId id)
    {
        var variant = Catalog.GoblinVariants[id];
        var random = new Random(110);
        var profiles = Enumerable.Range(0, Sacks)
            .Select(_ => Load.Evaluate(GreedySackKg(variant.SackGrid, random), variant.SafeLoadKg))
            .ToArray();

        var heavyOrWorse = profiles.Count(profile => profile.Tier >= LoadTier.HEAVY) / (double)Sacks;
        var canTear = profiles.Count(profile => profile.Tier >= LoadTier.SEAM_STRAIN) / (double)Sacks;

        Assert.True(heavyOrWorse >= 0.80, $"{id}: {heavyOrWorse:P0} of sacks are Heavy or worse.");
        Assert.True(canTear is >= 0.45 and <= 0.90, $"{id}: {canTear:P0} of sacks can tear.");
    }

    /// <summary>Packs the most valuable items per cell first, wherever they fit.</summary>
    private static double GreedySackKg(GridFootprint sack, Random random)
    {
        var offer = Items.ToArray();
        random.Shuffle(offer);
        var used = new bool[sack.Width, sack.Height];

        return offer
            .Take(ItemsOnOffer)
            .OrderByDescending(item => item.BaseGP / (double)item.Footprint.Cells)
            .Where(item => TryPlace(used, item.Footprint)
                || (item.Rotatable
                    && TryPlace(used, new GridFootprint(item.Footprint.Height, item.Footprint.Width))))
            .Sum(item => item.WeightKg);
    }

    private static bool TryPlace(bool[,] used, GridFootprint size)
    {
        for (var y = 0; y <= used.GetLength(1) - size.Height; y++)
        {
            for (var x = 0; x <= used.GetLength(0) - size.Width; x++)
            {
                var cells = (
                    from dx in Enumerable.Range(x, size.Width)
                    from dy in Enumerable.Range(y, size.Height)
                    select (dx, dy)).ToArray();
                if (cells.Any(cell => used[cell.dx, cell.dy]))
                {
                    continue;
                }

                foreach (var (dx, dy) in cells)
                {
                    used[dx, dy] = true;
                }

                return true;
            }
        }

        return false;
    }
}
