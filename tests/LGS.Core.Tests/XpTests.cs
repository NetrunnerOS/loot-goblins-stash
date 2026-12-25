using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Earning XP, buying perks and equipping them. What each perk does is tested elsewhere.</summary>
public sealed class XpTests
{
    private const string Writ = "051"; // 260 GP, fits the pocket
    private const string Hammer = "013"; // 5.8 kg, 260 GP
    private const int TaxDodger = PerkIds.TaxDodger;

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly XpRules Rules = new(Balance);
    private static readonly TaxStatus Tax = new();
    private static readonly GridPoint Tile = new(7, 9);

    [Theory]
    [InlineData(500, 1.2, 2, 500, 250, 100)] // the example Vinny approved
    [InlineData(500, 1, 0, 500, 0, 0)]
    [InlineData(500, 1.01, 0, 500, 250, 0)]
    [InlineData(500, 1.35, 0, 500, 250, 0)]
    [InlineData(500, 1.36, 3, 500, 500, 150)]
    [InlineData(5, 1.2, 1, 5, 2, 0)]
    [InlineData(0, 2, 3, 0, 0, 0)]
    public void Xp_IsLoot_PlusBonusesForGreedAndStealth(
        int netGP, double load, int unseen, int loot, int overload, int stealth)
    {
        var earned = Rules.Earn(netGP, load, unseen);

        Assert.Equal(new EarnedXp(loot, overload, stealth), earned);
        Assert.Equal(loot + overload + stealth, earned.Total);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 250)]
    [InlineData(3, 501)]
    public void GoingHomeFromDeeperFloors_PaysMoreXp(int floors, int depth)
    {
        Assert.Equal(new EarnedXp(501, 0, 0) { Depth = depth }, Rules.Earn(501, 1, 0, floors: floors));
        Assert.Equal(501 + depth, Rules.Earn(501, 1, 0, floors: floors).Total);

        // Dog-tags count for all of it.
        Assert.Equal((501 + depth) / 10, Rules.Earn(501, 1, 0, dogTags: 99, floors).DogTags);
    }

    [Theory]
    [InlineData(-1, 0, 0, 1)]
    [InlineData(0, -1, 0, 1)]
    [InlineData(0, 0, -1, 1)]
    [InlineData(0, 0, 0, 0)]
    public void Xp_RefusesNumbersThatCannotBe(int netGP, double load, int unseen, int floors) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Earn(netGP, load, unseen, 0, floors));

    [Fact]
    public void Prices_FollowTheTier()
    {
        Assert.Equal([600, 2500, 7000], new[] { PerkTier.T1, PerkTier.T2, PerkTier.T3 }.Select(Rules.Price));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Price(PerkTier.CORE));
    }

    [Fact]
    public void ComingHomeOverloaded_CountsTheLighterOfTheTwoLoads()
    {
        // Two hammers are 11.6 kg, on a Sneak whose safe load is 9.
        Assert.Equal(new EarnedXp(442, 221, 44), Trip(hammers: 2, loadWhenCalled: 1.3).Xp);
        Assert.Equal(new EarnedXp(442, 0, 44), Trip(hammers: 2, loadWhenCalled: 0.9).Xp); // filled up on the doorstep
        Assert.Equal(new EarnedXp(442, 0, 44), Trip(hammers: 2, loadWhenCalled: 0).Xp);
        Assert.Equal(new EarnedXp(221, 0, 22), Trip(hammers: 1, loadWhenCalled: 1.3).Xp); // dropped one before leaving

        static RunResult Trip(int hammers, double loadWhenCalled)
        {
            var campaign = Game();
            var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
            for (var i = 0; i < hammers; i++)
            {
                TakeOk(run, new ItemInstance($"hammer{i}", Hammer), x: 2 * i);
            }

            var result = campaign.Leave(FloorExit.HOME, Tax, loadWhenCalled)!;
            Assert.Equal(result.Xp.Total, campaign.Xp);
            return result;
        }
    }

    [Fact]
    public void FloorsWithoutBeingHunted_AreCounted_AlsoAfterReloading()
    {
        var campaign = Game();
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), new ItemInstance("a", Writ));
        campaign.Leave(FloorExit.DOWN, Tax);

        campaign.Run!.MarkSpotted();
        campaign = Reload(campaign);
        Assert.True(campaign.Run!.SpottedHere);
        campaign.Leave(FloorExit.DOWN, Tax);

        campaign = Reload(campaign);
        Assert.True(campaign.Run!.Spotted);
        Assert.False(campaign.Run.SpottedHere);

        // 260 GP less 15% is 221. Two of the three floors went unseen.
        Assert.Equal(new EarnedXp(221, 0, 44) { Depth = 221 }, campaign.Leave(FloorExit.HOME, Tax)!.Xp);
    }

    [Fact]
    public void ACaughtGoblin_EarnsOnlyWhatItsPocketBringsHome_AndLosesNoXp()
    {
        var campaign = Game(xp: 50);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, new ItemInstance("a", Hammer));
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("b", Writ), SackArea.SECRET_POCKET, new GridPoint(0, 0), 0));

        Assert.Equal(new EarnedXp(221, 0, 0), campaign.GetCaught(Tax).Xp);
        Assert.Equal(271, campaign.Xp);
    }

    [Fact]
    public void PackedLoot_EarnsNothing()
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 2, [new ItemInstance("stash1", Writ)], null), Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5, [new PackedLoot("stash1", SackArea.MAIN, new GridPoint(0, 0), 0)]);

        Assert.Equal(0, campaign.Leave(FloorExit.HOME, Tax, 2)!.Xp.Total);
    }

    [Fact]
    public void BuyingAPerk_TakesThePriceOnce()
    {
        var campaign = Game(xp: 3200);
        var changes = 0;
        campaign.Changed += () => changes++;

        Assert.Equal(PerkPurchase.OK, campaign.BuyPerk(TaxDodger));
        Assert.Equal(PerkPurchase.OWNED, campaign.BuyPerk(TaxDodger));
        Assert.Equal(PerkPurchase.NOT_ENOUGH_XP, campaign.BuyPerk(PerkIds.CurseCallous));
        Assert.Equal((700, 1), (campaign.Xp, changes));
        Assert.Equal([TaxDodger], campaign.Perks);

        Assert.Equal(PerkPurchase.OK, campaign.BuyPerk(PerkIds.VulturesNose));
        Assert.Equal(100, Reload(campaign).Xp);
        Assert.Equal([TaxDodger, PerkIds.VulturesNose], Reload(campaign).Perks);
    }

    [Theory]
    [InlineData(1)] // a starting perk
    [InlineData(6)] // does nothing yet
    [InlineData(30)] // for surviving raids
    [InlineData(99)]
    public void SomePerks_AreNotForSale(int id) => Assert.Equal(PerkPurchase.NOT_FOR_SALE, Game(xp: 9999).BuyPerk(id));

    [Fact]
    public void EighteenPerks_AreForSale() => Assert.Equal(
        [2, 3, 5, 8, 9, 10, 11, 12, 15, 16, 20, 22, 23, 24, 25, 26, 27, 28],
        Catalog.Perks.Values.Where(PerkIds.IsForSale).Select(perk => perk.Id).Order());

    [Fact]
    public void Equipping_TakesUpToFive_OfTheGoblinsOwnTreeOrForAnyGoblin()
    {
        int[] bought = [2, 3, 5, 8, 23, 24, 25, 26];
        var campaign = Game(perks: bought);

        campaign.Equip(GoblinVariantId.SNEAK, [2, 3, 23, 24, 25]);
        campaign.Equip(GoblinVariantId.HOARDER, [8, 23]); // bought once, usable by every goblin that may have it
        campaign = Reload(campaign);
        Assert.Equal([2, 3, 23, 24, 25], campaign.EquippedOn(GoblinVariantId.SNEAK));
        Assert.Equal([8, 23], campaign.EquippedOn(GoblinVariantId.HOARDER));
        Assert.Empty(campaign.EquippedOn(GoblinVariantId.PRY_RAT));

        Refuse(GoblinVariantId.SNEAK, 2, 3, 5, 23, 24, 25);
        Refuse(GoblinVariantId.SNEAK, 2, 2);
        Refuse(GoblinVariantId.SNEAK, 8); // the Hoarder's
        Refuse(GoblinVariantId.SNEAK, 27); // not bought
        Refuse(GoblinVariantId.SNEAK, 1); // the starting perk needs no slot
        Assert.Equal([2, 3, 23, 24, 25], campaign.EquippedOn(GoblinVariantId.SNEAK));

        campaign.Equip(GoblinVariantId.SNEAK, []);
        Assert.Empty(Reload(campaign).EquippedOn(GoblinVariantId.SNEAK));

        void Refuse(GoblinVariantId goblin, params int[] ids) =>
            Assert.Throws<ArgumentException>(() => campaign.Equip(goblin, ids));
    }

    [Fact]
    public void Perks_CannotBeBoughtOrSwappedDuringARun_WhichKeepsWhatItStartedWith()
    {
        var campaign = Game(xp: 9999, perks: [TaxDodger]);
        campaign.Equip(GoblinVariantId.SNEAK, [TaxDodger]);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);

        Assert.Throws<InvalidOperationException>(() => campaign.BuyPerk(PerkIds.VulturesNose));
        Assert.Throws<InvalidOperationException>(() => campaign.Equip(GoblinVariantId.SNEAK, []));
        Assert.True(Reload(campaign).Run!.Perks.Has(TaxDodger));
    }

    [Fact]
    public void TheTaxDodger_CountsForTheTripAndForSalesAfterIt()
    {
        var campaign = Game(perks: [TaxDodger]);
        campaign.Equip(GoblinVariantId.SNEAK, [TaxDodger]);
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), new ItemInstance("a", Hammer));
        Assert.Equal(236, campaign.Leave(FloorExit.HOME, Tax)!.NetGP); // 260 GP less 9%

        // Taking the perk off afterwards does not matter, but the next trip without it does.
        campaign.Equip(GoblinVariantId.SNEAK, []);
        campaign = Reload(campaign);
        Assert.True(campaign.DodgesTax);
        var state = campaign.ToState();
        Assert.Equal(236, Sell(campaign));

        campaign = new Campaign(state, Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(221, Sell(campaign));

        static int Sell(Campaign campaign) => campaign.Sell([campaign.Stash[0].InstanceId], Tax).NetGP;
    }

    [Fact]
    public void BrokenStates_AreRejected()
    {
        var good = Game(perks: [2, 8]);
        good.Equip(GoblinVariantId.SNEAK, [2]);
        good.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var state = good.ToState();
        _ = new Campaign(state, Catalog, Balance);

        CampaignState[] bad =
        [
            state with { Xp = -1 },
            state with { Perks = [2, 2] },
            state with { Perks = [2, 99] },
            state with { Perks = [2, 4] },
            state with { Perks = null! },
            state with { Equipped = null! },
            state with { Equipped = [null!] },
            state with { Equipped = [new(GoblinVariantId.SNEAK, [8])] },
            state with { Equipped = [new(GoblinVariantId.SNEAK, null!)] },
            state with { Equipped = [new((GoblinVariantId)9, [])] },
            state with { Equipped = [new(GoblinVariantId.SNEAK, [2]), new(GoblinVariantId.SNEAK, [])] },
            state with { Run = state.Run! with { Perks = [3] } },
            state with { Run = state.Run! with { Perks = null! } },
            state with { Run = state.Run! with { UnseenFloors = 3 } },
            state with { Run = state.Run! with { UnseenFloors = -1 } },
        ];
        Assert.All(bad, broken => Assert.Throws<DataValidationException>(() => new Campaign(broken, Catalog, Balance)));
    }

    private static Campaign Game(int xp = 0, params int[] perks) =>
        new(new CampaignState(0, 0, 0, 1, [], null) { Xp = xp, Perks = perks }, Catalog, Balance);

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static void TakeOk(Run run, ItemInstance item, int x = 0) =>
        Assert.Equal(SackResult.OK, run.Take(item, SackArea.MAIN, new GridPoint(x, 0), 0));
}
