using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Cogs and what they build. How upgrades change a raid is tested in LGS.StashRaid.Tests.</summary>
public sealed class BurrowTests
{
    private const string Crossbow = "005"; // 2 Cogs
    private const string HeartSpring = "052"; // 10 Cogs
    private const string SunMace = "006";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly RaidRules Rules = new(Balance);
    private static readonly RaidSetup Bare = new(GoblinVariantId.SNEAK);

    private static Campaign Load(CampaignState state) => new(state, Catalog, Balance);

    private static Campaign Home(int cogs, int level = 0, params string[] shelves) => Load(
        new CampaignState(0, 0, 0, 1000, [.. shelves.Select((id, i) => new ItemInstance($"i{i}", id))], null)
        {
            Cogs = cogs, BurrowLevel = level,
        });

    [Fact]
    public void Clockwork_GivesTheseCogs_AndNothingElseDoes() => Assert.Equal(
        ["005 2", "015 6", "030 4", "045 3", "052 10", "055 8", "097 3"],
        Catalog.Items.Values.Where(item => item.Cogs > 0).Select(item => $"{item.Id} {item.Cogs}").Order());

    [Fact]
    public void BreakingDown_TurnsClockworkIntoCogs_InAnyCondition()
    {
        var campaign = Load(new CampaignState(
            0, 0, 0, 1000,
            [
                new ItemInstance("a", HeartSpring) { Condition = ConditionTier.SHATTERED },
                new ItemInstance("b", Crossbow),
                new ItemInstance("c", SunMace),
            ],
            null));
        var saves = 0;
        campaign.Changed += () => saves++;

        Assert.Equal(12, campaign.BreakDown(["a", "b", "a"]));
        Assert.Equal((12, 1), (campaign.Cogs, saves));
        Assert.Equal("c", Assert.Single(campaign.Stash).InstanceId);
        Assert.Equal(12, Load(campaign.ToState()).Cogs);
    }

    [Fact]
    public void BreakingDown_RefusesEverythingElse_AndThenChangesNothing()
    {
        var campaign = Home(0, 0, HeartSpring, SunMace);
        Assert.Throws<ArgumentException>(() => campaign.BreakDown(["i0", "i1"]));
        Assert.Throws<ArgumentException>(() => campaign.BreakDown(["i0", "nothing"]));
        Assert.Equal((0, 2), (campaign.Cogs, campaign.Stash.Count));

        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        Assert.Throws<InvalidOperationException>(() => campaign.BreakDown(["i0"]));
        Assert.Throws<InvalidOperationException>(() => campaign.BuyUpgrade());
    }

