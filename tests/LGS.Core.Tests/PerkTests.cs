using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>What perks change in the sack, at Barnaby's and for curses. The rest is tested with the goblins and heroes.</summary>
public sealed class PerkTests
{
    private const string Dagger = "002"; // 0.5 kg, clink 1
    private const string Breastplate = "034"; // 2 x 3, 7.5 kg, clink 5
    private const string Cloak = "021"; // cloth, 2 x 2, 1.1 kg
    private const string Hood = "037"; // cloth, 1 x 1, 0.3 kg
    private const string Ring = "046"; // fits the pocket
    private const string RepairKit = "100";
    private const string Potion = "079"; // 1 x 1
    private const string Hourglass = "068"; // hurts 10 every 60 s
    private const string Crown = "076"; // hurts 1 every 15 s

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    [Fact]
    public void WithoutPerks_NothingIsDifferent()
    {
        var perks = Perks(GoblinVariantId.HOARDER);

        Assert.Equal((1.0, null, new GridFootprint(2, 1)), (perks.NewSack, perks.TearThresholdL, perks.SecretPocket));
        Assert.All(
            [
                perks.PaddedMetalMult, perks.CrouchSpeedMult, perks.VentSpeedMult, perks.GreedSpeedMult(5000),
                perks.StripTimeMult, perks.ShadowSightMult, perks.CursedCreditMult, perks.CursePace,
            ],
            mult => Assert.Equal(1, mult));
        Assert.Equal((8.0, 20.0, 3, 10.0), (perks.CallSeconds, perks.BellM, perks.ShopStock, perks.CurseDamage(10)));
    }

    [Fact]
    public void TheSneak_StartsFasterWhenCrouched_AndStripsBodiesFaster()
    {
        var perks = Perks(GoblinVariantId.SNEAK);

        Assert.Equal((1.2, 0.75), (perks.CrouchSpeedMult, perks.StripTimeMult));
        Assert.Equal(0.35, Perks(GoblinVariantId.SNEAK, 3).ShadowSightMult);
    }

    [Theory]
    [InlineData(99, 1)]
    [InlineData(100, 1.015)]
    [InlineData(1000, 1.15)]
    [InlineData(1500, 1.225)]
    [InlineData(9000, 1.225)]
    public void GreedMomentum_GrowsWithEveryHundredGold_UpToALimit(int netGP, double expected) =>
        Assert.Equal(expected, Perks(GoblinVariantId.HOARDER, PerkIds.GreedMomentum).GreedSpeedMult(netGP), 9);

    [Fact]
    public void PackRatGeometry_MakesMetalNextToClothLighter()
    {
        var sack = Carry(GoblinVariantId.HOARDER, PerkIds.PackRatGeometry).Sack;
        Place(sack, "plate", Breastplate, 0, 0);
        Assert.Equal(7.5, sack.CarriedKg, 9);

        // A corner is not enough. A second cloth next to the same metal changes nothing.
        Place(sack, "corner", Hood, 2, 3);
        Assert.Equal(7.8, sack.CarriedKg, 9);
        Place(sack, "beside", Hood, 2, 0);
        Assert.Equal(6.75 + 0.6, sack.CarriedKg, 9);
        Place(sack, "below", Cloak, 0, 3);
        Assert.Equal(6.75 + 0.6 + 1.1, sack.CarriedKg, 9);
    }

    [Fact]
    public void PackRatGeometry_IsOnlyForMetal_AndOnlyWithinTheSamePartOfTheSack()
    {
        var sack = Carry(GoblinVariantId.HOARDER, PerkIds.PackRatGeometry).Sack;
        Place(sack, "dagger", Dagger, 0, 0, SackArea.SECRET_POCKET);
        Place(sack, "ring", Ring, 1, 1);
        Place(sack, "hood", Hood, 1, 0);

        Assert.Equal(0.5 + 0.1 + 0.3, sack.CarriedKg, 9);

        Place(sack, "second", Dagger, 2, 0);
        Assert.Equal(0.5 + 0.1 + 0.3 + 0.45, sack.CarriedKg, 9);
    }

