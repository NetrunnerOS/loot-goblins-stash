using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Treasures that do more than sell: in the sack, on the shelf at home, and in Barnaby's hands.</summary>
public sealed class TreasureTests
{
    private const string Hood = "037"; // cloth, 1 x 1
    private const string Hammer = "013"; // 260 GP
    private const string Purse = "041";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly TaxStatus Tax = new();

    [Fact]
    public void TheStilettos_MakeNoNoise_WhileTheyTouchCloth()
    {
        var contacts = new SackContactResolver(Balance);
        var stilettos = Packed("a", TreasureIds.PairedStilettos, 0);

        Assert.Equal(1, contacts.Resolve([stilettos]).TotalClink);
        Assert.Equal(1, contacts.Resolve([stilettos, Packed("b", Hood, 2)]).TotalClink);
        Assert.Equal(0, contacts.Resolve([stilettos, Packed("b", Hood, 1)]).TotalClink);

        // Other metal still clinks a little next to cloth.
        Assert.Equal(3, contacts.Resolve([Packed("a", TreasureIds.GoldTeeth, 0), Packed("b", Hood, 1)]).TotalClink);
    }

    [Fact]
    public void OnlyAnItemThatSharesASide_TouchesCloth()
    {
        var sack = new Sack(Catalog.GoblinVariants[GoblinVariantId.SNEAK], Catalog.Items);
        Assert.Equal(SackResult.OK, sack.Place(new ItemInstance("lantern", TreasureIds.WispLantern), SackArea.MAIN, new GridPoint(0, 0), 0));
        Assert.Equal(SackResult.OK, sack.Place(new ItemInstance("hood", Hood), SackArea.MAIN, new GridPoint(1, 2), 0));
        Assert.False(sack.TouchesCloth(sack.Items[0]));

        Assert.Equal(SackResult.OK, sack.Move("hood", SackArea.MAIN, new GridPoint(1, 1), 0));
        Assert.True(sack.TouchesCloth(sack.Items[0]));
        Assert.False(sack.TouchesCloth(sack.Items[1]));
    }

    [Fact]
    public void AGlow_ShowsInTheDark_ButNotWhereItIsBrighterAlready()
    {
        var rules = new DetectionRules(Balance);
        Assert.Equal(2.5, Sight(TileLight.DARK, 0.5) / Sight(TileLight.DARK, 0), 9);
        Assert.Equal(Sight(TileLight.DIM, 0), Sight(TileLight.DIM, 0.5));
        Assert.Equal(Sight(TileLight.TORCHLIT, 0), Sight(TileLight.TORCHLIT, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Sight(TileLight.DARK, -1));

        double Sight(TileLight light, double glow) => rules.SightPerSecond(1, ViewZone.CENTER, light, 1, 4, glow);
    }

    [Fact]
    public void TheSerpent_Shatters_WhenItFallsOutOfATornSack()
    {
        var rules = new SeamTearRules(Balance);
        for (var seed = 1; seed <= 10; seed++)
        {
            var campaign = new Campaign(Catalog, Balance);
            var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, seed);
            Take(run, TreasureIds.JadeSerpent);
            SeamTear tear;
            do
            {
                tear = run.CheckSeam(rules, 1.6, new GridPoint(1, 1));
            }
            while (tear.Spilled.Count == 0);

            Assert.Equal(ConditionTier.SHATTERED, Assert.Single(tear.Spilled).Condition);
            Assert.Equal(tear.Spilled[0], Assert.Single(run.Dropped).Item);
        }

        // Putting it down does not hurt it.
        var careful = new Campaign(Catalog, Balance).StartRun(GoblinVariantId.SNEAK, 1, 5);
        Take(careful, TreasureIds.JadeSerpent);
        careful.Drop("item0", new GridPoint(1, 1));
        Assert.Equal(ConditionTier.INTACT, Assert.Single(careful.Dropped).Item.Condition);
    }

    [Fact]
    public void AWholeSerpentOnTheShelf_BringsIn5PercentMore()
    {
        // 260 GP less 15% is 221, and 5% more is 232.05.
        Assert.Equal(221, Sell("x"));
        Assert.Equal(232, Sell("x", new ItemInstance("s", TreasureIds.JadeSerpent)));
        Assert.Equal(232, Sell("x", new ItemInstance("s", TreasureIds.JadeSerpent), new ItemInstance("t", TreasureIds.JadeSerpent)));
        Assert.Equal(221, Sell("x", new ItemInstance("s", TreasureIds.JadeSerpent, ConditionTier.SHATTERED)));

        // Selling it as well ends it: (260 + 135) less 15%.
        var campaign = Shelf(new ItemInstance("x", Hammer), new ItemInstance("s", TreasureIds.JadeSerpent));
        Assert.Equal(335, campaign.Sell(["x", "s"], Tax).NetGP);

        static int Sell(string id, params ItemInstance[] others)
        {
            var campaign = Shelf([new ItemInstance(id, Hammer), .. others]);
            var value = campaign.Sell([id], Tax);
            Assert.Equal(0.15, value.TaxRate, 9);
            Assert.Equal(campaign.GoldGP, value.NetGP);
            return value.NetGP;
        }
    }

