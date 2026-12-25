using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Earning the tricks that are not open from the start, and what those change in the sack and at home.</summary>
public sealed class FeatTests
{
    private const string Dagger = "002";
    private const string Sword = "001"; // two squares
    private const string Hammer = "013"; // 260 GP
    private const string Goblet = "070"; // cursed

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly TaxStatus Tax = new();
    private static readonly GridPoint Tile = new(7, 9);

    [Fact]
    public void TwelveTricksAreOpen_TwoOfEachFamilyAreEarned_AndMastersNeedNothing()
    {
        var campaign = Game();
        Assert.Equal(24, TrickRules.All.Count);
        Assert.Equal(12, TrickRules.All.Count(trick => !trick.IsMaster && campaign.IsOpen(trick.Id)));
        Assert.All(TrickRules.All.Where(trick => trick.IsMaster), trick => Assert.True(campaign.IsOpen(trick.Id)));
        Assert.All(TrickRules.All.GroupBy(trick => trick.Family), family =>
        {
            Assert.Equal(6, family.Count());
            Assert.Equal(2, family.Count(trick => trick.FeatKey is not null));
        });
        Assert.All(TrickRules.All, trick => Assert.Equal(trick.FeatKey is not null, campaign.FeatGoal(trick.Id) > 0));
    }

    [Fact]
    public void ATrickIsOnlyOnOffer_OnceItIsEarned()
    {
        TrickId[] earned = [.. TrickRules.All.Where(trick => trick.FeatKey is not null).Select(trick => trick.Id)];
        var seen = new HashSet<TrickId>();
        for (var seed = 0; seed < 80; seed++)
        {
            var campaign = Game();
            campaign.StartRun(GoblinVariantId.SNEAK, 1, seed);
            Assert.Empty(campaign.TrickOffer.Intersect(earned));

            campaign = Game([.. earned.Select(trick => new TrickFeat(trick, 1, true))]);
            campaign.StartRun(GoblinVariantId.SNEAK, 1, seed);
            seen.UnionWith(campaign.TrickOffer.Intersect(earned));
        }

        Assert.Equal(earned.Order(), seen.Order());
    }

    [Fact]
    public void FiveFloorsWithoutAHunt_EarnTheLivingShadow_AlsoOverSeveralTrips()
    {
        var campaign = Game();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        campaign.Leave(FloorExit.DOWN, Tax);
        campaign.Run!.MarkSpotted();
        campaign.Leave(FloorExit.DOWN, Tax); // this one does not count
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(new TrickFeat(TrickId.LIVING_SHADOW, 2, false), campaign.FeatOf(TrickId.LIVING_SHADOW));

        campaign = Reload(campaign);
        campaign.StartRun(GoblinVariantId.HOARDER, 1, 2);
        campaign.Leave(FloorExit.DOWN, Tax);
        campaign.GetCaught(Tax); // nor does a floor it is caught on
        Assert.Equal(3, campaign.FeatOf(TrickId.LIVING_SHADOW).Done);

        campaign.StartRun(GoblinVariantId.SNEAK, 1, 3);
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.False(campaign.IsOpen(TrickId.LIVING_SHADOW));
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.True(campaign.IsOpen(TrickId.LIVING_SHADOW));
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(new TrickFeat(TrickId.LIVING_SHADOW, 5, true), Reload(campaign).FeatOf(TrickId.LIVING_SHADOW));
    }

    [Fact]
    public void GettingPastTheCandleClub_EarnsTheSnuffDart()
    {
        Assert.False(After(SquadId.VETERANS, caught: false).IsOpen(TrickId.SNUFF_DART));
        Assert.False(After(SquadId.CANDLE_CLUB, caught: true).IsOpen(TrickId.SNUFF_DART));
        Assert.True(After(SquadId.CANDLE_CLUB, caught: false).IsOpen(TrickId.SNUFF_DART));

        static Campaign After(SquadId squad, bool caught)
        {
            var campaign = Trip();
            var state = campaign.ToState();
            campaign = new Campaign(
                state with { Run = state.Run! with { Ways = [new Way(squad, MoodId.CALM)] } }, Catalog, Balance);
            _ = caught ? campaign.GetCaught(Tax) : campaign.Leave(FloorExit.DOWN, Tax);
            return campaign;
        }
    }

