using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.StashRaid.Tests;

public sealed class RaidPlayTests
{
    private const string GoldTeeth = TreasureIds.GoldTeeth;

    private static readonly RaidSetup Bare = new(GoblinVariantId.SNEAK);

    [Fact]
    public void WithEnoughBait_TheyTakeItAndLeave()
    {
        var campaign = Samples.Due();
        var raid = Samples.Raid(campaign, Bare with { Bait = Samples.Swords(5) });
        var wants = campaign.Raid!.WantsGP;
        var result = raid.Finish();

        Assert.Equal(RaidOutcome.SUCCESSFUL_CON, result.Outcome);
        Assert.False(raid.Raiders.DoorBroken);
        Assert.InRange(result.LostBait.Count * 95, wants, wants + (4 * 95));
        AssertAddsUp(campaign, result);
        Assert.Equal(15, campaign.Heat);
    }

    [Fact]
    public void WithTooLittleBait_TheyBreakIntoTheHoardAsWell()
    {
        var campaign = Samples.Due();
        var raid = Samples.Raid(campaign, Bare with { Bait = Samples.Swords(1) });
        Assert.True(raid.WaitUntil(() => raid.Raiders.ChestsOpened));
        Assert.Equal(HeroState.LOOT, raid.Raiders.Activity);
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.BREAK_IN));
        Assert.Empty(campaign.Raid!.Defender.Dropped);
        Assert.True(raid.WaitUntil(() => raid.Raiders.DoorBroken));
        Assert.True(raid.Goblin.PassageOpen);
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.EXTRACT));
        Assert.Equal(4, raid.Fight.Loaded.Count);
        Assert.All(raid.Raiders.Heroes, hero => Assert.True(raid.HoldsLoot(hero)));

        var result = raid.Finish();
        Assert.Equal(RaidOutcome.SANCTUM_BREACH, result.Outcome);
        Assert.Single(result.LostBait);

        // 30% of the nineteen swords in the hoard is 541 GP.
        Assert.Equal(5, result.Stolen.Count);
        AssertAddsUp(campaign, result);
    }

    [Fact]
    public void ARope_CatchesWhoeverStandsThere_AndTheTrapIsGone()
    {
        var raid = Samples.Raid(Samples.Due(extra: [SupplyIds.BatGrease]), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG)] });
        WaitForAll(raid, 0);
        Assert.True(raid.PullRope());

        var sprung = Assert.Single(raid.Sprung);
        Assert.Equal((RaidTrapKind.CRISPY_BOOTLEG, 4), (sprung.Kind, sprung.Caught.Count));
        Assert.Equal([125, 55, 35, 75], raid.Raiders.Heroes.Select(hero => hero.Health));
        Assert.Equal([false, true, true, true], raid.Raiders.Heroes.Select(hero => hero.Staggered));
        Assert.Equal(68, raid.Fight.Morale, 6);
        Assert.Null(raid.Fight.Traps[0]);
        Assert.False(raid.PullRope());
    }

    [Fact]
    public void ARopePulledTooEarly_WastesTheTrap()
    {
        var raid = Samples.Raid(Samples.Due(40), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        Assert.True(raid.PullRope());
        Assert.Empty(raid.Sprung[0].Caught);
        Assert.Equal(100, raid.Fight.Morale);
        Assert.Null(raid.Fight.SinceTrapSeconds);
    }

    [Fact]
    public void MeanerTraps_ScareAQuarterMore()
    {
        var raid = Samples.Raid(Samples.Built(4, 40), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        WaitForAll(raid, 0);
        Assert.True(raid.PullRope());
        Assert.Equal(60, raid.Fight.Morale, 6);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 3)]
    public void OiledRopes_MakeATrapFasterToSet(int burrowLevel, double seconds)
    {
        var raid = Samples.Raid(Samples.Built(burrowLevel, 40));
        Assert.Equal(TrapResult.OK, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG, withGold: true));
        Assert.True(raid.WaitUntil(() => raid.Fight.Traps[0] is not null, 10));
        Assert.Equal(seconds, raid.Seconds, 0.15);
    }

    [Fact]
    public void ASecondChuteTrap_CatchesThemBeforeTheFirst()
    {
        var raid = Samples.Raid(Samples.Built(3, 80), Bare with
        {
            Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true), new TrapOrder(3, RaidTrapKind.OOZE_GRATE, true)],
        });
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 5));
        Assert.True(raid.WaitUntil(() => raid.InTrap(Burrow.Places[3]).Count == 4));
        Assert.Empty(raid.InTrap(Burrow.Places[0]));
        Assert.True(raid.PullRope());
        Assert.Equal((RaidTrapKind.OOZE_GRATE, 4), (raid.Sprung[0].Kind, raid.Sprung[0].Caught.Count));
        Assert.NotNull(raid.Fight.Traps[0]);
    }

    [Fact]
    public void OozeMakesLaterTrapsHurtMore_AndRustWeakensThem()
    {
        var raid = Samples.Raid(Samples.Due(40), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.OOZE_GRATE, true)] });
        WaitForAll(raid, 0);
        raid.PullRope();
        Assert.Equal([145, 75, 55, 95], raid.Raiders.Heroes.Select(hero => hero.Health));
        Assert.Equal(4, raid.Fight.Corroded.Count);

        raid = Samples.Raid(Samples.Due(40), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.RUST_AND_RUIN, true)] });
        WaitForAll(raid, 0);
        raid.PullRope();
        Assert.Equal([160, 90, 70, 110], raid.Raiders.Heroes.Select(hero => hero.Health));
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.BREAK_IN));
        var began = raid.Seconds;
        Assert.True(raid.WaitUntil(() => raid.Raiders.DoorBroken));
        Assert.InRange(raid.Seconds - began, 24, 30);

        var plain = Samples.Raid(Samples.Due());
        Assert.True(plain.WaitUntil(() => plain.Raiders.Activity == HeroState.BREAK_IN));
        began = plain.Seconds;
        Assert.True(plain.WaitUntil(() => plain.Raiders.DoorBroken));
        Assert.InRange(plain.Seconds - began, 16, 22);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFoolsJackpot_FallsOnTheHeroWhoLiftsItsBait(bool withGold)
    {
        var campaign = Samples.Due(40);
        var raid = Samples.Raid(
            campaign, Bare with { Bait = Samples.Swords(1), Traps = [new TrapOrder(2, RaidTrapKind.FOOLS_JACKPOT, withGold)] });
        Assert.True(raid.WaitUntil(() => raid.Sprung.Count > 0));

        var thief = Assert.Single(raid.Sprung[0].Caught);
        Assert.Equal(raid.Raiders.Heroes.Count(hero => hero.Fallen), thief.Fallen ? 1 : 0);
        Assert.Equal(Math.Max(0, new[] { 160, 90, 70, 110 }[(int)thief.Def.Id] - 80), thief.Health);

        // Paid with the bait itself, the stone smashes it.
        Assert.Equal(withGold && !thief.Fallen ? 1 : 0, thief.Carried.Count);
        var isThere = campaign.Raid!.Defender.Dropped.Count + raid.Raiders.Heroes.Sum(hero => hero.Carried.Count);
        Assert.Equal(withGold ? 1 : 0, isThere);
    }

    [Fact]
    public void AFoolsJackpot_NeedsNoRope()
    {
        var raid = Samples.Raid(
            Samples.Due(), Bare with { Bait = Samples.Swords(1), Traps = [new TrapOrder(1, RaidTrapKind.FOOLS_JACKPOT)] });
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 4), WorldPoint.MiddleOf(Burrow.Places[1].Rope));
        Assert.Equal(1, raid.AtRope?.Index);
        Assert.False(raid.PullRope());
    }

    [Fact]
    public void Barnaby_SwallowsWhoOpensHisChest_ThreeTimesInFour()
    {
        var swallowed = 0;
        for (var seed = 0; seed < 40; seed++)
        {
            var raid = Samples.Raid(
                Samples.Due(extra: [Samples.Kris]), Bare with { Traps = [new TrapOrder(1, RaidTrapKind.MIMIC_ROULETTE)] }, seed);
            Assert.True(raid.WaitUntil(() => raid.Raiders.ChestsOpened));
            Assert.Null(raid.Fight.Traps[1]);
            Assert.Equal(raid.Sprung.Count, raid.Raiders.Heroes.Count(hero => hero.Fallen));
            Assert.Equal(raid.Sprung.Count == 1 ? 55 : 100, raid.Fight.Morale, 6);
            swallowed += raid.Sprung.Count;

            // The chests are open, so there is nowhere left to hide.
            Assert.Equal(TrapResult.TOO_LATE, raid.CanSet(Burrow.Places[1], RaidTrapKind.MIMIC_ROULETTE));
        }

        Assert.InRange(swallowed, 22, 38);
    }

    [Fact]
    public void Rooks_BlindThem_AndPutOutTheLight()
    {
        var raid = Samples.Raid(Samples.Due(40), Bare with { Traps = [new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, true)] });
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 4), WorldPoint.MiddleOf(Burrow.Places[1].Rope));
        WaitForAll(raid, 1);
        raid.PullRope();
        Assert.All(raid.Raiders.Heroes, hero => Assert.True(hero.Blinded));
        Assert.All(raid.Raiders.Heroes, hero => Assert.True(hero.LightOut));
        Assert.Equal(68, raid.Fight.Morale, 6);
    }

    [Fact]
    public void SettingATrap_TakesFiveSecondsStandingStill_AndIsPaidAtTheEnd()
    {
        var campaign = Samples.Due(40);
        var raid = Samples.Raid(campaign);
        Assert.False(raid.PullRope());
        Assert.Equal(TrapResult.NO_PART, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG));
        Assert.Equal(TrapResult.WRONG_ZONE, raid.SetTrap(RaidTrapKind.ROOK_NEST_CHANDELIER, withGold: true));
        Assert.Equal(TrapResult.OK, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG, withGold: true));

        // Walking away drops it, and costs nothing.
        raid.WaitUntil(() => false, 2);
        Assert.Equal(GoblinTask.SET_TRAP, raid.Goblin.Task);
        Assert.False(raid.PullRope());
        raid.Step(Samples.Tick, new GoblinInput(0, -1, Stance.WALK));
        raid.WaitUntil(() => false, 4);
        Assert.Equal((null, 40, (GoblinTask?)null), (raid.Fight.Traps[0], campaign.GoldGP, raid.Goblin.Task));

        var began = raid.Seconds;
        Assert.Equal(TrapResult.OK, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG, withGold: true));
        Assert.True(raid.WaitUntil(() => raid.Fight.Traps[0] is not null, 6));
        Assert.Equal(5, raid.Seconds - began, 1);
        Assert.Equal(0, campaign.GoldGP);

        raid.Walk(Stance.WALK, new WorldPoint(20, 4), new WorldPoint(30, 3));
        Assert.Equal(TrapResult.NOT_AT_A_ROPE, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG, withGold: true));
    }

    [Fact]
    public void ABomb_ScaresWhomeverItCatches_Once()
    {
        var raid = Samples.Raid(
            Samples.Due(extra: [SupplyIds.TarBladder]),
            Bare with { Pack = [new PackedLoot("x0", SackArea.MAIN, new GridPoint(0, 0), 0)] });
        raid.Walk(Stance.WALK, new WorldPoint(20, 13));
        Assert.True(raid.Supplies.Use("x0", new WorldPoint(20, 18)));
        Assert.True(raid.WaitUntil(() => raid.Fight.Morale < 100, 15));
        var stuck = raid.Raiders.Heroes.Count(hero => hero.Stuck);
        Assert.InRange(stuck, 1, 4);
        Assert.Equal(100 - (4 * stuck), raid.Fight.Morale, 6);
        raid.Step(Samples.Tick, GoblinInput.Wait);
        Assert.True(raid.Fight.Morale >= 84);
    }

    [Fact]
    public void ARedMist_StopsTheWork_UntilTheyComeToTheirSenses()
    {
        var campaign = Samples.Due(extra: [SupplyIds.EffigyHex]);
        var raid = Samples.Raid(campaign, Bare with { Pack = [new PackedLoot("x0", SackArea.MAIN, new GridPoint(0, 0), 0)] });
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.BREAK_IN && raid.InTrap(Burrow.Places[2]).Count == 3));
        Assert.True(raid.Supplies.CastHex("x0", HexKind.RED_MIST));
        raid.WaitUntil(() => false, 5);
        Assert.False(raid.Raiders.DoorBroken);
        Assert.True(raid.Raiders.Heroes.Sum(hero => hero.Health) < 430);

        // Only a raider who falls costs them morale.
        Assert.Equal(100 - (25 * raid.Raiders.Heroes.Count(hero => hero.Fallen)), raid.Fight.Morale);
        Assert.False(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.PANIC));
        Assert.Equal(RaidOutcome.SANCTUM_BREACH, raid.Result?.Outcome);
    }

    [Fact]
    public void GoldTeeth_AreABombToo_AndChalkMarksAreSaved()
    {
        var campaign = Samples.Due(extra: [GoldTeeth, SupplyIds.ChalkStub]);
        var raid = Samples.Raid(
            campaign,
            Bare with
            {
                Pack = [new PackedLoot("x0", SackArea.MAIN, new GridPoint(0, 0), 0), new PackedLoot("x1", SackArea.MAIN, new GridPoint(1, 0), 0)],
            });
        Assert.True(raid.Supplies.Use("x1", raid.Goblin.Position));
        raid.WaitUntil(() => false, 1.5);
        Assert.Equal(raid.Supplies.Marks, new RaidPlay(Load(campaign.ToState()), Samples.Catalog, Samples.Balance).Supplies.Marks);

        raid.Walk(Stance.WALK, new WorldPoint(20, 13));
        Assert.True(raid.WaitUntil(() => raid.InTrap(Burrow.Places[0]).Count >= 2));
        Assert.True(raid.Supplies.Use("x0", new WorldPoint(20, 18)));
        Assert.Equal(2, raid.Raiders.Heroes.Count(hero => hero.Baited));
        Assert.Equal(100, raid.Fight.Morale);
    }

    [Fact]
    public void AGoblinWithGreedyPerks_CanDefend()
    {
        var state = Samples.Due().ToState();
        var campaign = Load(state with
        {
            Perks = [PerkIds.GreedMomentum], Equipped = [new EquippedPerks(GoblinVariantId.HOARDER, [PerkIds.GreedMomentum])],
        });
        var raid = Samples.Raid(campaign, new RaidSetup(GoblinVariantId.HOARDER));
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 4));
    }

    [Fact]
    public void AtNoMorale_TheyDropEverythingAndRun()
    {
        var campaign = Samples.Due(400);
        var raid = Samples.Raid(campaign, Bare with { Bait = Samples.Swords(1), Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.EXTRACT));
        Assert.Equal(4, raid.Fight.Loaded.Count);
        var state = campaign.ToState();
        campaign = Load(state with { Raid = state.Raid! with { Fight = state.Raid.Fight with { Morale = 10 } } });
        raid = new RaidPlay(campaign, Samples.Catalog, Samples.Balance);
        WaitForAll(raid, 0);
        raid.PullRope();

        Assert.Equal(0, raid.Fight.Morale);
        Assert.Equal(HeroState.PANIC, raid.Raiders.Activity);
        Assert.Empty(raid.Fight.Loaded);
        var result = raid.Finish();
        Assert.Equal((RaidOutcome.TOTAL_REPEL, 0), (result.Outcome, result.LostBait.Count));
        Assert.Equal(20, campaign.Stash.Count(item => item.DefId == Samples.SunMace && !result.Gear.Contains(item)));
        Assert.Equal((0.0, 2), (campaign.Heat, campaign.RaidLevel));
    }

    [Fact]
    public void TwoFallenRaiders_AreEnoughForPanic()
    {
        var raid = Samples.Raid(Samples.Due());
        raid.Raiders.Hurt(raid.Get(HeroClassId.MAGE), 1000);
        raid.Step(Samples.Tick, GoblinInput.Wait);
        Assert.Equal((75.0, HeroState.DELVE), (raid.Fight.Morale, raid.Raiders.Activity));
        raid.Raiders.Hurt(raid.Get(HeroClassId.ROGUE), 1000);
        raid.Step(Samples.Tick, GoblinInput.Wait);
        Assert.Equal((50.0, HeroState.PANIC), (raid.Fight.Morale, raid.Raiders.Activity));
        Assert.Equal(2, raid.Finish().Gear.Count);
    }

    [Fact]
    public void TheTraps_ScareLessWhoHoldsLoot_AndMoreInAChain()
    {
        var campaign = Samples.Due(1000);
        var raid = Samples.Raid(campaign, Bare with { Bait = Samples.Swords(5), Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.EXTRACT));
        WaitForAll(raid, 0);
        var withLoot = raid.Raiders.Heroes.Count(raid.HoldsLoot);
        Assert.InRange(withLoot, 1, 4);
        raid.PullRope();
        Assert.Equal(100 - (8 * (4 - withLoot)) - (4 * withLoot), raid.Fight.Morale, 6);

        raid = Samples.Raid(Samples.Due(40), Bare with { Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        WaitForAll(raid, 0);
        raid.PullRope();
        Assert.Equal(0, raid.Fight.SinceTrapSeconds);
        raid.WaitUntil(() => false, 1);
        Assert.Equal(1, raid.Fight.SinceTrapSeconds!.Value, 6);
    }

    [Fact]
    public void AGoblinWithNoHealth_IsOut_AndTheRaidGoesOn()
    {
        var campaign = Samples.Due(40);
        var raid = Samples.Raid(campaign, Bare with { Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG, true)] });
        raid.Walk(Stance.WALK, new WorldPoint(20, 14), new WorldPoint(20, 17));
        Assert.True(raid.WaitUntil(() => raid.GoblinIsOut, 60));
        Assert.Null(raid.Result);
        Assert.Null(raid.AtRope);
        Assert.False(raid.PullRope());
        Assert.Null(raid.Stab());
        Assert.Equal(TrapResult.NOT_AT_A_ROPE, raid.SetTrap(RaidTrapKind.CRISPY_BOOTLEG, true));

        var at = raid.Goblin.Position;
        raid.Step(Samples.Tick, new GoblinInput(0, -1, Stance.SPRINT));
        Assert.Equal(at, raid.Goblin.Position);
        Assert.Equal(RaidOutcome.SANCTUM_BREACH, raid.Finish().Outcome);
        Assert.NotNull(campaign.StartRun(GoblinVariantId.SNEAK, 1, 1));
    }

    [Fact]
    public void AStab_IsSaved_AndHurtsTheRaider()
    {
        var campaign = Samples.Due();
        var raid = Samples.Raid(campaign);
        raid.Walk(Stance.WALK, new WorldPoint(20, 16));
        Hero? struck = null;
        Assert.True(raid.WaitUntil(() => (struck = raid.Stab()) is not null, 20));
        Assert.True(struck!.Health < new[] { 160, 90, 70, 110 }[(int)struck.Def.Id]);
        Assert.Equal(struck.Health, campaign.ToState().Raid!.Defender.FloorNow!.Squads[0].Heroes[(int)struck.Def.Id].Health);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(22)]
    [InlineData(35)]
    [InlineData(55)]
    [InlineData(70)]
    public void ARaid_GoesOnWhereItWasSaved(double seconds)
    {
        var campaign = Samples.Due(200);
        var setup = Bare with
        {
            Bait = Samples.Swords(1),
            Traps = [new TrapOrder(0, RaidTrapKind.OOZE_GRATE, true), new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, true)],
        };
        var raid = Samples.Raid(campaign, setup);
        raid.WaitUntil(() => raid.Seconds >= seconds - 0.05);
        campaign.Raid!.Keep(raid.Fight, campaign.Raid.Defender.FloorNow!);

        var loaded = Load(campaign.ToState());
        var again = new RaidPlay(loaded, Samples.Catalog, Samples.Balance);
        Assert.Equal(raid.Raiders.Activity, again.Raiders.Activity);
        Assert.Equal(raid.Raiders.DoorBroken, again.Raiders.DoorBroken);
        Assert.Equal(raid.Fight, again.Fight);
        Assert.InRange(raid.Seconds - again.Seconds, 0, 5.01);

        var (first, second) = (raid.Finish(), again.Finish());
        Assert.Equal(first.Outcome, second.Outcome);
        Assert.Equal(first.Stolen, second.Stolen);
        Assert.InRange(again.Seconds - raid.Seconds, -4, 4);
        Assert.Throws<ArgumentException>(() => new RaidPlay(loaded, Samples.Catalog, Samples.Balance));
        Assert.Throws<InvalidOperationException>(() => again.Step(Samples.Tick, GoblinInput.Wait));
        Assert.Throws<InvalidOperationException>(() => again.PullRope());
    }

    [Fact]
    public void ARaidThatWasOverWhenSaved_EndsAtOnce()
    {
        var campaign = Samples.Due();
        var raid = Samples.Raid(campaign);
        raid.WaitUntil(() => raid.Seconds > 10);
        var squad = raid.Raiders.Snapshot();
        campaign.Raid!.Keep(raid.Fight, new FloorState([squad with { Heroes = [.. squad.Heroes.Select(hero => hero with { Health = 0 })] }], null));
        Assert.Equal(RaidOutcome.TOTAL_REPEL, new RaidPlay(campaign, Samples.Catalog, Samples.Balance).Result?.Outcome);
    }

    [Fact]
    public void NobodyCanLeaveTheBurrow_OrCallTheDumbwaiter()
    {
        var raid = Samples.Raid(Samples.Due());
        Assert.False(raid.Goblin.CanLeave(FloorExit.HOME));
        Assert.Null(raid.Goblin.CallDumbwaiter());
        Assert.Empty(raid.Goblin.WaysToOpen());
    }

    private static Campaign Load(CampaignState state) => new(state, Samples.Catalog, Samples.Balance);

    private static void WaitForAll(RaidPlay raid, int place) =>
        Assert.True(raid.WaitUntil(() => raid.InTrap(Burrow.Places[place]).Count == 4));

    /// <summary>Every sword is on the shelves or was taken out.</summary>
    private static void AssertAddsUp(Campaign campaign, RaidResult result)
    {
        string[] all = [.. campaign.Stash.Concat(result.LostBait).Concat(result.Stolen).Select(item => item.InstanceId)];
        Assert.Equal(20, all.Length);
        Assert.Equal(20, all.Distinct().Count());
    }

    [Fact]
    public void AnEmptyHome_IsNotWorthAFight()
    {
        var campaign = new Campaign(new CampaignState(0, 100, 0, 1, [], null), Samples.Catalog, Samples.Balance);
        var raid = Samples.Raid(campaign);

        var result = raid.Finish();

        Assert.Equal(RaidOutcome.TOTAL_REPEL, result.Outcome);
        Assert.Empty(result.Gear);
        Assert.False(raid.Raiders.DoorBroken);
    }
}