    [Fact]
    public void Upgrades_AreBuiltInOrder_AndPaidInCogs()
    {
        var campaign = Home(15 + 30 + 50 + 74);
        (BurrowUpgrade, int)[] order =
        [
            (BurrowUpgrade.OILED_ROPES, 15), (BurrowUpgrade.BIGGER_LOCKBOX, 30), (BurrowUpgrade.SECOND_CHUTE_TRAP, 50),
        ];
        foreach (var (upgrade, price) in order)
        {
            var before = campaign.Cogs;
            Assert.Equal(upgrade, campaign.NextUpgrade);
            Assert.Equal(price, campaign.PriceOf(upgrade));
            Assert.Equal(UpgradePurchase.OK, campaign.BuyUpgrade());
            Assert.Equal((before - price, (int)upgrade), (campaign.Cogs, campaign.BurrowLevel));
        }

        Assert.Equal(75, campaign.PriceOf(BurrowUpgrade.MEANER_TRAPS));
        Assert.Equal(UpgradePurchase.NOT_ENOUGH_COGS, campaign.BuyUpgrade());
        Assert.Equal((74, 3), (campaign.Cogs, campaign.BurrowLevel));

        campaign = Load(campaign.ToState() with { Cogs = 80 });
        Assert.Equal(UpgradePurchase.OK, campaign.BuyUpgrade());
        Assert.Null(campaign.NextUpgrade);
        Assert.Equal(UpgradePurchase.ALL_BUILT, campaign.BuyUpgrade());
        Assert.Equal((5, 4), (campaign.Cogs, campaign.BurrowLevel));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.PriceOf(0));
    }

    [Fact]
    public void ASave_WithImpossibleCogsOrLevel_IsRefused()
    {
        Assert.Throws<DataValidationException>(() => Home(-1));
        Assert.Throws<DataValidationException>(() => Home(0, -1));
        Assert.Throws<DataValidationException>(() => Home(0, 5));
    }

    [Fact]
    public void LooseCogs_AreSafeAtOnce_AndTakenOnlyOnce()
    {
        var campaign = Home(1);
        Assert.Throws<InvalidOperationException>(() => campaign.FindCogs("pile", 3));
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        Assert.True(campaign.FindCogs("pile", 3));
        Assert.False(campaign.FindCogs("pile", 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.FindCogs("other", 0));

        campaign = Load(campaign.ToState());
        Assert.False(campaign.FindCogs("pile", 3));
        campaign.GetCaught(new TaxStatus());
        Assert.Equal(4, campaign.Cogs);
    }

    [Fact]
    public void Upgrades_ChangeTheRulesOfARaid_FromTheirLevelOn()
    {
        Assert.Equal([5, 3, 3, 3, 3], Levels(Rules.SetSeconds));
        Assert.Equal([6, 6, 12, 12, 12], Levels(level => Rules.LockboxSquares(level)));
        Assert.Equal([3, 3, 3, 4, 4], Levels(level => Enumerable.Range(0, 4).Count(place => RaidRules.IsBuilt(place, level))));
        Assert.Equal(
            [32, 32, 32, 32, 40],
            Levels(level => Rules.TrapMorale(RaidTrapKind.CRISPY_BOOTLEG, 1, 4, 0, null, level)));

        static double[] Levels(Func<int, double> rule) => [.. Enumerable.Range(0, 5).Select(level => Math.Round(rule(level), 6))];
    }

    [Fact]
    public void TheSecondChuteTrap_HasToBeBuiltFirst()
    {
        var setup = Bare with { Traps = [new TrapOrder(3, RaidTrapKind.CRISPY_BOOTLEG, WithGold: true)] };
        var campaign = Load(new CampaignState(100, 100, 0, 1000, [], null) { BurrowLevel = 2 });
        Assert.Equal([TrapResult.NOT_BUILT], campaign.Forecast(setup).Traps);
        Assert.Throws<ArgumentException>(() => campaign.StartRaid(setup, 1));

        campaign = Load(campaign.ToState() with { BurrowLevel = 3 });
        campaign.StartRaid(setup, 1);
        Assert.Equal(RaidTrapKind.CRISPY_BOOTLEG, campaign.Raid!.Fight.Traps[3]?.Kind);
        Assert.Throws<InvalidOperationException>(() => campaign.BuyUpgrade());

        // A save cannot hold a trap where there is no place for one.
        Load(campaign.ToState());
        Assert.Throws<DataValidationException>(() => Load(campaign.ToState() with { BurrowLevel = 2 }));
    }

    [Fact]
    public void TheBiggerLockbox_HoldsTwiceAsMuch()
    {
        var setup = Bare with { LockedGold = 1800 };
        var state = new CampaignState(1801, 100, 0, 1000, [], null) { BurrowLevel = 1 };
        Assert.Throws<ArgumentException>(() => Load(state).Forecast(setup));
        Assert.Equal(1, Load(state with { BurrowLevel = 2 }).Forecast(setup).GoldGP);
    }

    [Fact]
    public void AForecast_SaysWhatASetupComesTo_AndChangesNothing()
    {
        var campaign = Load(new CampaignState(
            100, 100, 0, 1000,
            [new ItemInstance("a", SunMace), new ItemInstance("b", SunMace), new ItemInstance("c", SunMace), new ItemInstance("d", "079")],
            null));
        var forecast = campaign.Forecast(Bare with
        {
            Bait = [new BaitSpot("a", new GridPoint(24, 8))],
            Locked = ["b"],
            LockedGold = 20,
            Traps =
            [
                new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG),
                new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true),
                new TrapOrder(2, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true),
                new TrapOrder(2, RaidTrapKind.MIMIC_ROULETTE),
            ],
        });

        // Two maces of 95 GP, and the gold that the lockbox and two traps leave over.
        Assert.Equal((190, 95, 0), (forecast.WorthGP, forecast.BaitGP, forecast.GoldGP));
        Assert.Equal((15, 30), forecast.WantsGP);
        Assert.Equal([TrapResult.OK, TrapResult.OK, TrapResult.OK, TrapResult.PLACE_TAKEN], forecast.Traps);
        Assert.Equal((100, 4), (campaign.GoldGP, campaign.Stash.Count));
        Assert.True(campaign.RaidIsDue);
    }

    [Fact]
    public void APracticeRaid_ChangesNothingInTheRealGame()
    {
        var campaign = Load(new CampaignState(50, 20, 0, 1000, [new ItemInstance("a", SunMace)], null) { Cogs = 7 });
        var before = campaign.ToState();
        campaign.Changed += () => Assert.Fail("Practice was saved.");

        var practice = campaign.ForPractice(raidLevel: 3, burrowLevel: 4, [new ItemInstance("loan", SunMace)], loanGP: 400);
        Assert.True(practice.RaidIsDue);
        Assert.Equal((3, 4, 450, 2), (practice.RaidLevel, practice.BurrowLevel, practice.GoldGP, practice.Stash.Count));
        var raid = practice.StartRaid(Bare, 1);
        Assert.Equal(3, raid.Level);
        raid.Keep(raid.Fight, new FloorState(
            [new SquadSnapshot(3, 0, [new HeroSnapshot(HeroClassId.ROGUE, 0, default, 0, 0)])], null));
        practice.FinishRaid();
        Assert.Equal(1, practice.RaidsSurvived);

        var after = campaign.ToState();
        Assert.Equal((before.GoldGP, before.Heat, 0, 1, 7), (after.GoldGP, after.Heat, after.RaidsSurvived, after.RaidLevel, after.Cogs));
        Assert.Equal(before.Stash, after.Stash);
        Assert.Single(campaign.ForPractice(1, 0).Stash);

        campaign = Load(before);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        Assert.Throws<InvalidOperationException>(() => campaign.ForPractice(1, 0));
    }
}