    [Fact]
    public void ThingsThatShatter_CountForVolatileRecycling()
    {
        var campaign = Trip();
        var run = campaign.Run!;
        TakeOk(run, new ItemInstance("a", Dagger));
        Assert.True(run.Smash("a", Tile));
        Assert.Equal(1, campaign.FeatOf(TrickId.VOLATILE_RECYCLING).Done);

        // A sack that tears breaks what is fragile. What lies there broken does not break again.
        var fragile = Catalog.Items.Values.First(item => item.Tags.Contains(ItemTag.FRAGILE) && item.Footprint.Cells <= 4).Id;
        TakeOk(run, new ItemInstance("b", fragile));
        var tears = new SeamTearRules(Balance);
        while (run.Sack.Items.Count > 0)
        {
            run.CheckSeam(tears, 5, Tile);
        }

        Assert.Equal(2, campaign.FeatOf(TrickId.VOLATILE_RECYCLING).Done);
        var broken = run.Dropped.Single(dropped => dropped.Item.InstanceId == "b").Item;
        TakeOk(run, broken);
        while (run.Sack.Items.Count > 0)
        {
            run.CheckSeam(tears, 5, Tile);
        }

        Assert.Equal(2, campaign.FeatOf(TrickId.VOLATILE_RECYCLING).Done);
    }

    [Fact]
    public void TheMostGoldOfOneTrip_CountsForTheSecondBasket()
    {
        var campaign = Game();
        Assert.Equal(1000, campaign.FeatGoal(TrickId.SECOND_BASKET));
        Bring(1);
        var one = campaign.FeatOf(TrickId.SECOND_BASKET).Done;
        Assert.InRange(one, 200, 260);
        Bring(1);
        Assert.Equal(one, campaign.FeatOf(TrickId.SECOND_BASKET).Done); // trips do not add up

        Bring(5);
        Assert.Equal(new TrickFeat(TrickId.SECOND_BASKET, 1000, true), campaign.FeatOf(TrickId.SECOND_BASKET));

        void Bring(int hammers)
        {
            campaign.StartRun(GoblinVariantId.HOARDER, 1, 1);
            for (var i = 0; i < hammers; i++)
            {
                var item = new ItemInstance($"h{i}", Hammer);
                var place = campaign.Run!.Sack.FindPlace(item)!;
                Assert.Equal(SackResult.OK, campaign.Run.Take(item, place.Area, place.Origin, place.Rotation));
            }

            campaign.Leave(FloorExit.HOME, Tax);
        }
    }

    [Fact]
    public void OnlyTheDumbwaiterInAHunt_CountsForOverdrive()
    {
        var campaign = Game();
        for (var trip = 0; trip < 3; trip++)
        {
            Assert.Equal(trip, campaign.FeatOf(TrickId.DUMBWAITER_OVERDRIVE).Done);
            campaign.StartRun(GoblinVariantId.SNEAK, 1, trip);
            campaign.Leave(FloorExit.DOWN, Tax, hunted: true);
            campaign.Leave(FloorExit.HOME, Tax, hunted: true);
        }

        Assert.True(campaign.IsOpen(TrickId.DUMBWAITER_OVERDRIVE));
    }