    [Fact]
    public void DoubleStitchedGussets_StartStronger_AndTearLater()
    {
        var rules = new SeamTearRules(Balance);
        var run = Carry(GoblinVariantId.HOARDER, 9);
        Assert.Equal(1.5, run.SackDurability);
        Assert.False(rules.IsAtRisk(1.5, run.Perks.TearThresholdL));
        Assert.True(rules.IsAtRisk(1.51, run.Perks.TearThresholdL));

        for (var i = 0; i < 40; i++)
        {
            Assert.False(run.CheckSeam(rules, 1.5, new GridPoint(1, 1)).Outcome.Torn);
        }

        while (!run.CheckSeam(rules, 1.8, new GridPoint(1, 1)).Outcome.Torn)
        {
        }

        Assert.Equal(1.3, run.SackDurability, 9);
        Place(run.Sack, "kit", RepairKit, 0, 0);
        run.MendSack("kit", 0.45);
        Assert.Equal(1.5, run.SackDurability);
    }

    [Fact]
    public void BiggerPocket_AndPotionSlots_AreStillFullAfterReloading()
    {
        var campaign = Start(GoblinVariantId.HOARDER, 11);
        for (var i = 0; i < 4; i++)
        {
            Take(campaign.Run!, $"ring{i}", Ring, SackArea.SECRET_POCKET, i % 2, i / 2);
        }

        Assert.Equal(4, Reload(campaign).Run!.Sack.ItemsIn(SackArea.SECRET_POCKET).Count());

        campaign = Start(GoblinVariantId.ALCHEMIST);
        for (var i = 0; i < 6; i++)
        {
            Take(campaign.Run!, $"potion{i}", Potion, SackArea.POTION_SLOTS, i, 0);
        }

        campaign = Reload(campaign);
        Assert.Equal(6, campaign.Run!.Sack.ItemsIn(SackArea.POTION_SLOTS).Count());

        // Unlike the pocket, they are lost with the sack.
        Assert.Equal(6, campaign.GetCaught(new TaxStatus()).Lost.Count);
    }

    [Fact]
    public void PotionSlots_TakeSmallPotionsOnly_AndKeepThemQuiet()
    {
        var sack = Carry(GoblinVariantId.ALCHEMIST).Sack;
        Assert.Equal(new GridFootprint(6, 1), sack.PotionGrid);
        Assert.Equal(SackResult.NOT_FOR_POTION_SLOTS, Put(Dagger, 0));
        Assert.Equal(SackResult.NOT_FOR_POTION_SLOTS, Put(RepairKit, 0));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, Put(Potion, 6));

        // Potions go there by themselves, before they take room in the sack.
        for (var i = 0; i < 6; i++)
        {
            var place = sack.FindPlace(new ItemInstance($"p{i}", Potion))!;
            Assert.Equal((SackArea.POTION_SLOTS, new GridPoint(i, 0)), (place.Area, place.Origin));
            Assert.Equal(SackResult.OK, sack.Place(new ItemInstance($"p{i}", Potion), place.Area, place.Origin, place.Rotation));
        }

        Assert.Equal(SackArea.MAIN, sack.FindPlace(new ItemInstance("p6", Potion))!.Area);
        Assert.True(Catalog.Items[Potion].Clink > 0);
        Assert.Equal(6 * Catalog.Items[Potion].WeightKg, sack.CarriedKg, 9);

        var sneak = Carry(GoblinVariantId.SNEAK).Sack;
        Assert.Equal(
            SackResult.OUT_OF_BOUNDS,
            sneak.Place(new ItemInstance("p", Potion), SackArea.POTION_SLOTS, new GridPoint(0, 0), 0));

