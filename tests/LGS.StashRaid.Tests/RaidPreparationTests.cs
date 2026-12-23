using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.StashRaid.Tests;

public class RaidPreparationTests
{
    private const string Grease = SupplyIds.BatGrease;

    private static RaidPreparation For(Campaign campaign, RaidPreparation? like = null) =>
        new(campaign, Samples.Catalog, Samples.Balance, GoblinVariantId.SNEAK, like);

    [Fact]
    public void AnUntouchedPlanCanStartAtOnce()
    {
        var campaign = Samples.Due();

        var plan = For(campaign);

        Assert.Equal(0, plan.Forecast.BaitGP);
        campaign.StartRaid(plan.Setup, 1);
        Assert.NotNull(campaign.Raid);
    }

    [Fact]
    public void AnItemHasOneUseAtATime()
    {
        var campaign = Samples.Due();
        var plan = For(campaign);

        Assert.True(plan.Put("s0", StashUse.BAIT));
        Assert.True(plan.Put("s0", StashUse.SACK));

        Assert.Equal(StashUse.SACK, plan.UseOf("s0"));
        Assert.Empty(plan.Setup.Bait);
        Assert.Equal("s0", Assert.Single(plan.Setup.Pack).InstanceId);
        campaign.StartRaid(plan.Setup, 1);
    }

    [Fact]
    public void TheMostValuableBaitLiesOnTheBestSpot()
    {
        var plan = For(Samples.Due(extra: "055")); // a compass

        plan.Put("s0", StashUse.BAIT);
        plan.Put("x0", StashUse.BAIT);

        Assert.Equal(["x0", "s0"], plan.Setup.Bait.Select(bait => bait.InstanceId));
        Assert.InRange(plan.Forecast.BaitGP, 2 * 95, 5000);
    }

    [Fact]
    public void AFullLockboxTakesNothingMore()
    {
        var plan = For(Samples.Due(gold: 2000));

        Assert.True(plan.LockGold(900));
        Assert.Equal(plan.LockboxSquares, plan.SquaresUsed);

        Assert.False(plan.Put("s0", StashUse.LOCKBOX));
        Assert.False(plan.LockGold(1050));
        Assert.Equal((StashUse.SHELF, 900), (plan.UseOf("s0"), plan.LockedGold));
    }

    [Fact]
    public void OnlyTheGoldThatIsThereCanBeLocked()
    {
        var plan = For(Samples.Due(gold: 100));

        Assert.True(plan.LockGold(150));
        Assert.Equal((100, 1), (plan.LockedGold, plan.SquaresUsed));
        Assert.True(plan.LockGold(-50));
        Assert.Equal(0, plan.LockedGold);
    }

    [Fact]
    public void AFullSackTakesNothingMore()
    {
        var plan = For(Samples.Due());

        var packed = Enumerable.Range(0, 20).TakeWhile(i => plan.Put($"s{i}", StashUse.SACK)).Count();

        Assert.InRange(packed, 1, 19);
        Assert.Equal(StashUse.SHELF, plan.UseOf($"s{packed}"));
        Assert.Equal(packed, plan.Setup.Pack.Count);
    }