    [Fact]
    public void CursedLoot_CountsOnce_WhenItComesHomeCursed()
    {
        var campaign = Trip();
        TakeOk(campaign.Run!, new ItemInstance("a", Goblet));
        TakeOk(campaign.Run!, new ItemInstance("b", Goblet), 1);
        TakeOk(campaign.Run!, new ItemInstance("c", Dagger), 2);
        Assert.True(campaign.Run!.LiftCurse("b"));
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(1, campaign.FeatOf(TrickId.CURSE_LOVER).Done);

        // Taking it along again and bringing it back does not count.
        var cursed = campaign.Stash.First(item => CurseRules.IsCursed(Catalog.Items[item.DefId], item)).InstanceId;
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1, campaign.FindRoom(GoblinVariantId.SNEAK, [cursed]));
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(1, campaign.FeatOf(TrickId.CURSE_LOVER).Done);
    }

    [Fact]
    public void WhatWasDone_NeverGoesPastTheGoal_AndEarnedTricksStay()
    {
        var campaign = Game(new TrickFeat(TrickId.OLD_FRIENDS, 9, false), new TrickFeat(TrickId.LOUD_MOUTH, 3, true));
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        campaign.Run!.Achieve(TrickId.OLD_FRIENDS, 5);
        Assert.Equal(new TrickFeat(TrickId.OLD_FRIENDS, 10, true), campaign.FeatOf(TrickId.OLD_FRIENDS));

        // Its goal went up since it was earned.
        Assert.True(campaign.IsOpen(TrickId.LOUD_MOUTH));
        campaign.Run.Achieve(TrickId.LOUD_MOUTH, 1);
        Assert.Equal(new TrickFeat(TrickId.LOUD_MOUTH, 4, true), campaign.FeatOf(TrickId.LOUD_MOUTH));
        campaign.Run.Achieve(TrickId.LOUD_MOUTH, 0);
        Assert.Equal(4, campaign.FeatOf(TrickId.LOUD_MOUTH).Done);

        // A trick that was open all along has nothing to count.
        campaign.Run.Achieve(TrickId.QUICK_FEET, 3);
        Assert.Equal(0, campaign.FeatOf(TrickId.QUICK_FEET).Done);
    }

    [Fact]
    public void TheBasket_TakesFourSquaresHome_OncePerFloor_WhateverHappensNext()
    {
        var campaign = Trip(TrickId.SECOND_BASKET);
        var run = campaign.Run!;
        Assert.Equal(4, run.Perks.BasketCells);
        foreach (var (id, x) in new[] { ("a", 0), ("b", 1), ("c", 2) })
        {
            TakeOk(run, new ItemInstance(id, Sword), x);
        }

        Assert.False(run.CanSendBasket([]));
        Assert.False(run.CanSendBasket(["nothing"]));
        Assert.False(run.SendBasket(["a", "b", "c"])); // six squares
        Assert.True(run.SendBasket(["a", "b", "a"]));
        Assert.Equal(["a", "b"], run.SentHome.Select(item => item.InstanceId));

        campaign = Reload(campaign);
        Assert.True(campaign.Run!.BasketSent);
        Assert.False(campaign.Run.SendBasket(["c"]));
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.True(campaign.Run.CanSendBasket(["c"]));

        var result = campaign.GetCaught(Tax);
        Assert.Equal(2, result.Kept.Count);
        Assert.Single(result.Lost);
        Assert.True(result.NetGP > 0);
    }

    [Fact]
    public void WithoutTheTrick_NoBasketGoes()
    {
        var run = Trip().Run!;
        TakeOk(run, new ItemInstance("a", Dagger));
        Assert.False(run.SendBasket(["a"]));
    }

    [Fact]
    public void ACurseLover_IsNeverHurtByCurses_AndFasterForEach()
    {
        var lover = Trip(TrickId.CURSE_LOVER).Run!.Perks;
        var plain = Trip().Run!.Perks;
        Assert.Equal((0, 7), (lover.CurseDamage(7), plain.CurseDamage(7)));
        Assert.Equal(1, plain.CursedSpeedMult(3));
        Assert.Equal([1, 1.06, 1.18, 1.3, 1.3], new[] { 0, 1, 3, 5, 9 }.Select(things => Math.Round(lover.CursedSpeedMult(things), 9)));

        var draining = Catalog.Items.Values.First(item => item.Curse?.Effects.OfType<HpDrainCurseEffect>().Any() == true).Id;
        Assert.Contains(Hurts(), curse => curse.What == CurseHappening.DAMAGE);
        Assert.DoesNotContain(Hurts(TrickId.CURSE_LOVER), curse => curse.What == CurseHappening.DAMAGE);

        CurseEvent[] Hurts(params TrickId[] tricks)
        {
            var run = Trip(tricks).Run!;
            TakeOk(run, new ItemInstance("a", draining));
            return [.. Enumerable.Range(0, 300).SelectMany(_ => run.StepCurses(1))];
        }
    }

    [Fact]
    public void BrokenStates_AreRejected()
    {
        var home = Game().ToState();
        CampaignState[] bad =
        [
            home with { Feats = null! },
            home with { Feats = [null!] },
            home with { Feats = [new TrickFeat(TrickId.LOUD_MOUTH, -1, false)] },
            home with { Feats = [new TrickFeat((TrickId)99, 1, false)] },
            home with { Feats = [new TrickFeat(TrickId.LOUD_MOUTH, 1, false), new TrickFeat(TrickId.LOUD_MOUTH, 2, false)] },
        ];
        Assert.All(bad, broken => Assert.Throws<DataValidationException>(() => new Campaign(broken, Catalog, Balance)));
    }

    private static Campaign Game(params TrickFeat[] feats) => new(
        new CampaignState(0, 0, 0, 1, [], null) { Feats = feats, Trips = 0 }, Catalog, Balance);

    /// <summary>A Sneak on Floor 1 that holds these tricks and has none left to pick.</summary>
    private static Campaign Trip(params TrickId[] tricks)
    {
        var campaign = Game();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var state = campaign.ToState();
        return new Campaign(state with { Run = state.Run! with { Tricks = tricks, PicksLeft = 0 } }, Catalog, Balance);
    }

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static void TakeOk(Run run, ItemInstance item, int x = 0) =>
        Assert.Equal(SackResult.OK, run.Take(item, SackArea.MAIN, new GridPoint(x, 0), 0));
}
