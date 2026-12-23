using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>What raids cost and pay. How they play out is tested in LGS.StashRaid.Tests.</summary>
public sealed class RaidTests
{
    private const string Dagger = "002"; // 22 GP, 1 square
    private const string SunMace = "006"; // 95 GP, 3 squares
    private const string Crown = "040"; // 820 GP, what raiders want most
    private const string Ring = "046"; // 120 GP, 1 square
    private const string Kris = "065"; // cursed
    private const string Grease = "079";
    private const string Acid = "081";
    private const string OozeJar = "108";
    private const string GoldTeeth = "044"; // 55 GP

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly RaidRules Rules = new(Balance);
    private static readonly RaidSetup Bare = new(GoblinVariantId.SNEAK);

    private static CampaignState State(int gold = 0, double heat = 100, params string[] shelves) =>
        new(gold, heat, 0, 1000, [.. shelves.Select((id, i) => new ItemInstance($"i{i}", id))], null);

    private static Campaign Load(CampaignState state) => new(state, Catalog, Balance);

    /// <summary>A game with full Heat. The items get the ids i0, i1 and so on.</summary>
    private static Campaign Due(int gold, params string[] shelves) => Load(State(gold, 100, shelves));

    private static BaitSpot Bait(string id) => new(id, new GridPoint(24, 8));

    private static HeroSnapshot Raider(HeroClassId id, bool gone, params ItemInstance[] carried) =>
        new(id, gone ? 50 : 0, default, 0, 0) { Gone = gone, Carried = carried };

    /// <summary>Ends a raid from which these raiders got away, and the rest fell.</summary>
    /// <param name="loaded">How many of them carry a bag of the True Hoard.</param>
    private static RaidResult End(Campaign campaign, int escaped = 0, int loaded = 0, params ItemInstance[] bait)
    {
        var classes = Enum.GetValues<HeroClassId>();
        campaign.Raid!.Keep(
            campaign.Raid.Fight with { Loaded = classes[..loaded] },
            new FloorState(
                [new SquadSnapshot(1, 0, [.. classes.Select((id, i) => Raider(id, i < escaped, i == 0 ? bait : []))])], null));
        return campaign.FinishRaid();
    }

    private static ItemInstance TakeBait(Campaign campaign, string id) =>
        campaign.Raid!.Defender.HeroTakes(campaign.Raid.Defender.Dropped.Single(piece => piece.Item.InstanceId == id).Item);

