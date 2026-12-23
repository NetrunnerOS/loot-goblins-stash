using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>What food, wraps and Holy Water do to a goblin and its sack. Throwing is tested with the goblins.</summary>
public sealed class SupplyTests
{
    private const string Dagger = "002"; // clink 1
    private const string Pouch = "041"; // up to 150 gold
    private const string Bomb = SupplyIds.SmokeBomb; // no clink
    private const string Idol = "063";
    private const string Gauntlet = "071";
    private const string Hourglass = "068";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly FoodRules Food = new(Balance);
    private static readonly TaxStatus Tax = new();

    [Fact]
    public void ADraught_Heals25Over4Seconds_AndMoreOfThemAddUp()
    {
        var (campaign, run) = Start(SupplyIds.HealingDraught, SupplyIds.HealingDraught, SupplyIds.HealingDraught);
        Assert.False(run.CanConsume("c0"));
        Assert.Throws<InvalidOperationException>(() => run.Consume("c0", Food));

        campaign.Hurt(40, Tax);
        run.Consume("c0", Food);
        Assert.Equal(60, run.Hp);
        Step(run, 2);
        Assert.InRange(run.Hp, 72, 73);
        run.Consume("c1", Food);

        // 85 and 25 more would be too much, so the last one can wait.
        Step(run, 3);
        Assert.Equal(100 - 40 + 31, run.Hp);
        Assert.False(run.CanConsume("missing"));
        Step(run, 3);
        Assert.Equal(100, run.Hp);
        Assert.Equal(0, run.Food.HealthLeft);
        Assert.Equal(["c2"], run.Sack.Items.Select(item => item.Instance.InstanceId));
    }

    [Fact]
    public void ADraught_IsNotWasted_WhileTheLastOneStillHealsEnough()
    {
        var (campaign, run) = Start(SupplyIds.HealingDraught, SupplyIds.RatJerky);
        campaign.Hurt(20, Tax);
        run.Consume("c0", Food);

        Assert.False(run.CanConsume("c1"));
        Step(run, 1);
        campaign.Hurt(20, Tax);
        Assert.True(run.CanConsume("c1"));
    }

    [Theory]
    [InlineData(50, 60)]
    [InlineData(5, 100)]
    public void Jerky_Heals10AtOnce_ButNeverTooMuch(int hurt, int health)
    {
        var (campaign, run) = Start(SupplyIds.RatJerky);
        campaign.Hurt(hurt, Tax);
        run.Consume("c0", Food);

        Assert.Equal(health, run.Hp);
        Assert.Equal(new FoodEffects(), run.Food);
    }

    [Fact]
    public void ATonic_Gives50StaminaOver8Seconds_AndMoreOfThemAddUp()
    {
        var (_, run) = Start(SupplyIds.StaminaTonic, SupplyIds.StaminaTonic);
        run.Consume("c0", Food);
        Assert.Equal(6.25, run.StepFood(1, Food), 6);
        run.Consume("c1", Food);

        Assert.Equal(93.75, Enumerable.Range(0, 200).Sum(_ => run.StepFood(0.1, Food)), 6);
        Assert.Equal(new FoodEffects(), run.Food);
    }

    [Fact]
    public void WhatLastsForSomeTime_StartsOver()
    {
        var (_, run) = Start(SupplyIds.ElixirOfHaste, SupplyIds.ElixirOfHaste, SupplyIds.CaveShroom, SupplyIds.LiquidShadow);
        run.Consume("c0", Food);
        run.StepFood(2, Food);
        Assert.Equal(10, run.Food.HasteSeconds);
        foreach (var id in new[] { "c1", "c2", "c3" })
        {
            run.Consume(id, Food);
        }

        Assert.Equal(new FoodEffects { HasteSeconds = 12, ShroomSeconds = 45, ShadowSeconds = 7 }, run.Food);
        run.StepFood(100, Food);
        Assert.Equal(new FoodEffects(), run.Food);
    }