        SackResult Put(string defId, int x) =>
            sack.Place(new ItemInstance("x", defId), SackArea.POTION_SLOTS, new GridPoint(x, 0), 0);
    }

    [Fact]
    public void CheckMove_AnswersLikeMove_AndChangesNothing()
    {
        var sack = Carry(GoblinVariantId.SNEAK).Sack;
        Place(sack, "dagger", Dagger, 0, 0);
        Place(sack, "stuck", "071", 0, 1);

        Assert.Equal(SackResult.OK, sack.CheckMove("dagger", SackArea.MAIN, new GridPoint(1, 0), 0));
        Assert.Equal(SackResult.OVERLAP, sack.CheckMove("dagger", SackArea.MAIN, new GridPoint(1, 1), 0));
        Assert.Equal(SackResult.LOCKED, sack.CheckMove("stuck", SackArea.MAIN, new GridPoint(2, 2), 0));
        Assert.Equal(new GridPoint(0, 0), sack.Items[0].Placement.Origin);
        Assert.Throws<ArgumentOutOfRangeException>(() => sack.GridOf((SackArea)9));
    }

    [Fact]
    public void BarnabysBestChum_SellsOneMoreThing_AndPaysMoreForCurses()
    {
        var plain = Shop();
        var chum = Shop(PerkIds.BarnabysChum);
        Assert.Equal(3, plain.Stock.Count);
        Assert.Equal(4, chum.Stock.Count);
        Assert.Equal(plain.Stock, chum.Stock.Take(3));
        Assert.Equal((420, 483), (plain.CreditFor("cursed"), chum.CreditFor("cursed")));

        static BarnabyShop Shop(params int[] perks)
        {
            var campaign = Start(GoblinVariantId.SNEAK, perks);
            Take(campaign.Run!, "cursed", Hourglass, SackArea.MAIN, 0, 0);
            return new BarnabyShop(campaign, Catalog, Balance);
        }
    }

    [Fact]
    public void CurseCallous_HalvesHowOftenAndHowMuchCursesHurt()
    {
        var run = Carry(GoblinVariantId.SNEAK, PerkIds.CurseCallous);
        Place(run.Sack, "hourglass", Hourglass, 0, 0);
        Place(run.Sack, "crown", Crown, 1, 0);

        Assert.Empty(run.StepCurses(29));
        Assert.Equal(("crown", 1.0), Only(run.StepCurses(1)));
        Assert.Equal(90, CurseRules.SecondsToFlip(Glass().Def, Glass().Instance, run.Perks.CursePace)!.Value, 9);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(("crown", 1.0), Only(run.StepCurses(30)));
        }

        Assert.Contains(run.StepCurses(30), curse => (curse.Item.InstanceId, curse.Amount) == ("hourglass", 5));

        SackItem Glass() => run.Sack.Items.Single(item => item.Instance.InstanceId == "hourglass");

        static (string, double) Only(IReadOnlyList<CurseEvent> curses)
        {
            var curse = Assert.Single(curses);
            Assert.Equal(CurseHappening.DAMAGE, curse.What);
            return (curse.Item.InstanceId, curse.Amount);
        }
    }

    private static GoblinPerks Perks(GoblinVariantId goblin, params int[] perks) =>
        new(Catalog.GoblinVariants[goblin], perks, Catalog.Perks, Balance);

    private static Campaign Start(GoblinVariantId goblin, params int[] perks)
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 1, [], null) { Perks = perks, Unlocked = [goblin] }, Catalog, Balance);
        campaign.Equip(goblin, perks);
        campaign.StartRun(goblin, 1, 5);
        return campaign;
    }

    private static Run Carry(GoblinVariantId goblin, params int[] perks) => Start(goblin, perks).Run!;

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static void Take(Run run, string id, string defId, SackArea area, int x, int y) =>
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance(id, defId), area, new GridPoint(x, y), 0));

    private static void Place(Sack sack, string id, string defId, int x, int y, SackArea area = SackArea.MAIN) =>
        Assert.Equal(SackResult.OK, sack.Place(new ItemInstance(id, defId), area, new GridPoint(x, y), 0));
}