    [Fact]
    public void ARaid_IsDueAtFullHeat_AndOnlyThen()
    {
        Assert.False(Load(State(heat: 99.9)).RaidIsDue);
        Assert.Throws<InvalidOperationException>(() => Load(State(heat: 99.9)).StartRaid(Bare, 1));

        var campaign = Due(0);
        Assert.True(campaign.RaidIsDue);
        Assert.Throws<InvalidOperationException>(() => campaign.StartRun(GoblinVariantId.SNEAK, 1, 1));
        campaign.StartRaid(Bare, 1);
        Assert.False(campaign.RaidIsDue);
        Assert.Throws<InvalidOperationException>(() => campaign.StartRaid(Bare, 1));
        Assert.Throws<InvalidOperationException>(() => campaign.StartRun(GoblinVariantId.SNEAK, 1, 1));
        Assert.Throws<InvalidOperationException>(() => campaign.Sell([], new TaxStatus()));

        End(campaign);
        Assert.Null(campaign.Raid);
        Assert.False(campaign.RaidIsDue);
        Assert.Throws<InvalidOperationException>(() => campaign.FinishRaid());
        Assert.Throws<InvalidOperationException>(() => campaign.ArmTrap(new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG)));
        Assert.Throws<InvalidOperationException>(() => campaign.CanArmTrap(new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG)));
    }

    [Fact]
    public void ARaid_IsNotDue_DuringARun()
    {
        // A trip can only begin before Heat is full, but nothing says that it stays there.
        var campaign = Load(State(heat: 99));
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        campaign = Load(campaign.ToState() with { Heat = 100 });
        Assert.False(campaign.RaidIsDue);
    }

    [Fact]
    public void TheSetup_MovesItemsToWhereTheyBelong()
    {
        var campaign = Due(500, SunMace, SunMace, Ring, Grease, Dagger, Grease);
        var raid = campaign.StartRaid(
            Bare with
            {
                Pack = [new PackedLoot("i5", SackArea.MAIN, new GridPoint(0, 0), 0)],
                Bait = [Bait("i0")],
                Locked = ["i2"],
                LockedGold = 300,
                Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG), new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true)],
            },
            seed: 7);

        Assert.Equal(["i1", "i2", "i4"], campaign.Stash.Select(item => item.InstanceId));
        Assert.Equal("i0", Assert.Single(raid.Defender.Dropped).Item.InstanceId);
        Assert.Equal("i5", Assert.Single(raid.Defender.Sack.Items).Instance.InstanceId);
        Assert.Equal(460, campaign.GoldGP);
        Assert.Equal(["i2"], raid.Locked);
        Assert.Equal((300, 1, 7L, 100.0), (raid.LockedGold, raid.Level, raid.Seed, raid.Fight.Morale));
        Assert.Equal([RaidTrapKind.CRISPY_BOOTLEG, RaidTrapKind.ROOK_NEST_CHANDELIER, null, null], raid.Fight.Traps.Select(trap => trap?.Kind));

        // Two maces, the dagger and the loose gold count. The lockbox and the sack do not.
        Assert.Equal(95 + 95 + 22 + 160, raid.WorthGP);
        var (min, max) = Rules.WantsRange(raid.WorthGP);
        Assert.InRange(raid.WantsGP, min, max);
        Assert.Equal((30, 60), (min, max));
    }

    [Fact]
    public void ABadSetup_StartsNoRaid_AndChangesNothing()
    {
        var campaign = Due(1000, SunMace, SunMace, SunMace, Ring, Grease);
        var before = campaign.ToState();
        RaidSetup[] bad =
        [
            Bare with { Bait = [Bait("nothing")] },
            Bare with { Bait = [Bait("i0"), Bait("i0")] },
            Bare with { Bait = [Bait("i0")], Locked = ["i0"] },
            Bare with { Locked = ["i0", "i1", "i2"] },
            Bare with { Locked = ["i0", "i1"], LockedGold = 1 },
            Bare with { LockedGold = 901 },
            Bare with { LockedGold = -1 },
            Bare with { LockedGold = 1001 },
            Bare with { Traps = [new TrapOrder(0, RaidTrapKind.OOZE_GRATE)] },
            Bare with { Traps = [new TrapOrder(1, RaidTrapKind.CRISPY_BOOTLEG)] },
            Bare with { Traps = [new TrapOrder(1, RaidTrapKind.FOOLS_JACKPOT)] },
            Bare with { Locked = ["i4"], Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG)] },
            Bare with { LockedGold = 900, Traps = [.. Enumerable.Range(0, 3).Select(place => new TrapOrder(place, place == 0 ? RaidTrapKind.CRISPY_BOOTLEG : RaidTrapKind.ROOK_NEST_CHANDELIER, true))] },
            Bare with { Pack = [new PackedLoot("i0", SackArea.MAIN, new GridPoint(90, 0), 0)] },
        ];
        Assert.All(bad, setup => Assert.Throws<ArgumentException>(() => campaign.StartRaid(setup, 1)));
        Assert.Null(campaign.Raid);
        Assert.Equal(before.GoldGP, campaign.GoldGP);
        Assert.Equal(before.Stash, campaign.Stash);

        campaign.StartRaid(Bare with { Locked = ["i0"], LockedGold = 450 }, 1);
    }

    [Fact]
    public void ATrap_TakesTheCheapestPart_OrGold()
    {
        var campaign = Load(State(100, 100, Crown, Grease, Acid, OozeJar, GoldTeeth, Kris, "070") with { FinishedThemes = 1 });
        Assert.Equal(80, campaign.TrapGold);
        campaign.StartRaid(Bare, 1);

        Assert.Equal(TrapResult.OK, campaign.CanArmTrap(new TrapOrder(0, RaidTrapKind.RUST_AND_RUIN)));
        Assert.Equal(7, campaign.Stash.Count);
        Assert.Null(campaign.Raid!.Fight.Traps[0]);

        Assert.Equal(TrapResult.OK, campaign.ArmTrap(new TrapOrder(0, RaidTrapKind.RUST_AND_RUIN)));
        Assert.DoesNotContain(campaign.Stash, item => item.DefId == Acid);
        Assert.Equal(TrapResult.PLACE_TAKEN, campaign.ArmTrap(new TrapOrder(0, RaidTrapKind.OOZE_GRATE)));
        Assert.Equal(TrapResult.WRONG_ZONE, campaign.ArmTrap(new TrapOrder(1, RaidTrapKind.OOZE_GRATE)));

        Assert.Equal(TrapResult.OK, campaign.ArmTrap(new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true)));
        Assert.Equal((20, 1), (campaign.GoldGP, campaign.Stash.Count(item => item.DefId == GoldTeeth)));
        Assert.Equal(TrapResult.NOT_ENOUGH_GOLD, campaign.ArmTrap(new TrapOrder(2, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true)));

        // Barnaby takes the cheaper one of two cursed items, and only plays once.
        var cheapest = campaign.Stash.Where(item => Catalog.Items[item.DefId].Tier == ItemTier.CURSED).MinBy(item => Catalog.Items[item.DefId].BaseGP)!;
        Assert.Equal(TrapResult.OK, campaign.ArmTrap(new TrapOrder(2, RaidTrapKind.MIMIC_ROULETTE)));
        Assert.DoesNotContain(cheapest, campaign.Stash);
        campaign.Raid.Keep(campaign.Raid.Fight with { Traps = [null, null, null] }, new FloorState([], null));
        Assert.Equal(TrapResult.BARNABY_PLAYED, campaign.ArmTrap(new TrapOrder(2, RaidTrapKind.MIMIC_ROULETTE)));
        Assert.Equal(TrapResult.NO_BAIT, campaign.ArmTrap(new TrapOrder(2, RaidTrapKind.FOOLS_JACKPOT)));
        Assert.Equal(TrapResult.NO_PART, campaign.ArmTrap(new TrapOrder(0, RaidTrapKind.RUST_AND_RUIN)));
    }

    [Fact]
    public void EveryTrap_HasItsOwnPart()
    {
        (RaidTrapKind Kind, string Part)[] parts =
        [
            (RaidTrapKind.CRISPY_BOOTLEG, Grease), (RaidTrapKind.OOZE_GRATE, OozeJar), (RaidTrapKind.RUST_AND_RUIN, Acid),
            (RaidTrapKind.MIMIC_ROULETTE, Kris), (RaidTrapKind.ROOK_NEST_CHANDELIER, GoldTeeth),
        ];
        foreach (var (kind, part) in parts)
        {
            Assert.All(parts, other => Assert.Equal(other.Part == part, RaidRules.IsPart(kind, Loot(other.Part))));
        }

        Assert.DoesNotContain(parts, other => RaidRules.IsPart(RaidTrapKind.FOOLS_JACKPOT, Loot(other.Part)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RaidRules.ZoneOf((RaidTrapKind)99));
    }

    [Fact]
    public void AFoolsJackpot_HangsOverTheBestBaitThatIsLeft()
    {
        var campaign = Due(100, Dagger, Ring, SunMace);
        var raid = campaign.StartRaid(Bare with { Bait = [Bait("i0"), Bait("i1"), Bait("i2")] }, 1);
        campaign.ArmTrap(new TrapOrder(1, RaidTrapKind.FOOLS_JACKPOT));
        campaign.ArmTrap(new TrapOrder(2, RaidTrapKind.FOOLS_JACKPOT, WithGold: true));

        Assert.Equal(new RaidTrap(RaidTrapKind.FOOLS_JACKPOT) { BaitId = "i1", SmashesBait = true }, raid.Fight.Traps[1]);
        Assert.Equal(new RaidTrap(RaidTrapKind.FOOLS_JACKPOT) { BaitId = "i2" }, raid.Fight.Traps[2]);
        Assert.Equal(60, campaign.GoldGP);
    }

    [Fact]
    public void ARaid_OnlyEnds_WhenNoRaiderIsLeft()
    {
        var campaign = Due(0);
        campaign.StartRaid(Bare, 1);
        Assert.Throws<InvalidOperationException>(() => campaign.FinishRaid());

        campaign.Raid!.Keep(campaign.Raid.Fight, new FloorState(
            [new SquadSnapshot(1, 0, [new HeroSnapshot(HeroClassId.ROGUE, 1, default, 0, 0)])], null));
        Assert.Throws<InvalidOperationException>(() => campaign.FinishRaid());
    }

    [Fact]
    public void TotalRepel_LosesNothing_AndPaysGear_ForEachFallenHero()
    {
        var campaign = Due(100, SunMace, Ring, Grease);
        campaign.StartRaid(
            Bare with { Bait = [Bait("i0")], Pack = [new PackedLoot("i2", SackArea.MAIN, new GridPoint(0, 0), 0)] }, 1);
        campaign.Raid!.HurtDefender(1000);
        Assert.Equal(0, campaign.Raid.Defender.Hp);
        var result = End(campaign, escaped: 1);

        Assert.Equal(RaidOutcome.TOTAL_REPEL, result.Outcome);
        Assert.Empty(result.LostBait);
        Assert.Empty(result.Stolen);
        Assert.Equal(3, result.Gear.Count);
        Assert.Equal(3, result.Gear.Select(item => item.DefId).Distinct().Count());
        Assert.All(result.Gear, item => Assert.Equal(ItemTier.T2, Catalog.Items[item.DefId].Tier));
        Assert.All(result.Gear, item => Assert.True(Catalog.Items[item.DefId].Category is ItemCategory.A or ItemCategory.B));

        // Bait and unused supplies are back on the shelves.
        Assert.Equal(["i0", "i1", "i2"], campaign.Stash.Except(result.Gear).Select(item => item.InstanceId).Order());
        Assert.All(campaign.Stash, item => Assert.Null(item.Placement));
        Assert.Equal((100, 0.0, 2, 1), (campaign.GoldGP, campaign.Heat, campaign.RaidLevel, campaign.RaidsSurvived));
        Assert.Equal((2, true), (campaign.TaxFreeTrips, campaign.TaxFree));
    }

    [Fact]
    public void SuccessfulCon_LosesOnlyTheBaitTheyTook()
    {
        var campaign = Due(100, SunMace, Ring, SunMace);
        campaign.StartRaid(Bare with { Bait = [Bait("i0"), Bait("i1")] }, 1);
        var result = End(campaign, escaped: 4, loaded: 0, TakeBait(campaign, "i1"));

        Assert.Equal(RaidOutcome.SUCCESSFUL_CON, result.Outcome);
        Assert.Equal("i1", Assert.Single(result.LostBait).InstanceId);
        Assert.Empty(result.Gear);
        Assert.Equal(["i0", "i2"], campaign.Stash.Select(item => item.InstanceId).Order());
        Assert.Equal((100, 15.0, 1, 1), (campaign.GoldGP, campaign.Heat, campaign.RaidLevel, campaign.RaidsSurvived));
        Assert.Equal((0, false), (campaign.TaxFreeTrips, campaign.TaxFree));
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(2, 200)]
    [InlineData(3, 250)]
    [InlineData(4, 300)]
    public void SanctumBreach_CostsMore_TheMoreThievesGetOut(int thieves, int lost)
    {
        // Only the 1,000 GP outside the lockbox count.
        var campaign = Due(1300, Ring, Ring);
        campaign.StartRaid(Bare with { Locked = ["i0", "i1"], LockedGold = 300 }, 1);
        var result = End(campaign, escaped: thieves, loaded: thieves);

        Assert.Equal(RaidOutcome.SANCTUM_BREACH, result.Outcome);
        Assert.Equal((lost, 1300 - lost), (result.StolenGold, campaign.GoldGP));
        Assert.Equal(2, campaign.Stash.Count);
        Assert.Equal((40.0, 1), (campaign.Heat, campaign.RaidLevel));
        Assert.Empty(result.Gear);
    }

    [Fact]
    public void ABreach_AlsoLosesTheBaitTheyTook()
    {
        var campaign = Due(1000, SunMace);
        campaign.StartRaid(Bare with { Bait = [Bait("i0")] }, 1);
        var result = End(campaign, escaped: 2, loaded: 2, TakeBait(campaign, "i0"));
        Assert.Equal((RaidOutcome.SANCTUM_BREACH, 200, 1), (result.Outcome, result.StolenGold, result.LostBait.Count));
        Assert.Empty(campaign.Stash);
    }

    [Fact]
    public void BagsOutOfAnEmptyHoard_AreNoBreach()
    {
        var campaign = Due(0);
        campaign.StartRaid(Bare, 1);
        Assert.Equal(RaidOutcome.TOTAL_REPEL, End(campaign, escaped: 4, loaded: 4).Outcome);

        campaign = Due(300, Ring);
        campaign.StartRaid(Bare with { Locked = ["i0"], LockedGold = 300 }, 1);
        Assert.Equal(RaidOutcome.TOTAL_REPEL, End(campaign, escaped: 4, loaded: 4).Outcome);
    }

    [Fact]
    public void Thieves_TakeTheCrown_ThenTheBestThatFits_ThenGold()
    {
        LootItem[] hoard = [Loot(Dagger, "a"), Loot(Ring, "b"), Loot(SunMace, "c"), Loot(Ring, "d")];

        // 20% of 357 + 1,000 GP is 271: both rings, one dagger, and 9 gold.
        var (items, gold) = Rules.Steal(hoard, ValueOf, 1000, thieves: 2);
        Assert.Equal(["b", "d", "a"], items.Select(item => item.Instance.InstanceId));
        Assert.Equal(9, gold);

        // The crown alone is more than the share, and they take nothing else.
        (items, gold) = Rules.Steal([.. hoard, Loot(Crown, "z")], ValueOf, 1000, thieves: 2);
        Assert.Equal((Crown, 0), (Assert.Single(items).Def.Id, gold));

        // Nothing fits, and there is no gold to make up for it.
        (items, gold) = Rules.Steal([Loot(Ring, "b")], ValueOf, 0, thieves: 4);
        Assert.Equal((0, 0), (items.Count, gold));
        (_, gold) = Rules.Steal([Loot(Ring, "b")], ValueOf, 10, thieves: 4);
        Assert.Equal(10, gold);

        static double ValueOf(LootItem item) => item.Def.BaseGP;
    }

    [Fact]
    public void RaidersGetStronger_WithEveryTotalRepel_UpToLevelFive()
    {
        var campaign = Due(0, Ring);
        ItemTier[] tiers = [ItemTier.T2, ItemTier.T2, ItemTier.T3, ItemTier.T3, ItemTier.T4, ItemTier.T4];
        for (var i = 0; i < tiers.Length; i++)
        {
            Assert.Equal(Math.Min(i + 1, 5), campaign.RaidLevel);
            campaign.StartRaid(Bare, i);
            Assert.All(End(campaign).Gear, item => Assert.Equal(tiers[i], Catalog.Items[item.DefId].Tier));
            campaign = Load(campaign.ToState() with { Heat = 100 });
        }

        Assert.Equal(tiers.Length, campaign.RaidsSurvived);
    }

    [Fact]
    public void AfterATotalRepel_TwoTripsAndTheirSales_AreFreeOfTax()
    {
        var campaign = Due(0, SunMace, SunMace, SunMace, SunMace);
        var tax = new TaxStatus();
        campaign.StartRaid(Bare, 1);
        End(campaign);

        Assert.Equal(95, Sell("i0"));
        Trip();
        Assert.Equal((1, true), (campaign.TaxFreeTrips, campaign.TaxFree));
        Assert.Equal(95, Sell("i1"));
        Trip();
        campaign = Load(campaign.ToState());
        Assert.Equal((0, true), (campaign.TaxFreeTrips, campaign.TaxFree));
        Assert.Equal(95, Sell("i2"));
        Trip();
        Assert.Equal((0, false), (campaign.TaxFreeTrips, campaign.TaxFree));
        Assert.InRange(Sell("i3"), 1, 94);

        int Sell(string id) => campaign.Sell([id], tax).NetGP;

        void Trip()
        {
            campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
            campaign.Leave(FloorExit.HOME, tax);
        }
    }

    [Fact]
    public void TheLockbox_HoldsSixSquares_OrGold()
    {
        ItemDef mace = Catalog.Items[SunMace], ring = Catalog.Items[Ring];
        Assert.True(Rules.FitsLockbox([mace, mace], 0));
        Assert.False(Rules.FitsLockbox([mace, mace, ring], 0));
        Assert.True(Rules.FitsLockbox([mace], 450));
        Assert.False(Rules.FitsLockbox([mace], 451));
        Assert.True(Rules.FitsLockbox([], 900));
    }

    [Fact]
    public void Morale_DependsOnTheTrap_TheLoot_TheLevel_AndTheChain()
    {
        Assert.Equal(32, Lost(RaidTrapKind.CRISPY_BOOTLEG, 4), 6);
        Assert.Equal(32, Lost(RaidTrapKind.OOZE_GRATE, 4), 6);
        Assert.Equal(32, Lost(RaidTrapKind.RUST_AND_RUIN, 4), 6);
        Assert.Equal(32, Lost(RaidTrapKind.ROOK_NEST_CHANDELIER, 4), 6);
        Assert.Equal(15, Lost(RaidTrapKind.FOOLS_JACKPOT, 1), 6);
        Assert.Equal(20, Lost(RaidTrapKind.MIMIC_ROULETTE, 1), 6);

        Assert.Equal(24, Lost(RaidTrapKind.CRISPY_BOOTLEG, 2, withLoot: 2), 6);
        Assert.Equal(48, Lost(RaidTrapKind.CRISPY_BOOTLEG, 4, since: 5), 6);
        Assert.Equal(32, Lost(RaidTrapKind.CRISPY_BOOTLEG, 4, since: 5.1), 6);
        Assert.Equal(32 * 0.6, Lost(RaidTrapKind.CRISPY_BOOTLEG, 4, level: 5), 6);

        Assert.Equal(12, Rules.BombMorale(1, 2, 2), 6);
        Assert.Equal(50 * 0.9, Rules.FallenMorale(2, 2), 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.FallenMorale(0, 1));

        static double Lost(RaidTrapKind kind, int emptyHanded, int withLoot = 0, int level = 1, double? since = null) =>
            Rules.TrapMorale(kind, level, emptyHanded, withLoot, since);
    }

    [Fact]
    public void Damage_IsHalfAsMuchAgain_WhenTheArmourIsEatenAway()
    {
        Assert.Equal((35, 53), (Rules.TrapDamage(RaidTrapKind.CRISPY_BOOTLEG, false), Rules.TrapDamage(RaidTrapKind.CRISPY_BOOTLEG, true)));
        Assert.Equal((15, 23), (Rules.TrapDamage(RaidTrapKind.OOZE_GRATE, false), Rules.TrapDamage(RaidTrapKind.OOZE_GRATE, true)));
        Assert.Equal((80, 120), (Rules.TrapDamage(RaidTrapKind.FOOLS_JACKPOT, false), Rules.TrapDamage(RaidTrapKind.FOOLS_JACKPOT, true)));
        Assert.Equal(0, Rules.TrapDamage(RaidTrapKind.ROOK_NEST_CHANDELIER, true));
    }

    [Fact]
    public void WhatRaidersWant_IsSpreadOverTheWholeRange_AndFixedByTheSeed()
    {
        var wants = Enumerable.Range(0, 200).Select(seed => Rules.Wants(5000, seed)).ToArray();
        Assert.Equal((400, 800), Rules.WantsRange(5000));
        Assert.All(wants, want => Assert.InRange(want, 400, 800));
        Assert.True(wants.Min() < 440 && wants.Max() > 760);
        Assert.Equal(Rules.Wants(5000, 3), Rules.Wants(5000, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.BreachShare(0));
    }

    [Fact]
    public void ARaid_IsSaved_AndLoadingChangesNothing()
    {
        var campaign = Under(out var changes);
        var raid = campaign.Raid!;
        raid.Keep(
            raid.Fight with { Morale = 60, SinceTrapSeconds = 3, Corroded = [HeroClassId.MAGE], Loaded = [HeroClassId.ROGUE] },
            new FloorState([new SquadSnapshot(1, 0, [.. Enum.GetValues<HeroClassId>().Select(id => Raider(id, gone: false))])], null)
            {
                Seconds = 12,
            });
        raid.HurtDefender(1000);
        Assert.Equal(3, changes());

        var again = Load(campaign.ToState()).Raid!;
        Assert.Equal(raid.Fight, again.Fight);
        Assert.Equal((raid.Seed, raid.Level, raid.WorthGP, raid.WantsGP, raid.LockedGold), (again.Seed, again.Level, again.WorthGP, again.WantsGP, again.LockedGold));
        Assert.Equal((0, 12.0), (again.Defender.Hp, again.Defender.FloorNow!.Seconds));
        Assert.Equal(raid.Locked, again.Locked);
        Assert.Equal(raid.Defender.Dropped, again.Defender.Dropped);
    }

    [Fact]
    public void BrokenRaids_AreRefused()
    {
        var good = Under(out _).ToState();
        var raid = good.Raid!;
        _ = Load(good);
        var run = new RunState(5, 60, 1, GoblinVariantId.SNEAK, 10, false, [], [], [], []);

        CampaignState[] broken =
        [
            good with { Run = run },
            good with { RaidLevel = 0 },
            good with { RaidLevel = 6 },
            good with { RaidsSurvived = -1 },
            good with { TaxFreeTrips = -1 },
            good with { Raid = raid with { Level = 0 } },
            good with { Raid = raid with { Level = 6 } },
            good with { Raid = raid with { WorthGP = -1 } },
            good with { Raid = raid with { WantsGP = -1 } },
            good with { Raid = raid with { Locked = null! } },
            good with { Raid = raid with { Locked = ["nothing"] } },
            good with { Raid = raid with { LockedGold = -1 } },
            good with { Raid = raid with { LockedGold = 9999 } },
            good with { Raid = raid with { Defender = null! } },
            good with { Raid = raid with { Defender = raid.Defender with { Floor = 1 } } },
            good with { Raid = raid with { Defender = raid.Defender with { Hp = -1 } } },
            good with { Raid = raid with { Defender = raid.Defender with { Dropped = [null!] } } },
            Fight(null!),
            Fight(raid.Fight with { Traps = null! }),
            Fight(raid.Fight with { Traps = [null] }),
            Fight(raid.Fight with { Traps = [new RaidTrap((RaidTrapKind)99), null, null] }),
            Fight(raid.Fight with { Traps = [new RaidTrap(RaidTrapKind.FOOLS_JACKPOT), null, null] }),
            Fight(raid.Fight with { Corroded = null! }),
            Fight(raid.Fight with { Rusted = null! }),
            Fight(raid.Fight with { Loaded = null! }),
            Fight(raid.Fight with { Morale = -1 }),
            Fight(raid.Fight with { Morale = 101 }),
            Fight(raid.Fight with { Morale = double.NaN }),
            Fight(raid.Fight with { SinceTrapSeconds = -1 }),
            good with { Stash = null! },
        ];
        Assert.All(broken, state => Assert.Throws<DataValidationException>(() => Load(state)));

        CampaignState Fight(RaidFight fight) => good with { Raid = raid with { Fight = fight } };
    }

    /// <summary>A raid under way with bait, a lockbox and a trap.</summary>
    private static Campaign Under(out Func<int> changes)
    {
        var campaign = Due(400, SunMace, Ring, Grease);
        campaign.StartRaid(
            Bare with { Bait = [Bait("i0")], Locked = ["i1"], LockedGold = 150, Traps = [new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG)] }, 3);
        var count = 0;
        campaign.Changed += () => count++;
        campaign.ArmTrap(new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER, WithGold: true));
        changes = () => count;
        return campaign;
    }

    private static LootItem Loot(string defId, string id = "x") => new(Catalog.Items[defId], new ItemInstance(id, defId));
}