    [Fact]
    public void WhatItAte_GoesOnAfterAFloorAndALoad()
    {
        var (campaign, run) = Start(SupplyIds.CaveShroom);
        run.Consume("c0", Food);
        run.StepFood(5, Food);
        campaign.Leave(FloorExit.DOWN, Tax);

        var json = JsonSerializer.Serialize(campaign.ToState(), LgsJson.Options);
        var loaded = new Campaign(JsonSerializer.Deserialize<CampaignState>(json, LgsJson.Options)!, Catalog, Balance);
        Assert.Equal(40, loaded.Run!.Food.ShroomSeconds);
    }

    [Fact]
    public void OnlyFood_CanBeEaten()
    {
        var (_, run) = Start(Dagger, SupplyIds.SmokeBomb, SupplyIds.AntivenomMoss);
        Assert.All(run.Sack.Items, item => Assert.False(run.CanConsume(item.Instance.InstanceId)));
        run.Poison(3);
        Assert.True(run.CanConsume("c2"));
    }

    [Fact]
    public void Wax_SilencesAnItemUntilItComesHome()
    {
        var (campaign, run) = Start(SupplyIds.MuffleWax, SupplyIds.MuffleWax, Dagger, Bomb);
        Assert.False(run.Wrap("c0", "c3"));
        Assert.False(run.Wrap("c0", "c0"));
        Assert.False(run.Wrap("c0", "missing"));
        Assert.False(run.Wrap("c2", "c0"));

        Assert.True(run.Wrap("c0", "c2"));
        Assert.Equal(ItemWrap.MUFFLE_WAX, Get(run, "c2").Instance.Wrap);
        Assert.False(run.Wrap("c1", "c2"));
        Assert.Equal(["c1", "c2", "c3"], run.Sack.Items.Select(item => item.Instance.InstanceId));

        campaign.Leave(FloorExit.HOME, Tax);
        Assert.All(campaign.Stash, item => Assert.Null(item.Wrap));
    }

    [Fact]
    public void Silk_GoesOverWax_ButNotTheOtherWayAround()
    {
        var (_, run) = Start(SupplyIds.MuffleWax, SupplyIds.SilkWrap, SupplyIds.SilkWrap, SupplyIds.MuffleWax, Bomb);
        Assert.False(run.Wrap("c0", "c4"));
        Assert.True(run.Wrap("c1", "c4"));
        Assert.Equal(ItemWrap.GOSSAMER_SILK, Get(run, "c4").Instance.Wrap);
        Assert.False(run.CanWrap("c2", "c4"));
        Assert.False(run.CanWrap("c3", "c4"));
        Assert.DoesNotContain(run.Sack.CanSpill, item => item.Instance.InstanceId == "c4");
    }

    [Fact]
    public void AWrappedStack_StillTakesLooseUnits()
    {
        var (_, run) = Start(SupplyIds.SilkWrap, Pouch);
        Assert.True(run.Wrap("c0", "c1"));
        Assert.Equal(SackResult.OK, run.TakeOnto(new ItemInstance("more", Pouch), new GridPoint(0, 0), "c1"));

        Assert.Equal((2, ItemWrap.GOSSAMER_SILK), (Get(run, "c1").Instance.StackUnits, Get(run, "c1").Instance.Wrap));
    }

