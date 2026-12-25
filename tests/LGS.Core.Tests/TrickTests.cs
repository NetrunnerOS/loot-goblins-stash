using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Picking tricks, keeping one, and what they change in the sack and at home. What they do on a floor is tested elsewhere.</summary>
public sealed class TrickTests
{
    private const string Hammer = "013"; // 5.8 kg, 260 GP
    private const string Dagger = "002";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly TaxStatus Tax = new();
    private static readonly GridPoint Tile = new(7, 9);
    private static readonly HashSet<TrickId> Everything = [.. Enum.GetValues<TrickId>()];

    [Fact]
    public void EveryFamily_HasItsTricks_AndOneMaster()
    {
        Assert.Equal(Enum.GetValues<TrickId>().Order(), TrickRules.All.Select(trick => trick.Id).Order());
        Assert.All(TrickRules.All.GroupBy(trick => trick.Family), family =>
        {
            Assert.Single(family, trick => trick.IsMaster);
            Assert.True(family.Last().IsMaster);
        });
        Assert.All(
            TrickRules.All.Select(trick => trick.PerkId).OfType<int>(), perk => Assert.True(PerkIds.IsForSale(Catalog.Perks[perk])));
    }

    [Fact]
    public void AFirstPick_IsFromThreeFamilies_WithoutMasters()
    {
        var seen = new HashSet<TrickId>();
        for (var seed = 0; seed < 200; seed++)
        {
            var offer = Offer(seed);
            Assert.Equal(TrickRules.Offered, offer.Count);
            Assert.Equal(TrickRules.Offered, offer.Select(Family).Distinct().Count());
            Assert.DoesNotContain(offer, trick => TrickRules.Of(trick).IsMaster);
            Assert.Equal(offer, Offer(seed));
            seen.UnionWith(offer);
        }

        Assert.Equal(TrickRules.All.Where(trick => !trick.IsMaster).Select(trick => trick.Id).Order(), seen.Order());
    }

    [Fact]
    public void LaterPicks_FollowTheFirstFamily_AndBringItsMaster()
    {
        for (var seed = 0; seed < 100; seed++)
        {
            Assert.Contains(Offer(seed, TrickId.QUICK_FEET, TrickId.GOLD_NOSE), trick => Family(trick) == TrickFamily.RACKET);

            var master = Offer(seed, TrickId.QUICK_FEET, TrickId.GOLD_NOSE, TrickId.STRONG_BACK);
            Assert.Contains(TrickId.BOTTOMLESS, master);
            Assert.Contains(master, trick => Family(trick) == TrickFamily.RACKET);

            Assert.DoesNotContain(TrickId.BOTTOMLESS, Offer(seed, TrickId.GOLD_NOSE, TrickId.STRONG_BACK, TrickId.BOTTOMLESS));
        }
    }

    [Fact]
    public void AnOffer_NeverRepeatsWhatIsHeld_AndShrinksWhenLittleIsLeft()
    {
        var random = new RandomStream(1, "test");
        TrickId[] held = [TrickId.PAPER_SKIN];

        Assert.Equal(
            [TrickId.STOLEN_MAP, TrickId.PLAY_POSSUM],
            TrickRules.Offer(random, held, new HashSet<TrickId> { TrickId.PAPER_SKIN, TrickId.STOLEN_MAP, TrickId.PLAY_POSSUM }).Order());
        Assert.Empty(TrickRules.Offer(random, held, held.ToHashSet()));
        Assert.Equal(5, TrickRules.Offer(random, held, Everything, 5).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => TrickRules.Offer(random, held, Everything, 0));
    }

