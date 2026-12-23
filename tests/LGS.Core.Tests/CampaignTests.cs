using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class CampaignTests
{
    private const string Dagger = "002"; // 22 GP, fits the pocket
    private const string Coins = "041";
    private const string DogTags = "043"; // 25 GP each, stacks to 5
    private const string RoyalSword = "020"; // 750 GP
    private const string Ring = "046"; // 120 GP, fits the pocket
    private const string Writ = "051"; // 260 GP, royal, fits the pocket
    private const string Gauntlet = "071"; // cannot be dropped

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly TaxStatus Tax = new();
    private static readonly GridPoint Tile = new(7, 9);

    private static Campaign NewGame(int finishedThemes = 0) =>
        new(new CampaignState(0, 0, finishedThemes, 1, [], null), Catalog, Balance);

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static ItemInstance Item(string id, string defId, int units = 1) => new(id, defId) { StackUnits = units };

    private static SackResult Take(Run run, ItemInstance item, int x = 0, int y = 0, bool pocket = false) =>
        run.Take(item, pocket ? SackArea.SECRET_POCKET : SackArea.MAIN, new GridPoint(x, y), 0);

    private static void TakeOk(Run run, ItemInstance item, int x = 0, int y = 0, bool pocket = false) =>
        Assert.Equal(SackResult.OK, Take(run, item, x, y, pocket));

    [Fact]
    public void Poison_StartsOver_AndCountsWholeSeconds()
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 1);
        Assert.Equal(0, run.StepPoison(1));

        run.Poison(3);
        Assert.Equal([0, 0, 1], new[] { run.StepPoison(0.4), run.StepPoison(0.4), run.StepPoison(0.2) });
        run.Poison(1);
        Assert.Equal(2, run.PoisonSeconds, 6);
        run.Poison(3);
        Assert.Equal(3, run.StepPoison(5));
        Assert.Equal(0, run.PoisonSeconds);
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Poison(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Poison(double.NaN));
    }

    [Fact]
    public void ARun_IsThreeFloors_AndFinishingItUnlocksTheNextTheme()
    {
        var campaign = NewGame();
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.StartRun(GoblinVariantId.SNEAK, 2, 5));
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Assert.Equal((1, 1), (run.Floor, run.Theme));

        Assert.Null(campaign.Leave(FloorExit.DOWN, Tax));
        Assert.Null(campaign.Leave(FloorExit.DOWN, Tax));
        Assert.Equal(3, run.Floor);
        Assert.Equal(1, campaign.DeepestTheme);

        Assert.Throws<InvalidOperationException>(() => campaign.Leave(FloorExit.DOWN, Tax));
        Assert.Equal(RunEnd.FINISHED, campaign.Leave(FloorExit.HOME, Tax)!.End);
        Assert.Null(campaign.Run);
        Assert.Equal(2, campaign.DeepestTheme);
        Assert.Equal(4, campaign.StartRun(GoblinVariantId.SNEAK, 2, 6).Floor);
    }

    [Fact]
    public void FinishingAnEarlierTheme_OrTheLastOne_UnlocksNothingMore()
    {
        var campaign = NewGame(finishedThemes: 3);
        Finish(1);
        Assert.Equal(3, campaign.FinishedThemes);
        Finish(4);
        Assert.Equal((4, 4), (campaign.FinishedThemes, campaign.DeepestTheme));

        void Finish(int theme)
        {
            campaign.StartRun(GoblinVariantId.SNEAK, theme, 5);
            campaign.Leave(FloorExit.DOWN, Tax);
            campaign.Leave(FloorExit.DOWN, Tax);
            campaign.Leave(FloorExit.HOME, Tax);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void GoingHomeEarly_KeepsTheLoot_ButTheNextRunStartsOver(int floorsDown)
    {
        var campaign = NewGame();
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), Item("a", RoyalSword));
        for (var i = 0; i < floorsDown; i++)
        {
            campaign.Leave(FloorExit.DOWN, Tax);
        }

        Assert.Equal(RunEnd.WENT_HOME, campaign.Leave(FloorExit.HOME, Tax)!.End);

        Assert.Equal(RoyalSword, Assert.Single(campaign.Stash).DefId);
        Assert.Equal(1, campaign.DeepestTheme);
        var next = campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        Assert.Equal(1, next.Floor);
        Assert.Empty(next.Sack.Items);
    }

    [Fact]
    public void Home_ShelvesItems_TaxesCoins_AndRaisesHeat()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", RoyalSword));
        TakeOk(run, Item("b", Coins, 100), x: 4);
        run.MarkSpotted();
        run.MarkSpotted();

        var result = campaign.Leave(FloorExit.HOME, Tax)!;

        // 850 GP less 15% is 722. Heat: 722 / 100, 12 for the royal sword, 15 for being spotted.
        Assert.Equal((85, 722), (result.CoinsGP, result.NetGP));
        Assert.Equal(34.22, result.HeatGained, 9);
        Assert.Equal(34.22, campaign.Heat, 9);
        Assert.Equal(85, campaign.GoldGP);
        Assert.Empty(result.Lost);
        Assert.Null(Assert.Single(campaign.Stash).Placement);
    }

    [Fact]
    public void Caught_LosesTheSack_ButNotThePocketOrTheStash()
    {
        var campaign = NewGame();
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), Item("old", Dagger));
        campaign.Leave(FloorExit.HOME, Tax);
        var heat = campaign.Heat;

        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        TakeOk(run, Item("a", RoyalSword));
        TakeOk(run, Item("b", Coins, 100), x: 4);
        TakeOk(run, Item("c", Ring), pocket: true);
        run.MarkSpotted();
        var result = campaign.GetCaught(Tax);

        Assert.Equal(RunEnd.CAUGHT, result.End);
        Assert.Equal(["a", "b"], result.Lost.Select(item => item.InstanceId));
        Assert.Equal([Dagger, Ring], campaign.Stash.Select(item => item.DefId));
        Assert.Equal(0, campaign.GoldGP);
        Assert.Equal(1.02, campaign.Heat - heat, 9); // only the ring, 120 GP less 15%
    }

    private static Campaign GameWithStash(params string[] defIds)
    {
        var stash = defIds.Select((defId, index) => Item($"stash{index + 1}", defId)).ToArray();
        return new(new CampaignState(0, 0, 0, stash.Length + 1, stash, null), Catalog, Balance);
    }

    private static PackedLoot Pack(string id, int x, bool pocket = false) =>
        new(id, pocket ? SackArea.SECRET_POCKET : SackArea.MAIN, new GridPoint(x, 0), 0);

    [Fact]
    public void PackedItems_LeaveTheStash_AndAddNoHeatWhenTheyComeBack()
    {
        var campaign = GameWithStash(RoyalSword, Dagger, Ring);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5, [Pack("stash1", 0), Pack("stash2", 1)]);
        Assert.Equal("stash3", Assert.Single(campaign.Stash).InstanceId);

        campaign = Reload(campaign);
        TakeOk(campaign.Run!, Item("a", Ring), x: 2);

        // Dropping a packed item and picking it up again does not make it new loot.
        campaign.Run!.Drop("stash2", Tile);
        TakeOk(campaign.Run, Item("stash2", Dagger), x: 1);
        var result = campaign.Leave(FloorExit.HOME, Tax)!;

        Assert.Equal(3, result.Kept.Count);
        Assert.Equal(4, campaign.Stash.Count);
        Assert.Equal(1.02, campaign.Heat, 9); // only the new ring, 120 GP less 15%
    }

    [Fact]
    public void PackedItems_AreLostWhenCaught_UnlessPocketed()
    {
        var campaign = GameWithStash(RoyalSword, Writ, Dagger);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5, [Pack("stash1", 0), Pack("stash2", 0, pocket: true)]);

        Assert.Equal("stash1", Assert.Single(campaign.GetCaught(Tax).Lost).InstanceId);
        Assert.Equal([Dagger, Writ], campaign.Stash.Select(item => item.DefId));
        Assert.Equal(0, campaign.Heat);
    }

    [Fact]
    public void ABadPack_StartsNoRun_AndKeepsTheStash()
    {
        var campaign = GameWithStash(RoyalSword, Dagger);
        PackedLoot[][] bad =
        [
            [Pack("stash1", 0), Pack("stash2", 0)],
            [Pack("stash1", 0), Pack("stash1", 2)],
            [Pack("stash1", 0), Pack("nothing", 1)],
            [Pack("stash1", 0, pocket: true)],
        ];

        Assert.All(bad, pack => Assert.Throws<ArgumentException>(
            () => campaign.StartRun(GoblinVariantId.SNEAK, 1, 5, pack)));
        Assert.Null(campaign.Run);
        Assert.Equal(2, campaign.Stash.Count);
    }

    [Fact]
    public void Heat_StopsAtTheTop()
    {
        var campaign = new Campaign(new CampaignState(0, 95, 0, 1, [], null), Catalog, Balance);
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), Item("a", Writ), pocket: true);

        Assert.Equal(5, campaign.Leave(FloorExit.HOME, Tax)!.HeatGained, 9);
        Assert.Equal(100, campaign.Heat);
    }

    [Fact]
    public void Hurt_CarriesBetweenFloors_HealsAtHome_AndZeroIsCaught()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var full = run.Hp;

        Assert.Null(campaign.Hurt(30, Tax));
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal(full - 30, run.Hp);
        run.Heal(10);
        Assert.Equal(full - 20, run.Hp);
        run.Heal(int.MaxValue);
        Assert.Equal(full, run.Hp);

        Assert.Equal(RunEnd.CAUGHT, campaign.Hurt(full + 1, Tax)!.End);
        Assert.Equal(full, campaign.StartRun(GoblinVariantId.SNEAK, 1, 6).Hp);
    }

    [Fact]
    public void AfterARun_NothingMoreCanHappenInIt()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Assert.Throws<InvalidOperationException>(() => campaign.StartRun(GoblinVariantId.SNEAK, 1, 6));
        TakeOk(run, Item("a", Dagger));
        campaign.Leave(FloorExit.HOME, Tax);

        Assert.Throws<InvalidOperationException>(() => Take(run, Item("b", Dagger), x: 1));
        Assert.Throws<InvalidOperationException>(() => run.Drop("a", Tile));
        Assert.Throws<InvalidOperationException>(() => campaign.Leave(FloorExit.HOME, Tax));
        Assert.Throws<InvalidOperationException>(() => campaign.GetCaught(Tax));
        Assert.Throws<InvalidOperationException>(() => campaign.Hurt(1, Tax));
        Assert.Single(campaign.Stash);
    }

    [Fact]
    public void Sell_TaxesTheTotalOnce_AndTakesTheItems()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", Dagger));
        TakeOk(run, Item("b", Dagger), x: 1);
        TakeOk(run, Item("c", Ring), x: 2);
        campaign.Leave(FloorExit.HOME, Tax);
        var heat = campaign.Heat;
        var ids = campaign.Stash.Select(item => item.InstanceId).ToArray();

        Assert.Throws<ArgumentException>(() => campaign.Sell([ids[0], "nothing"], Tax));
        Assert.Equal(3, campaign.Stash.Count);

        // 44 GP less 15% is 37.4. Naming an item twice does not sell it twice.
        Assert.Equal(37, campaign.Sell([ids[0], ids[1], ids[0]], Tax).NetGP);
        Assert.Equal(37, campaign.GoldGP);
        Assert.Equal(ids[2], Assert.Single(campaign.Stash).InstanceId);
        Assert.Equal(heat, campaign.Heat);
    }

    [Fact]
    public void StashIds_StayUnique_WhenRunsReuseIds()
    {
        var campaign = NewGame();
        for (var i = 0; i < 2; i++)
        {
            campaign = Reload(campaign);
            TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), Item("same", Dagger));
            campaign.Leave(FloorExit.HOME, Tax);
        }

        Assert.Equal(2, campaign.Stash.Select(item => item.InstanceId).Distinct().Count());
    }

    [Fact]
    public void TakenLoot_StaysTaken_AfterReloading_UntilTheNextFloor()
    {
        var campaign = NewGame();
        TakeOk(campaign.StartRun(GoblinVariantId.SNEAK, 1, 5), Item("a", Dagger));

        campaign = Reload(campaign);
        Assert.Equal(["a"], campaign.Run!.Taken);
        Assert.Throws<ArgumentException>(() => Take(campaign.Run, Item("a", Dagger), x: 1));

        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Empty(campaign.Run.Taken);
        Assert.Single(campaign.Run.Sack.Items);
    }

    [Fact]
    public void DroppedItem_WaitsOnItsTile_AsItWasDropped()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", DogTags, 2));
        TakeOk(run, Item("b", DogTags, 1), x: 1);
        run.Sack.Merge("b", "a");
        Assert.Equal(SackResult.OK, run.Drop("a", Tile));

        campaign = Reload(campaign);
        run = campaign.Run!;
        Assert.Equal((Tile, 3), (run.Dropped[0].Tile, run.Dropped[0].Item.StackUnits));

        // Asking for the stack as first generated still gives the one that was dropped.
        TakeOk(run, Item("a", DogTags, 2));
        Assert.Equal(3, run.Sack.Items[0].Instance.StackUnits);
        Assert.Empty(run.Dropped);
    }

    [Fact]
    public void TakingOntoAStack_LeavesTheRestOnTheFloor()
    {
        var run = NewGame().StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", DogTags, 4));

        Assert.Equal(SackResult.OK, run.TakeOnto(Item("b", DogTags, 3), Tile, "a"));
        Assert.Equal(5, run.Sack.Items[0].Instance.StackUnits);
        Assert.Equal((Tile, 2), (run.Dropped[0].Tile, run.Dropped[0].Item.StackUnits));
        Assert.Equal(SackResult.STACK_FULL, run.TakeOnto(Item("b", DogTags, 3), Tile, "a"));
        Assert.Single(run.Dropped);

        // The rest fits once there is room, and only the 2 that were left.
        run.Drop("a", Tile);
        TakeOk(run, Item("c", DogTags, 1));
        Assert.Equal(SackResult.OK, run.TakeOnto(Item("b", DogTags, 3), new GridPoint(0, 0), "c"));
        Assert.Equal(3, run.Sack.Items[0].Instance.StackUnits);
        Assert.Equal("a", Assert.Single(run.Dropped).Item.InstanceId);
    }

    [Fact]
    public void RefusedActions_ChangeNothing()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", Gauntlet));
        var changes = 0;
        campaign.Changed += () => changes++;

        Assert.Equal(SackResult.OVERLAP, Take(run, Item("b", Dagger)));
        Assert.Equal(SackResult.LOCKED, run.Drop("a", Tile));

        Assert.Equal(0, changes);
        Assert.Equal(["a"], run.Taken);
        Assert.Empty(run.Dropped);
    }

    [Fact]
    public void EveryChange_IsAnnounced()
    {
        var campaign = NewGame();
        var changes = 0;
        campaign.Changed += () => changes++;

        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        TakeOk(run, Item("a", DogTags));
        run.TakeOnto(Item("b", DogTags), Tile, "a");
        run.Drop("a", Tile);
        TakeOk(run, Item("a", DogTags));
        run.MarkSpotted();
        campaign.Hurt(5, Tax);
        run.Heal(5);
        campaign.Leave(FloorExit.DOWN, Tax);
        campaign.Leave(FloorExit.HOME, Tax);
        campaign.Sell(campaign.Stash.Select(item => item.InstanceId), Tax);

        Assert.Equal(11, changes);
    }

    [Fact]
    public void ASackWearsForTheWholeRun_AndLoadingDoesNotChangeTheRolls()
    {
        var rules = new SeamTearRules(Balance);
        var campaign = new Campaign(Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 5);
        var loaded = new Campaign(Catalog, Balance);
        loaded.StartRun(GoblinVariantId.SNEAK, 1, seed: 5);
        var tears = 0;
        for (var i = 0; i < 40; i++)
        {
            var outcome = campaign.Run!.CheckSeam(rules, 1.5, new GridPoint(1, 1)).Outcome;
            loaded = new Campaign(loaded.ToState(), Catalog, Balance);
            Assert.Equal(outcome, loaded.Run!.CheckSeam(rules, 1.5, new GridPoint(1, 1)).Outcome);
            tears += outcome.Torn ? 1 : 0;
            Assert.Equal(Math.Max(0, 1 - (0.2 * tears)), campaign.Run.SackDurability, 9);
        }

        Assert.InRange(tears, 10, 35);
        Assert.False(campaign.Run!.CheckSeam(rules, 1.35, new GridPoint(1, 1)).Outcome.Torn);

        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.True(campaign.Run.SackDurability < 1);
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Equal(1, campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 6).SackDurability);
    }

    [Fact]
    public void ATear_SpillsLooseItemsFromTheEdge_AndLoadingDoesNotChangeWhich()
    {
        var rules = new SeamTearRules(Balance);
        var tile = new GridPoint(7, 3);
        for (var seed = 1; seed <= 30; seed++)
        {
            // The Hoarder's sack is 7 x 6. Item 001 is 1 x 2, and the cursed gauntlet locks itself in.
            var campaign = new Campaign(Catalog, Balance);
            var run = campaign.StartRun(GoblinVariantId.HOARDER, 1, seed);
            Assert.Equal(SackResult.OK, run.Take(Item("middle", "001"), SackArea.MAIN, new GridPoint(3, 2), 0));
            Assert.Equal(SackResult.OK, run.Take(Item("stuck", "071"), SackArea.MAIN, new GridPoint(0, 5), 0));
            Assert.Equal(SackResult.OK, run.Take(
                Item("silk", "001") with { Wrap = ItemWrap.GOSSAMER_SILK }, SackArea.MAIN, new GridPoint(6, 0), 0));
            foreach (var x in new[] { 0, 1, 2 })
            {
                Assert.Equal(SackResult.OK, run.Take(Item($"edge{x}", "001"), SackArea.MAIN, new GridPoint(x, 0), 0));
            }

            var loaded = new Campaign(campaign.ToState(), Catalog, Balance).Run!;
            SeamTear tear;
            do
            {
                tear = run.CheckSeam(rules, 1.6, tile);
                var again = loaded.CheckSeam(rules, 1.6, tile);
                Assert.Equal(tear.Outcome, again.Outcome);
                Assert.Equal(tear.Spilled, again.Spilled);
                Assert.Equal(tear.Outcome.SpillCount, tear.Spilled.Count);
            }
            while (!tear.Outcome.Torn);

            Assert.InRange(tear.Spilled.Count, 1, 2);
            Assert.All(tear.Spilled, item => Assert.StartsWith("edge", item.InstanceId));
            Assert.Equal(tear.Spilled.Select(item => new DroppedItem(item, tile)), run.Dropped);
            Assert.Equal(6 - tear.Spilled.Count, run.Sack.Items.Count);

            // Once nothing loose is left at the edge, the rest stays in however often it tears.
            for (var i = 0; i < 40; i++)
            {
                run.CheckSeam(rules, 1.6, tile);
            }

            Assert.Equal(["middle", "silk", "stuck"], run.Sack.Items.Select(item => item.Instance.InstanceId).Order());
        }
    }

    [Fact]
    public void ARepairKit_IsUsedUp_AndNeverMakesTheSackBetterThanNew()
    {
        var campaign = new Campaign(Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 5);
        var state = campaign.ToState();
        campaign = new Campaign(state with { Run = state.Run! with { SackDurability = 0.4 } }, Catalog, Balance);
        var run = campaign.Run!;
        run.Take(Item("k1", "100"), SackArea.MAIN, new GridPoint(0, 0), 0);
        run.Take(Item("k2", "100"), SackArea.MAIN, new GridPoint(1, 0), 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => run.MendSack("k1", 0));

        run.MendSack("k1", 0.45);
        Assert.Equal(0.85, run.SackDurability, 9);
        run.MendSack("k2", 0.45);
        Assert.Equal(run.Perks.NewSack, run.SackDurability);
        Assert.Empty(run.Sack.Items);
        Assert.Throws<ArgumentException>(() => run.MendSack("k2", 0.45));
    }

    [Fact]
    public void SortingTheSack_IsSaved_ButARefusalIsNot()
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 5);
        run.Take(Item("dagger", Dagger), SackArea.MAIN, new GridPoint(0, 0), 0);
        run.Take(Item("coins", "041") with { StackUnits = 10 }, SackArea.MAIN, new GridPoint(3, 0), 0);
        run.Take(Item("more", "041") with { StackUnits = 5 }, SackArea.MAIN, new GridPoint(4, 0), 0);
        var saves = 0;
        campaign.Changed += () => saves++;

        Assert.Equal(SackResult.OUT_OF_BOUNDS, run.Rearrange("dagger", SackArea.MAIN, new GridPoint(9, 9), 0));
        Assert.Equal(SackResult.CANNOT_STACK, run.Merge("dagger", "coins"));
        Assert.Equal(0, saves);

        Assert.Equal(SackResult.OK, run.Rearrange("dagger", SackArea.MAIN, new GridPoint(1, 0), 0));
        Assert.Equal(SackResult.OK, run.Merge("more", "coins"));
        Assert.Equal(2, saves);
        Assert.Equal(new GridPoint(1, 0), run.Sack.Items[0].Placement.Origin);
        Assert.Equal(15, run.Sack.Items[1].Instance.StackUnits);
    }

    [Fact]
    public void FindPlace_PrefersThePocket_AndGivesUpWhenFull()
    {
        var sack = new Sack(Catalog.GoblinVariants[GoblinVariantId.SNEAK], Catalog.Items);
        Assert.Equal(SackArea.SECRET_POCKET, sack.FindPlace(Item("ring", "046"))!.Area);

        for (var i = 0; sack.FindPlace(Item($"d{i}", Dagger)) is { } place; i++)
        {
            Assert.Equal(SackResult.OK, sack.Place(Item($"d{i}", Dagger), place.Area, place.Origin, place.Rotation));
        }

        Assert.Equal(22, sack.Items.Count);
        Assert.Null(sack.FindPlace(Item("one more", Dagger)));
    }

    [Fact]
    public void OnlySharpItemsAtTheEdge_AddToTheTearChance()
    {
        // The Hoarder's sack is 7 x 6, and the pike-head (0.1) is 1 x 2.
        var sack = new Sack(Catalog.GoblinVariants[GoblinVariantId.HOARDER], Catalog.Items);
        sack.Place(Item("inside", "004"), SackArea.MAIN, new GridPoint(2, 2), 0);
        sack.Place(Item("blunt", Dagger), SackArea.MAIN, new GridPoint(0, 0), 0);
        Assert.Equal(0, sack.SharpPenalty);

        sack.Place(Item("bottom", "004"), SackArea.MAIN, new GridPoint(4, 4), 0);
        sack.Place(Item("right", "004"), SackArea.MAIN, new GridPoint(5, 2), 90);
        Assert.Equal(0.2, sack.SharpPenalty, 9);
    }

    [Fact]
    public void TheHeroes_AreSaved_UntilTheNextFloor()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        Assert.Null(run.FloorNow);
        var floor = Heroes();

        run.KeepFloor(floor);
        Assert.Same(floor, Reload(campaign).Run!.FloorNow);

        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Null(run.FloorNow);
    }

    [Fact]
    public void WhatHeroesTake_IsGone_AndWhatTheyDropLiesWhereTheyFell()
    {
        var campaign = NewGame();
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var ring = run.HeroTakes(Item("a", Ring));
        Assert.Throws<ArgumentException>(() => Take(run, ring));

        run.HeroDrops(ring, Tile);
        TakeOk(run, ring);
        Assert.Empty(run.Dropped);
    }

    [Fact]
    public void BrokenHeroes_AreRefused()
    {
        var campaign = NewGame();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var good = campaign.ToState();
        var floor = Heroes();
        var squad = floor.Squads[0];
        var spot = new WorldPoint(double.NaN, 0);
        _ = Load(floor);

        FloorState[] broken =
        [
            floor with { Squads = null! },
            floor with { Squads = [] },
            floor with { Squads = [null!] },
            floor with { Squads = [squad with { Level = 0 }] },
            floor with { Squads = [squad with { ProgressM = -1 }] },
            floor with { Squads = [squad with { ProgressM = double.PositiveInfinity }] },
            floor with { Squads = [squad with { Heroes = null! }] },
            floor with { Squads = [squad with { Heroes = [null!] }] },
            floor with { Squads = [squad with { Heroes = [.. squad.Heroes.Skip(1)] }] },
            floor with { Squads = [squad with { NextRoom = -1 }] },
            floor with { Squads = [squad with { Activity = (HeroState)99 }] },
            floor with { Seconds = double.NaN },
            floor with { Monsters = null! },
            floor with { Monsters = [null!] },
            floor with { Monsters = [new MonsterSnapshot((MonsterMood)9, default, false)] },
            floor with { Monsters = [new MonsterSnapshot(MonsterMood.ANGRY, spot, false)] },
            floor with { Traps = [spot] },
            Vanguard(hero => hero with { Carried = null! }),
            Vanguard(hero => hero with { Carried = [Item("a", "999")] }),
            Vanguard(hero => hero with { Health = -1 }),
            Vanguard(hero => hero with { Meter = 101 }),
            Vanguard(hero => hero with { Alert = HeroState.LOOT }),
            Vanguard(hero => hero with { Position = spot }),
            Vanguard(hero => hero with { LastKnown = spot }),
            Vanguard(hero => hero with { FacingDegrees = double.NaN }),
            Vanguard(hero => hero with { OnRoute = -1 }),
            Vanguard(hero => hero with { StaggeredSeconds = double.PositiveInfinity }),
            Vanguard(hero => hero with { BlindSeconds = -1 }),
            Vanguard(hero => hero with { StuckSeconds = double.NaN }),
            Vanguard(hero => hero with { BaitedSeconds = -1 }),
            Vanguard(hero => hero with { RageSeconds = double.NaN }),
            floor with { Monsters = [new MonsterSnapshot(MonsterMood.CALM, default, false) { StunSeconds = -1 }] },
            floor with { Dust = [new DustPatch(spot, 1)] },
            floor with { Dust = [new DustPatch(default, -1)] },
            floor with { Hazards = null! },
            floor with { Hazards = [null!] },
            floor with { Hazards = [new FloorHazard((HazardKind)99, default, 1)] },
            floor with { Hazards = [new FloorHazard(HazardKind.TAR, default, null)] },
            floor with { Hazards = [new FloorHazard(HazardKind.TAR, default, double.NaN)] },
            floor with { Hazards = [new FloorHazard(HazardKind.SMOKE, spot, 1)] },
            floor with { Hazards = [new FloorHazard(HazardKind.WIRE, default, null) { Caught = null! }] },
            floor with { Hazards = [new FloorHazard(HazardKind.WIRE, default, null) { Caught = [null!] }] },
            floor with { Marks = null! },
            floor with { Marks = [spot] },
            floor with { Hunted = new HuntedGoblin(spot, new Stamina(1, 0, false)) },
            floor with { Hunted = new HuntedGoblin(default, null!) },
            floor with { Hunted = new HuntedGoblin(default, new Stamina(-1, 0, false)) },
        ];
        Assert.All(broken, state => Assert.Throws<DataValidationException>(() => Load(state)));

        Campaign Load(FloorState state) => new(good with { Run = good.Run! with { FloorNow = state } }, Catalog, Balance);

        FloorState Vanguard(Func<HeroSnapshot, HeroSnapshot> change) =>
            floor with { Squads = [squad with { Heroes = [change(squad.Heroes[0]), .. squad.Heroes.Skip(1)] }] };
    }

    private static FloorState Heroes() => new(
        [
            new SquadSnapshot(1, 12, [.. Enum.GetValues<HeroClassId>().Select(id =>
                new HeroSnapshot(id, 50, new WorldPoint(1, 2), 90, 70) { LastKnown = new WorldPoint(3, 4) })]),
        ],
        new HuntedGoblin(new WorldPoint(5, 6), new Stamina(40, 0, true)));

    [Fact]
    public void BrokenSaves_AreRefused()
    {
        var item = Item("a", Dagger) with { Placement = new Placement(new GridPoint(0, 0), 0, false) };
        var run = new RunState(5, 60, 1, GoblinVariantId.SNEAK, 10, false, [new CarriedItem(item, false)], [], ["a"], []);
        var good = new CampaignState(10, 5, 0, 1, [Item("s", Dagger)], run);
        Assert.NotNull(new Campaign(good, Catalog, Balance).Run);

        CampaignState[] broken =
        [
            good with { GoldGP = -1 },
            good with { Heat = 101 },
            good with { Heat = double.NaN },
            good with { FinishedThemes = 5 },
            good with { NextItemNumber = 0 },
            good with { Stash = null! },
            good with { Stash = [null!] },
            good with { Stash = [Item("s", "999")] },
            good with { Stash = [Item("s", Dagger), Item("s", Dagger)] },
            good with { Stash = [Item("s", Dagger, 2)] },
            good with { Stash = [Item("s", Dagger) with { Used = -1 }] },
            good with { Unlocked = null! },
            good with { Unlocked = [(GoblinVariantId)99] },
            good with { Unlocked = [GoblinVariantId.PRY_RAT, GoblinVariantId.PRY_RAT] },
            good with { TunnelsCrawled = -1 },
            good with { Run = run with { Crawled = null! } },
            good with { Run = run with { Crawled = [-1] } },
            good with { Run = run with { Crawled = [2, 2] } },
            good with { Run = run with { StartHeat = -1 } },
            good with { Run = run with { Floor = 0 } },
            good with { Run = run with { Floor = 4 } },
            good with { Run = run with { Hp = 0 } },
            good with { Run = run with { Hp = 100_000 } },
            good with { Run = run with { Goblin = (GoblinVariantId)99 } },
            good with { Run = run with { Taken = null! } },
            good with { Run = run with { Packed = null! } },
            good with { Run = run with { SackDurability = -0.1 } },
            good with { Run = run with { SackDurability = double.NaN } },
            good with { Run = run with { TearChecks = -1 } },
            good with { Run = run with { Restocks = -1 } },
            good with { Run = run with { PoisonSeconds = -1 } },
            good with { Run = run with { PoisonSeconds = double.NaN } },
            good with { Run = run with { Dropped = [null!] } },
            good with { Run = run with { Carried = null! } },
            good with { Run = run with { Carried = [new CarriedItem(Item("a", Dagger), false)] } },
            good with { Run = run with { Carried = [new CarriedItem(item, false), new CarriedItem(item with { InstanceId = "b" }, false)] } },
        ];
        Assert.All(broken, state => Assert.Throws<DataValidationException>(() => new Campaign(state, Catalog, Balance)));
    }
}