    [Fact]
    public void ATrapGoesFromItsPartToGoldToNothing()
    {
        var plan = For(Samples.Due(gold: 100, extra: Grease));

        Assert.Equal(TrapResult.OK, plan.Switch(0, RaidTrapKind.CRISPY_BOOTLEG));
        Assert.Equal(new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG), plan.TrapAt(0));
        Assert.Equal(TrapResult.OK, plan.Switch(0, RaidTrapKind.CRISPY_BOOTLEG));
        Assert.Equal(new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, WithGold: true), plan.TrapAt(0));
        Assert.Equal(TrapResult.OK, plan.Switch(0, RaidTrapKind.CRISPY_BOOTLEG));
        Assert.Null(plan.TrapAt(0));
    }

    [Fact]
    public void WithoutItsPartATrapIsPaidWithGold()
    {
        var plan = For(Samples.Due(gold: 40));

        Assert.Equal(TrapResult.OK, plan.Switch(0, RaidTrapKind.OOZE_GRATE));

        Assert.True(plan.TrapAt(0)!.WithGold);
        Assert.Equal(0, plan.Forecast.GoldGP);
        Assert.Equal(TrapResult.NOT_ENOUGH_GOLD, plan.Switch(1, RaidTrapKind.ROOK_NEST_CHANDELIER));
        Assert.Null(plan.TrapAt(1));
    }

    [Fact]
    public void AnotherTrapTakesThePlace()
    {
        var plan = For(Samples.Due(gold: 40, extra: Grease));
        plan.Switch(0, RaidTrapKind.OOZE_GRATE);

        // The gold of the first trap is free again for the second.
        Assert.Equal(TrapResult.OK, plan.Switch(0, RaidTrapKind.RUST_AND_RUIN));

        Assert.Equal(new TrapOrder(0, RaidTrapKind.RUST_AND_RUIN, WithGold: true), Assert.Single(plan.Setup.Traps));
    }

    [Fact]
    public void ANewTrapNeverTakesThePartOfAnother()
    {
        var plan = For(Samples.Built(3, gold: 40, extra: Grease));
        plan.Switch(3, RaidTrapKind.CRISPY_BOOTLEG);

        plan.Switch(0, RaidTrapKind.CRISPY_BOOTLEG);

        Assert.False(plan.TrapAt(3)!.WithGold);
        Assert.True(plan.TrapAt(0)!.WithGold);
    }

    [Fact]
    public void ATrapGoesWhenItCanNoLongerBePaid()
    {
        var plan = For(Samples.Due(gold: 40, extra: Grease));
        plan.Switch(0, RaidTrapKind.CRISPY_BOOTLEG);
        plan.Switch(1, RaidTrapKind.ROOK_NEST_CHANDELIER);

        plan.Put("x0", StashUse.SACK);
        Assert.Equal([RaidTrapKind.CRISPY_BOOTLEG], plan.JustDropped);

        plan.LockGold(40);
        Assert.Equal([RaidTrapKind.ROOK_NEST_CHANDELIER], plan.JustDropped);
        Assert.Empty(plan.Setup.Traps);

        plan.LockGold(0);
        Assert.Empty(plan.JustDropped);
    }

    [Fact]
    public void AFoolsJackpotGoesWithItsBait()
    {
        var plan = For(Samples.Due());
        Assert.Equal(TrapResult.NO_BAIT, plan.Switch(1, RaidTrapKind.FOOLS_JACKPOT));
        plan.Put("s0", StashUse.BAIT);
        Assert.Equal(TrapResult.OK, plan.Switch(1, RaidTrapKind.FOOLS_JACKPOT));

        plan.Put("s0", StashUse.SHELF);

        Assert.Equal([RaidTrapKind.FOOLS_JACKPOT], plan.JustDropped);
    }

    [Fact]
    public void AGoblinWithASmallerSackLeavesThePackOnTheShelves()
    {
        var campaign = Samples.Due();
        var plan = new RaidPreparation(campaign, Samples.Catalog, Samples.Balance, GoblinVariantId.HOARDER);
        var packed = Enumerable.Range(0, 20).TakeWhile(i => plan.Put($"s{i}", StashUse.SACK)).Count();

        Assert.True(plan.Choose(GoblinVariantId.HOARDER));
        Assert.Equal(packed, plan.Setup.Pack.Count);
        Assert.False(plan.Choose(GoblinVariantId.PRY_RAT));

        Assert.Empty(plan.Setup.Pack);
        campaign.StartRaid(plan.Setup, 1);
        Assert.Equal(GoblinVariantId.PRY_RAT, campaign.Raid!.Defender.Goblin);
    }

    [Fact]
    public void APlanCanBeUsedAgainOnAnotherCopy()
    {
        var campaign = Samples.Built(3, gold: 500, extra: Grease);
        var plan = For(campaign);
        plan.Put("s0", StashUse.BAIT);
        plan.Put("s1", StashUse.LOCKBOX);
        plan.LockGold(150);
        plan.Switch(3, RaidTrapKind.CRISPY_BOOTLEG);
        plan.Switch(1, RaidTrapKind.FOOLS_JACKPOT);

        var again = For(campaign.ForPractice(2, 3), plan);
        Assert.Equivalent(plan.Setup, again.Setup, strict: true);

        // Without the upgrades there is no fourth place.
        var smaller = For(campaign.ForPractice(2, 0), plan);
        Assert.Equal([1], smaller.Setup.Traps.Select(trap => trap.Place));
    }

    [Fact]
    public void OnlyStashItemsHaveAUse() =>
        Assert.Throws<ArgumentException>(() => For(Samples.Due()).Put("nothing", StashUse.BAIT));
}