    [Fact]
    public void ATrip_HasOnePickAtTheStart_AndOneAtEachStaircase()
    {
        var campaign = Game();
        Assert.Empty(campaign.TrickOffer);
        Assert.False(campaign.PickTrick(TrickId.QUICK_FEET));
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var changes = 0;
        campaign.Changed += () => changes++;

        var picked = new List<TrickId>();
        for (var floor = 1; floor <= 3; floor++)
        {
            var offer = campaign.TrickOffer;
            Assert.Equal(offer, Reload(campaign).TrickOffer);
            Assert.False(campaign.PickTrick(Everything.Except(offer).First()));
            Assert.Equal(floor - 1, changes);

            Assert.True(campaign.PickTrick(offer[1]));
            picked.Add(offer[1]);
            Assert.Empty(campaign.TrickOffer);
            Assert.False(campaign.PickTrick(offer[0]));
            Assert.Equal(picked, Reload(campaign).Run!.Perks.Tricks);
            changes = floor;
            if (floor < 3)
            {
                campaign.Leave(FloorExit.DOWN, Tax);
                changes = floor;
            }
        }

        Assert.Equal(3, campaign.Run!.FloorOfTrip);
    }

    [Fact]
    public void Offers_SkipWhatAGoblinCannotUse()
    {
        var campaign = Game(perks: [PerkIds.ShoulderCharge, PerkIds.GreedMomentum]);
        campaign.Equip(GoblinVariantId.HOARDER, [PerkIds.ShoulderCharge]);
        Assert.False(campaign.CanUse(GoblinVariantId.HOARDER, TrickId.SHOULDER_CHARGE)); // it wears the perk
        Assert.True(campaign.CanUse(GoblinVariantId.HOARDER, TrickId.GREED_MOMENTUM)); // bought, but not worn
        Assert.True(campaign.CanUse(GoblinVariantId.SNEAK, TrickId.SHOULDER_CHARGE));
        Assert.True(campaign.CanUse(GoblinVariantId.SNEAK, TrickId.VENT_GREMLIN));
        Assert.False(campaign.CanUse(GoblinVariantId.HOBGOBLIN, TrickId.VENT_GREMLIN)); // too big for vents

        for (var seed = 0; seed < 60; seed++)
        {
            var trip = Game(perks: [PerkIds.ShoulderCharge]);
            trip.Equip(GoblinVariantId.HOARDER, [PerkIds.ShoulderCharge]);
            trip.StartRun(GoblinVariantId.HOARDER, 1, seed);
            Assert.DoesNotContain(TrickId.SHOULDER_CHARGE, trip.TrickOffer);
        }
    }

    [Fact]
    public void ABorrowedPerk_WorksLikeTheRealOne_WithoutASlot()
    {
        var run = Trip(TrickId.GREED_MOMENTUM).Run!;

        Assert.True(run.Perks.Has(PerkIds.GreedMomentum));
        Assert.True(run.Perks.GreedSpeedMult(500) > 1);
        Assert.Empty(run.Perks.Equipped);
        Assert.False(run.Perks.Has(PerkIds.PlayPossum));
    }

    [Fact]
    public void ThirdFloors_KeepAStreak_FromWhichOneTrickGoesAlong()
    {
        var campaign = Trip(TrickId.QUICK_FEET, TrickId.STRONG_BACK, TrickId.GOLD_NOSE);
        campaign.Leave(FloorExit.DOWN, Tax);
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal(RunEnd.FINISHED, campaign.Leave(FloorExit.HOME, Tax)!.End);

        campaign = Reload(campaign);
        Assert.Equal([TrickId.QUICK_FEET, TrickId.STRONG_BACK, TrickId.GOLD_NOSE], campaign.Streak);
        Assert.Equal(TrickId.GOLD_NOSE, campaign.KeptTrick);
        Assert.Throws<ArgumentException>(() => campaign.KeepTrick(TrickId.SLIPPERY));
        campaign.KeepTrick(TrickId.STRONG_BACK);

        campaign = Reload(campaign);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        Assert.Throws<InvalidOperationException>(() => campaign.KeepTrick(TrickId.STRONG_BACK));
        Assert.Equal([TrickId.STRONG_BACK], campaign.Run!.Perks.Tricks);
        Assert.Empty(campaign.Streak);
        Assert.Null(campaign.KeptTrick);
        Assert.Contains(campaign.TrickOffer, trick => Family(trick) == TrickFamily.GREED);

        // Coming home early, or being caught, keeps nothing.
        campaign.Leave(FloorExit.HOME, Tax);
        Assert.Empty(campaign.Streak);
    }