    [Fact]
    public void HolyWater_PutsACurseToSleepFor60Seconds()
    {
        var (_, run) = Start(SupplyIds.HolyWater, SupplyIds.HolyWater, Hourglass, Dagger);
        Assert.False(run.CalmCurse("c0", "c3", 60));
        Assert.False(run.CalmCurse("c3", "c2", 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.CalmCurse("c0", "c2", 0));
        Assert.Empty(run.StepCurses(59));

        Assert.True(run.CalmCurse("c0", "c2", 60));
        Assert.False(CurseRules.IsActive(Get(run, "c2").Def, Get(run, "c2").Instance));
        Assert.True(CurseRules.IsCursed(Get(run, "c2").Def, Get(run, "c2").Instance));
        Assert.Empty(run.StepCurses(50));

        // More water starts the time over, and the hourglass goes on where it was.
        Assert.True(run.CalmCurse("c1", "c2", 60));
        for (var i = 0; i < 59; i++)
        {
            Assert.Empty(run.StepCurses(1));
        }

        Assert.Single(run.StepCurses(1));
    }

    [Fact]
    public void ASleepingCurse_LetsGoOfTheGauntlet_AndGripsItAgain()
    {
        var (_, run) = Start(SupplyIds.HolyWater, Gauntlet);
        Assert.True(Get(run, "c1").Placement.Locked);
        Assert.Equal(SackResult.LOCKED, run.Rearrange("c1", SackArea.MAIN, new GridPoint(2, 2), 0));

        Assert.True(run.CalmCurse("c0", "c1", 60));
        Assert.Equal(SackResult.OK, run.Rearrange("c1", SackArea.MAIN, new GridPoint(2, 2), 0));
        run.StepCurses(60);

        Assert.True(Get(run, "c1").Placement.Locked);
        Assert.Equal(new GridPoint(2, 2), Get(run, "c1").Placement.Origin);
    }

    [Fact]
    public void ASleepingCurse_StillCountsAsACurseForBuyers()
    {
        var (_, run) = Start(SupplyIds.HolyWater, Idol);
        var before = Value();
        var heavy = run.Sack.CarriedKg;
        run.StepCurses(120);
        Assert.True(run.Sack.CarriedKg > heavy);

        Assert.True(run.CalmCurse("c0", "c1", 60));
        Assert.Equal(before, Value());
        Assert.True(run.Sack.CarriedKg < heavy);

        double Value() => new ValuationRules(Balance).GrossGP(new LootItem(Get(run, "c1").Def, Get(run, "c1").Instance));
    }

    [Fact]
    public void Use_TakesOneUnit()
    {
        var (_, run) = Start(SupplyIds.SmokeBomb);
        run.Use("c0");
        Assert.Empty(run.Sack.Items);
        Assert.Throws<ArgumentException>(() => run.Use("c0"));
    }

    [Fact]
    public void BrokenEffects_AreRefused()
    {
        var (campaign, _) = Start(Dagger);
        var good = campaign.ToState();
        Assert.NotNull(Load(good.Run!).Run);

        Assert.All(
            new[]
            {
                good.Run! with { Food = null! },
                good.Run with { Food = new FoodEffects { HealthLeft = -1 } },
                good.Run with { Food = new FoodEffects { StaminaLeft = double.NaN } },
                good.Run with { Food = new FoodEffects { ShadowSeconds = double.PositiveInfinity } },
                good.Run with { Carried = [good.Run.Carried[0] with { Item = good.Run.Carried[0].Item with { CurseState = new CurseState(true, []) { AsleepSeconds = -1 } } }] },
            },
            run => Assert.Throws<DataValidationException>(() => Load(run)));

        Campaign Load(RunState run) => new(good with { Run = run }, Catalog, Balance);
    }

    private static void Step(Run run, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 10); i++)
        {
            run.StepFood(0.1, Food);
        }
    }

    private static SackItem Get(Run run, string id) => run.Sack.Items.Single(item => item.Instance.InstanceId == id);

    /// <summary>A Sneak with 100 health and some things in the first places where they fit.</summary>
    private static (Campaign Campaign, Run Run) Start(params string[] carried)
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, seed: 1);
        for (var i = 0; i < carried.Length; i++)
        {
            var item = new ItemInstance($"c{i}", carried[i]);
            var place = run.Sack.FindPlace(item)!;
            Assert.Equal(SackResult.OK, run.Take(item, place.Area, place.Origin, place.Rotation));
        }

        return (campaign, run);
    }
}