    [Fact]
    public void TheSerpent_AddsToCoins_ButNotToHeatOrXp()
    {
        var plain = ComeHome(Shelf(), new ItemInstance("coins", Purse) { StackUnits = 100 });
        var richer = ComeHome(Shelf(new ItemInstance("s", TreasureIds.JadeSerpent)), new ItemInstance("coins", Purse) { StackUnits = 100 });

        Assert.Equal((85, 89), (plain.CoinsGP, richer.CoinsGP));
        Assert.Equal((plain.NetGP, plain.HeatGained, plain.Xp), (richer.NetGP, richer.HeatGained, richer.Xp));

        // It has to stand there already when the coins come home.
        var first = ComeHome(Shelf(), new ItemInstance("coins", Purse) { StackUnits = 100 }, new ItemInstance("s", TreasureIds.JadeSerpent));
        Assert.Equal(85, first.CoinsGP);
    }

    [Fact]
    public void ASoldLedger_LowersTax_ForTheNextTripAndTheSalesAfterIt()
    {
        var campaign = Shelf(
            new ItemInstance("ledger", TreasureIds.DebtLedger), new ItemInstance("spare", TreasureIds.DebtLedger),
            new ItemInstance("x", Hammer), new ItemInstance("y", Hammer), new ItemInstance("z", Hammer));
        Assert.Equal(0.15, campaign.Sell(["ledger", "spare"], Tax).TaxRate, 9);
        Assert.Equal((true, false), (campaign.LedgerSold, campaign.LedgerCounts));
        Assert.Equal(0.15, campaign.Sell(["x"], Tax).TaxRate, 9);

        campaign = Reload(campaign);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Assert.Equal((false, true), (campaign.LedgerSold, campaign.LedgerCounts));
        Take(run, Purse, units: 100);
        campaign = Reload(campaign);
        Assert.Equal(90, campaign.Leave(FloorExit.HOME, Tax)!.CoinsGP);
        Assert.Equal(0.1, campaign.Sell(["y"], Tax).TaxRate, 9);

        // It ends when the goblin leaves again, also for a second ledger sold together with the first.
        campaign = Reload(campaign);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(0.15, campaign.Sell(["z"], Tax).TaxRate, 9);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 7)] // 3% of 243, which is 221 for the hammer and 22 for one floor unseen
    [InlineData(10, 24)]
    [InlineData(15, 24)]
    public void DogTagsOnTheShelf_AddXp_UpTo10Percent(int tags, int xp)
    {
        var campaign = Shelf([.. Enumerable.Range(0, (tags + 4) / 5).Select(i =>
            new ItemInstance($"tags{i}", TreasureIds.DogTags) { StackUnits = Math.Min(5, tags - (5 * i)) })]);
        var earned = ComeHome(campaign, new ItemInstance("x", Hammer)).Xp;

        Assert.Equal(new EarnedXp(221, 0, 22) { DogTags = xp }, earned);
        Assert.Equal(243 + xp, campaign.Xp);
        Assert.Throws<ArgumentOutOfRangeException>(() => new XpRules(Balance).Earn(1, 0, 0, dogTags: -1));
    }

    [Fact]
    public void ShelfHelp_CountsOneWholeSerpent_AndTagsUpToTheirMost()
    {
        var campaign = Shelf(
            new ItemInstance("broken", TreasureIds.JadeSerpent, ConditionTier.SHATTERED),
            new ItemInstance("first", TreasureIds.JadeSerpent, ConditionTier.BATTLE_WORN),
            new ItemInstance("second", TreasureIds.JadeSerpent),
            new ItemInstance("tags1", TreasureIds.DogTags) { StackUnits = 5 },
            new ItemInstance("tags2", TreasureIds.DogTags) { StackUnits = 3 },
            new ItemInstance("tags3", TreasureIds.DogTags) { StackUnits = 5 },
            new ItemInstance("tags4", TreasureIds.DogTags),
            new ItemInstance("ledger", TreasureIds.DebtLedger));

        AssertHelp([], ("first", 0.05), ("tags1", 0.05), ("tags2", 0.03), ("tags3", 0.02));

        // What goes along on the next run makes room for the rest.
        AssertHelp(["first", "tags1"], ("second", 0.05), ("tags2", 0.03), ("tags3", 0.05), ("tags4", 0.01));

        void AssertHelp(HashSet<string> leaving, params (string Id, double Share)[] expected) => Assert.Equal(
            expected, campaign.ShelfHelp(leaving).Select(help => (help.Key, Math.Round(help.Value, 9))));
    }

    [Fact]
    public void TongueJerky_GetsThreeNewThingsOutOfBarnaby()
    {
        var campaign = new Campaign(new CampaignState(9999, 0, 0, 1, [], null), Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.HOARDER, 1, 5);
        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(SackResult.OK, run.Take(
                new ItemInstance($"jerky{i}", SupplyIds.TongueJerky), SackArea.MAIN, new GridPoint(i % 6, 4 + (i / 6)), 0));
        }

        Take(run, Hammer);
        var shop = new BarnabyShop(campaign, Catalog, Balance);
        Assert.False(shop.GiveJerky("item12"));
        var place = run.Sack.FindPlace(new ItemInstance("bought", shop.Stock[0].Def.Id))!;
        Assert.Equal(SackResult.OK, shop.Buy(0, place.Area, place.Origin, place.Rotation));
        var first = new BarnabyShop(campaign, Catalog, Balance).Stock.Select(item => item.Def.Id).ToArray();
        Assert.Equal(2, first.Length);

        Assert.True(shop.GiveJerky("jerky0"));
        Assert.DoesNotContain(run.Sack.Items, item => item.Instance.InstanceId == "jerky0");
        var second = shop.Stock.Select(item => item.Def.Id).ToArray();
        Assert.Equal(3, second.Length);
        Assert.Empty(first.Intersect(second));
        Assert.Equal(shop.Stock, new BarnabyShop(Reload(campaign), Catalog, Balance).Stock);

        // He has 29 kinds of supplies, and shows all of them before any comes back. His own jerky is not for sale.
        var seen = new HashSet<string>(second);
        for (var i = 1; i < 9; i++)
        {
            Assert.True(shop.GiveJerky($"jerky{i}"));
            Assert.All(shop.Stock, item => Assert.True(seen.Add(item.Def.Id)));
        }

        Assert.DoesNotContain(SupplyIds.TongueJerky, seen);
        Assert.True(shop.GiveJerky("jerky9"));
        Assert.DoesNotContain(shop.Stock, item => item.Def.Id == SupplyIds.TongueJerky);
        Assert.True(shop.GiveJerky("jerky10"));
        Assert.Equal(3, shop.Stock.Count);
    }

    [Fact]
    public void ATool_BreaksAfterItsLastUse()
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Take(run, SupplyIds.PryBar);
        for (var used = 1; used < 5; used++)
        {
            run.OpenPassage("item0", 5);
            Assert.Equal(used, run.Sack.Items.Single().Instance.Used);
            campaign = Reload(campaign);
            run = campaign.Run!;
        }

        run.OpenPassage("item0", 5);
        Assert.Empty(run.Sack.Items);
        Assert.Throws<ArgumentOutOfRangeException>(() => run.OpenPassage("item0", 0));
    }

    [Fact]
    public void SellingToAMonster_FillsThePurseAtOnce()
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Take(run, TreasureIds.SnappedCrossbow);
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("stuck", "071"), SackArea.MAIN, new GridPoint(3, 0), 0));

        Assert.False(campaign.SellCarried("stuck", 10));
        Assert.True(campaign.SellCarried("item0", 52));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.SellCarried("stuck", -1));
        campaign.GetCaught(Tax);
        Assert.Equal(52, Reload(campaign).GoldGP);
    }

    private static PackedItem Packed(string id, string defId, int x) => PackedItem.From(
        Catalog.Items[defId], new ItemInstance(id, defId) { Placement = new Placement(new GridPoint(x, 0), 0, false) });

    private static Campaign Shelf(params ItemInstance[] stash) =>
        new(new CampaignState(0, 0, 0, 100, stash, null), Catalog, Balance);

    /// <summary>Brings some loot home from the first floor, unseen.</summary>
    private static RunResult ComeHome(Campaign campaign, params ItemInstance[] loot)
    {
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        for (var i = 0; i < loot.Length; i++)
        {
            Assert.Equal(SackResult.OK, run.Take(loot[i], SackArea.MAIN, new GridPoint(2 * i, 0), 0));
        }

        return campaign.Leave(FloorExit.HOME, Tax)!;
    }

    private static void Take(Run run, string defId, int units = 1)
    {
        var item = new ItemInstance($"item{run.Sack.Items.Count}", defId) { StackUnits = units };
        var place = run.Sack.FindPlace(item)!;
        Assert.Equal(SackResult.OK, run.Take(item, place.Area, place.Origin, place.Rotation));
    }

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);
}