    [Fact]
    public void AKeptTrickThatAGoblinCannotUse_WaitsForAnother()
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 1, [], null)
            {
                Streak = [TrickId.VENT_GREMLIN], KeptTrick = TrickId.VENT_GREMLIN, Unlocked = [.. Catalog.GoblinVariants.Keys],
            },
            Catalog,
            Balance);

        Assert.Empty(campaign.StartRun(GoblinVariantId.HOBGOBLIN, 1, 1).Perks.Tricks);
        campaign.GetCaught(Tax);
        Assert.Equal(TrickId.VENT_GREMLIN, campaign.KeptTrick);
        Assert.Equal([TrickId.VENT_GREMLIN], campaign.StartRun(GoblinVariantId.SNEAK, 1, 1).Perks.Tricks);
    }

    [Fact]
    public void PaperSkin_HalvesHealth_AndPaysHalfAsMuchAgain()
    {
        var plain = Trip();
        var paper = Trip(TrickId.PAPER_SKIN);
        var full = plain.Run!.Hp;
        Assert.Equal((int)Math.Ceiling(full / 2.0), paper.Run!.Perks.HpMax);
        TakeOk(paper.Run, new ItemInstance("draught", SupplyIds.HealingDraught), 3);
        Assert.False(paper.Run.CanConsume("draught")); // nothing to heal
        paper.Run.Give("draught");

        var ordinary = Home(plain);
        var better = Home(paper);
        Assert.Equal(0, ordinary.BonusGP);
        Assert.Equal(ordinary.NetGP / 2, better.BonusGP);
        Assert.Equal(ordinary.NetGP + better.BonusGP, better.NetGP);
        Assert.Equal(better.NetGP, better.Xp.Loot);
        Assert.Equal(better.BonusGP, paper.GoldGP);
        Assert.True(better.HeatGained > ordinary.HeatGained);

        static RunResult Home(Campaign campaign)
        {
            TakeOk(campaign.Run!, new ItemInstance("a", Hammer));
            return campaign.Leave(FloorExit.HOME, Tax)!;
        }
    }

    [Fact]
    public void LearningPaperSkin_KeepsTheShareOfHealth()
    {
        for (var seed = 0; ; seed++)
        {
            Assert.True(seed < 100);
            var campaign = Game();
            var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, seed);
            if (!campaign.TrickOffer.Contains(TrickId.PAPER_SKIN))
            {
                continue;
            }

            var full = run.Hp;
            campaign.Hurt(full / 2, Tax);
            Assert.True(campaign.PickTrick(TrickId.PAPER_SKIN));
            Assert.InRange(run.Hp, full / 4, (full / 4) + 1);
            return;
        }
    }

    [Fact]
    public void StrongBack_CarriesMore_AndBottomless_NeverTears()
    {
        var plain = Trip().Run!.Perks;
        var strong = Trip(TrickId.STRONG_BACK).Run!.Perks;
        Assert.Equal(plain.SafeLoadKg * 1.4, strong.SafeLoadKg, 9);
        Assert.Equal((1, 2), (plain.SprintDrainMult, strong.SprintDrainMult));
        Assert.False(strong.CarriesAnything);

        var bottomless = Trip(TrickId.BOTTOMLESS).Run!.Perks;
        Assert.True(bottomless.CarriesAnything);
        Assert.Equal(0.5, bottomless.NoiseMult);

        var feet = Trip(TrickId.QUICK_FEET).Run!.Perks;
        Assert.Equal((1.25, 1.25), (feet.SpeedMult, feet.NoiseMult));
        Assert.Equal((1, 1), (plain.SpeedMult, plain.NoiseMult));
    }

    [Fact]
    public void TheXpForOverpacking_CountsTheStrongBacksOwnLimit()
    {
        Assert.True(Home().Overload > 0);
        Assert.Equal(0, Home(TrickId.STRONG_BACK).Overload);
        Assert.True(Home(TrickId.BOTTOMLESS).Overload > 0);

        static EarnedXp Home(params TrickId[] tricks)
        {
            // Two hammers are 11.6 kg, on a Sneak whose safe load is 9, or 12.6 with a strong back.
            var campaign = Trip(tricks);
            TakeOk(campaign.Run!, new ItemInstance("a", Hammer));
            TakeOk(campaign.Run!, new ItemInstance("b", Hammer), 2);
            return campaign.Leave(FloorExit.HOME, Tax, 9)!.Xp;
        }
    }

    [Fact]
    public void Slippery_SavesTheGoblinOnce()
    {
        var campaign = Trip(TrickId.SLIPPERY);
        Assert.Null(campaign.Hurt(1000, Tax));
        Assert.Equal((25, true), (campaign.Run!.Hp, campaign.Run.Slipped));

        campaign = Reload(campaign);
        Assert.True(campaign.Run!.Slipped);
        Assert.Equal(RunEnd.CAUGHT, campaign.Hurt(1000, Tax)!.End);

        // Half health leaves less room.
        campaign = Trip(TrickId.SLIPPERY, TrickId.PAPER_SKIN);
        campaign.Hurt(1000, Tax);
        Assert.Equal(Math.Min(25, campaign.Run!.Perks.HpMax), campaign.Run.Hp);
    }

    [Fact]
    public void SmashedThings_LieBroken_AndBrokenOnesAreGone()
    {
        var run = Trip().Run!;
        TakeOk(run, new ItemInstance("a", Dagger));
        Assert.True(run.Smash("a", Tile));
        var dropped = Assert.Single(run.Dropped);
        Assert.Equal((ConditionTier.SHATTERED, Tile), (dropped.Item.Condition, dropped.Tile));

        TakeOk(run, new ItemInstance("b", Dagger) { Condition = ConditionTier.SHATTERED });
        Assert.True(run.Smash("b", Tile));
        TakeOk(run, new ItemInstance("c", SupplyIds.HealingDraught));
        Assert.True(run.Smash("c", Tile));
        Assert.Single(run.Dropped);
        Assert.Empty(run.Sack.Items);
    }

    [Fact]
    public void BrokenStates_AreRejected()
    {
        var home = Game().ToState();
        var trip = Trip(TrickId.SLIPPERY).ToState();
        CampaignState[] bad =
        [
            home with { Streak = null! },
            home with { Streak = [TrickId.SLIPPERY] },
            home with { KeptTrick = TrickId.SLIPPERY },
            home with { Streak = [TrickId.SLIPPERY], KeptTrick = TrickId.GOLD_NOSE },
            home with { Streak = [TrickId.SLIPPERY, TrickId.SLIPPERY], KeptTrick = TrickId.SLIPPERY },
            home with { Streak = [(TrickId)99], KeptTrick = (TrickId)99 },
            trip with { Run = trip.Run! with { Tricks = null! } },
            trip with { Run = trip.Run! with { Tricks = [(TrickId)99] } },
            trip with { Run = trip.Run! with { PicksLeft = -1 } },
            trip with { Run = trip.Run! with { Picked = -1 } },
        ];
        Assert.All(bad, broken => Assert.Throws<DataValidationException>(() => new Campaign(broken, Catalog, Balance)));
        _ = new Campaign(trip, Catalog, Balance);
    }

    private static IReadOnlyList<TrickId> Offer(int seed, params TrickId[] held) =>
        TrickRules.Offer(new RandomStream(seed, "test"), held, Everything);

    private static TrickFamily Family(TrickId trick) => TrickRules.Of(trick).Family;

    private static Campaign Game(params int[] perks) => new(new CampaignState(0, 0, 0, 1, [], null)
    {
        Perks = perks, Unlocked = [.. Catalog.GoblinVariants.Keys],
    }, Catalog, Balance);

    /// <summary>A Sneak on Floor 1 that holds these tricks and has none left to pick.</summary>
    private static Campaign Trip(params TrickId[] tricks)
    {
        var campaign = Game();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var state = campaign.ToState();
        var hp = new GoblinPerks(Catalog.GoblinVariants[GoblinVariantId.SNEAK], [], Catalog.Perks, Balance, tricks).HpMax;
        return new Campaign(state with { Run = state.Run! with { Tricks = tricks, PicksLeft = 0, Hp = hp } }, Catalog, Balance);
    }

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static void TakeOk(Run run, ItemInstance item, int x = 0) =>
        Assert.Equal(SackResult.OK, run.Take(item, SackArea.MAIN, new GridPoint(x, 0), 0));
}
