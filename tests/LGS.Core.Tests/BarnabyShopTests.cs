using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class BarnabyShopTests
{
    private const string Hourglass = "068"; // cursed, 240 GP

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    [Fact]
    public void CursedItems_FetchUntaxedCredit_WhichLastsBetweenRuns()
    {
        var (campaign, run, shop) = Visit(gold: 0, new ItemInstance("a", Hourglass), new ItemInstance("b", "002"));
        Assert.Equal(420, shop.CreditFor("a"));
        Assert.Null(shop.CreditFor("b"));
        Assert.False(shop.Sell("b"));
        Assert.True(shop.Sell("a"));

        Assert.Equal(420, campaign.BarnabyCredit);
        Assert.Equal(0, campaign.GoldGP);
        Assert.Single(run.Sack.Items);
        campaign.GetCaught(new TaxStatus());
        Assert.Equal(420, new Campaign(campaign.ToState(), Catalog, Balance).BarnabyCredit);
    }

    [Fact]
    public void AnItemWithoutItsCurse_OrLockedByIt_IsNotForSale()
    {
        var (_, run, shop) = Visit(gold: 0, new ItemInstance("a", Hourglass), new ItemInstance("b", "071"));
        run.LiftCurse("a");

        Assert.Null(shop.CreditFor("a"));
        Assert.Null(shop.CreditFor("b"));
        Assert.Throws<ArgumentException>(() => shop.CreditFor("nothing"));
    }

    [Fact]
    public void TheStock_IsThreeSupplies_TheSameAfterReloading_AndEachSellsOnce()
    {
        var (campaign, run, shop) = Visit(gold: 1000);
        Assert.Equal(3, shop.Stock.Count);
        Assert.All(shop.Stock, item =>
        {
            Assert.Equal(ItemTier.UTIL, item.Def.Tier);
            Assert.InRange(item.PriceGP, item.Def.BaseGP * 1.25 - 0.5, item.Def.BaseGP * 1.25 + 0.5);
        });

        var first = shop.Stock[0];
        Assert.Equal(SackResult.OUT_OF_BOUNDS, shop.Buy(first.Slot, SackArea.MAIN, new GridPoint(9, 9), 0));
        Assert.Equal(1000, campaign.GoldGP);
        Assert.Equal(SackResult.OK, shop.Buy(first.Slot, SackArea.MAIN, new GridPoint(0, 0), 0));
        Assert.Equal(1000 - first.PriceGP, campaign.GoldGP);
        Assert.Throws<ArgumentOutOfRangeException>(() => shop.Buy(first.Slot, SackArea.MAIN, new GridPoint(0, 0), 0));

        var loaded = new Campaign(campaign.ToState(), Catalog, Balance);
        Assert.Equal(shop.Stock, new BarnabyShop(loaded, Catalog, Balance).Stock);

        // Supplies are not loot, so they add no Heat at home.
        var item = Assert.Single(run.Sack.Items);
        Assert.Contains(item.Instance.InstanceId, run.Packed);
        Assert.Equal(0, campaign.Leave(FloorExit.HOME, new TaxStatus())!.HeatGained);
    }

    [Fact]
    public void Credit_IsSpentBeforeGold()
    {
        var (campaign, _, shop) = Visit(gold: 1000, credit: 10);
        var item = shop.Stock[0];
        shop.Buy(item.Slot, SackArea.MAIN, new GridPoint(0, 0), 0);

        Assert.Equal(0, campaign.BarnabyCredit);
        Assert.Equal(1000 - (item.PriceGP - 10), campaign.GoldGP);
    }

    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(0.4, 60, true)]
    [InlineData(0.995, 1, true)]
    public void Mending_CostsOneGoldPerPercent(double durability, int price, bool mends)
    {
        var (campaign, run, shop) = Visit(gold: 100, durability: durability);
        Assert.Equal(price, shop.MendPriceGP);
        Assert.Equal(mends, shop.MendSack());

        Assert.Equal(1, run.SackDurability);
        Assert.Equal(100 - price, campaign.GoldGP);
    }

    [Fact]
    public void Appraising_RevealsABonus_For25()
    {
        var hidden = new ItemInstance("a", "046") { AffixTier = 2 };
        var (campaign, run, shop) = Visit(gold: 100, hidden, new ItemInstance("b", "002"));

        Assert.True(shop.Appraise("a"));
        Assert.False(shop.Appraise("a"));
        Assert.False(shop.Appraise("b"));
        Assert.True(run.Sack.Items[0].Instance.Identified);
        Assert.Equal(75, campaign.GoldGP);
    }

    [Fact]
    public void WithoutMoney_NothingHappens()
    {
        var (campaign, run, shop) = Visit(gold: 0, durability: 0.5, items: new ItemInstance("a", "046") { AffixTier = 1 });

        Assert.Null(shop.Buy(0, SackArea.MAIN, new GridPoint(2, 2), 0));
        Assert.False(shop.MendSack());
        Assert.False(shop.Appraise("a"));
        Assert.Equal(0.5, run.SackDurability);
        Assert.Equal(0, campaign.GoldGP);
        Assert.False(campaign.Pay(1));
    }

    private static (Campaign Campaign, Run Run, BarnabyShop Shop) Visit(int gold, params ItemInstance[] items) =>
        Visit(gold, 0, 1, items);

    private static (Campaign Campaign, Run Run, BarnabyShop Shop) Visit(
        int gold, int credit = 0, double durability = 1, params ItemInstance[] items)
    {
        var campaign = new Campaign(new CampaignState(gold, 0, 0, 1, [], null) { BarnabyCredit = credit }, Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var state = campaign.ToState();
        campaign = new Campaign(state with { Run = state.Run! with { SackDurability = durability } }, Catalog, Balance);
        for (var i = 0; i < items.Length; i++)
        {
            Assert.Equal(SackResult.OK, campaign.Run!.Take(items[i], SackArea.MAIN, new GridPoint(i * 2, 0), 0));
        }

        return (campaign, campaign.Run!, new BarnabyShop(campaign, Catalog, Balance));
    }
}
