using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class HandTests
{
    private const string Shortsword = "001";
    private const string Dagger = "002";
    private const string OakBuckler = "003";
    private const string SunMace = "006";
    private const string Rapier = "009";
    private const string TowerShield = "010";
    private const string Stilettos = "011";
    private const string MithrilBuckler = "018";
    private const string AstralLongsword = "020";
    private const string SapCudgel = "107";
    private const string Plate = "034";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    private static readonly GridPoint Corner = new(0, 0);

    [Theory]
    [InlineData(Shortsword, SackArea.WEAPON_HAND)]
    [InlineData(Dagger, SackArea.WEAPON_HAND)]
    [InlineData(SunMace, SackArea.WEAPON_HAND)]
    [InlineData(Rapier, SackArea.WEAPON_HAND)]
    [InlineData(Stilettos, SackArea.WEAPON_HAND)]
    [InlineData(SapCudgel, SackArea.WEAPON_HAND)]
    [InlineData(OakBuckler, SackArea.SHIELD_HAND)]
    [InlineData(MithrilBuckler, SackArea.SHIELD_HAND)]
    public void AWeaponOrShield_GoesInItsEmptyHandFirst(string defId, SackArea hand)
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);

        Assert.Equal(new PackedPlace(hand, Corner, 0), sack.FindPlace(new ItemInstance("a", defId)));
        Assert.Equal(SackResult.OK, sack.Place(new ItemInstance("a", defId), hand, Corner, 0));

        // The next one finds that hand full.
        Assert.NotEqual(hand, sack.FindPlace(new ItemInstance("b", defId))!.Area);
    }

    [Fact]
    public void ExactlyTheItemsMadeForHim_FitInHisHands()
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);

        var usable = Catalog.Items.Values
            .Where(def => sack.FindPlace(new ItemInstance("a", def.Id)) is { Area: SackArea.WEAPON_HAND or SackArea.SHIELD_HAND })
            .Select(def => def.Id).Order(StringComparer.Ordinal);

        Assert.Equal([Shortsword, Dagger, OakBuckler, SunMace, Rapier, Stilettos, MithrilBuckler, SapCudgel], usable);
    }

    [Theory]
    [InlineData(OakBuckler, SackArea.WEAPON_HAND)]
    [InlineData(Dagger, SackArea.SHIELD_HAND)]
    [InlineData(TowerShield, SackArea.SHIELD_HAND)]
    [InlineData(AstralLongsword, SackArea.WEAPON_HAND)]
    [InlineData(Plate, SackArea.WEAPON_HAND)]
    public void AnythingElse_IsRefused(string defId, SackArea hand) =>
        Assert.Equal(
            SackResult.NOT_FOR_HAND,
            SackOf(GoblinVariantId.HOBGOBLIN).Place(new ItemInstance("a", defId), hand, Corner, 0));

    [Theory]
    [InlineData(GoblinVariantId.SNEAK)]
    [InlineData(GoblinVariantId.HOARDER)]
    [InlineData(GoblinVariantId.ALCHEMIST)]
    [InlineData(GoblinVariantId.PRY_RAT)]
    public void OtherGoblins_HoldNothing(GoblinVariantId goblin)
    {
        var sack = SackOf(goblin);

        Assert.Equal(0, sack.GridOf(SackArea.WEAPON_HAND).Cells + sack.GridOf(SackArea.SHIELD_HAND).Cells);
        Assert.Equal(SackResult.OUT_OF_BOUNDS, sack.Place(new ItemInstance("a", Dagger), SackArea.WEAPON_HAND, Corner, 0));
        Assert.Equal(SackArea.SECRET_POCKET, sack.FindPlace(new ItemInstance("a", Dagger))!.Area);
    }

    [Fact]
    public void AHand_HoldsOneThing_EvenWhenThereWouldBeRoom()
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);
        sack.Place(new ItemInstance("a", Dagger), SackArea.WEAPON_HAND, Corner, 0);

        Assert.Equal(SackResult.OVERLAP, sack.Place(new ItemInstance("b", Dagger), SackArea.WEAPON_HAND, new GridPoint(0, 1), 0));
        Assert.Equal(SackResult.OK, sack.Place(new ItemInstance("b", Dagger), SackArea.MAIN, Corner, 0));
        Assert.Equal(SackResult.OVERLAP, sack.Move("b", SackArea.WEAPON_HAND, Corner, 0));
        Assert.Equal(SackResult.OK, sack.Move("a", SackArea.WEAPON_HAND, new GridPoint(0, 1), 0));
    }

    [Fact]
    public void WhatIsHeld_Weighs_ButNeitherSpillsNorTakesRoom()
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);
        sack.Place(new ItemInstance("mace", SunMace), SackArea.WEAPON_HAND, Corner, 0);
        sack.Place(new ItemInstance("shield", OakBuckler), SackArea.SHIELD_HAND, Corner, 0);

        Assert.Equal(6.0, sack.CarriedKg, 6);
        Assert.Empty(sack.CanSpill);
        Assert.Equal(0, sack.SharpPenalty);
        Assert.Empty(sack.ItemsIn(SackArea.MAIN));
    }

    [Fact]
    public void WhatIsHeld_ClinksUnlessItIsWrapped()
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);
        sack.Place(new ItemInstance("sword", Shortsword), SackArea.MAIN, Corner, 0);
        sack.Place(new ItemInstance("mace", SunMace), SackArea.WEAPON_HAND, Corner, 0);
        sack.Place(new ItemInstance("shield", OakBuckler) { Wrap = ItemWrap.GOSSAMER_SILK }, SackArea.SHIELD_HAND, Corner, 0);

        var report = new SackContactResolver(Balance).Resolve(sack);

        Assert.Equal(2 + 3, report.TotalClink);
        Assert.Empty(report.UnpaddedContacts);
    }

    [Fact]
    public void WhatIsHeld_IsSavedAndLoaded()
    {
        var campaign = Out([new("m", SunMace), new("b", OakBuckler), new("d", Dagger)]);

        var loaded = new Campaign(campaign.ToState(), Catalog, Balance);

        Assert.Equal(
            [("m", SackArea.WEAPON_HAND), ("b", SackArea.SHIELD_HAND), ("d", SackArea.SECRET_POCKET)],
            loaded.Run!.Sack.Items.Select(item => (item.Instance.InstanceId, item.Area)));
    }

    [Fact]
    public void AnOlderSave_KeepsItsWeaponsInTheSack()
    {
        var state = Out([new("m", SunMace)]).ToState();
        var older = state with { Run = state.Run! with { Carried = [.. state.Run.Carried.Select(item => item with { InHand = false })] } };

        var item = Assert.Single(new Campaign(older, Catalog, Balance).Run!.Sack.Items);

        Assert.Equal(SackArea.MAIN, item.Area);
    }

    [Fact]
    public void ASave_WithSomethingElseInHand_IsRefused()
    {
        var state = Out([new("p", Plate)]).ToState();
        var broken = state with { Run = state.Run! with { Carried = [.. state.Run.Carried.Select(item => item with { InHand = true })] } };

        Assert.ThrowsAny<Exception>(() => new Campaign(broken, Catalog, Balance));
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    public void BeingCaught_LosesWhatIsHeld(bool caught, int home)
    {
        var campaign = Out([new("m", SunMace), new("b", OakBuckler), new("d", Dagger)]);

        if (caught)
        {
            campaign.Hurt(1000, new TaxStatus());
        }
        else
        {
            campaign.Leave(FloorExit.HOME, new TaxStatus());
        }

        Assert.Equal(home, campaign.Stash.Count);
    }

    [Fact]
    public void LootTakenFromAHero_GoesInAnEmptyHand()
    {
        var run = Out([]).Run!;

        run.TakeFromHero(new ItemInstance("c", SapCudgel), Corner);

        Assert.Equal(SackArea.WEAPON_HAND, Assert.Single(run.Sack.Items).Area);
    }

    [Theory]
    [InlineData(null, 12, false, 0)]
    [InlineData(Dagger, 12, false, 10)]
    [InlineData(Shortsword, 12, false, 15)]
    [InlineData(Stilettos, 12, false, 20)]
    [InlineData(Rapier, 12, false, 25)]
    [InlineData(SunMace, 18, false, 0)]
    [InlineData(SapCudgel, 26, true, 0)]
    public void Weapons_ChangeTheKnockOutOrCut(string? defId, double seconds, bool fellsVanguard, int cut)
    {
        var gear = Holding(defId);

        Assert.Equal((seconds, fellsVanguard, cut), (gear.KnockOutSeconds, gear.FellsVanguard, gear.CutDamage));
        Assert.Equal((0.4, false, 0), (gear.ParryWindowSeconds, gear.StopsBolts, gear.BoltDamage));
    }

    [Theory]
    [InlineData(OakBuckler, 0.6, 0)]
    [InlineData(MithrilBuckler, 0.8, 25)]
    public void Shields_ChangeTheParry(string defId, double window, int bolt)
    {
        var gear = Holding(defId);

        Assert.Equal((window, true, bolt), (gear.ParryWindowSeconds, gear.StopsBolts, gear.BoltDamage));
        Assert.Equal((12.0, false, 0), (gear.KnockOutSeconds, gear.FellsVanguard, gear.CutDamage));
    }

    [Fact]
    public void AWeaponInTheSack_DoesNothing()
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);
        sack.Place(new ItemInstance("a", SapCudgel), SackArea.MAIN, Corner, 0);

        Assert.Equal(12, new HandRules(Balance).Gear(sack).KnockOutSeconds);
    }

    [Fact]
    public void EveryItemMadeForHisHands_ChangesSomething()
    {
        var empty = Holding(null);

        Assert.All(
            Catalog.Items.Values.Where(def => def.Tags.Contains(ItemTag.HOBGOBLIN_COMBAT)),
            def => Assert.NotEqual(empty, Holding(def.Id)));
    }

    private static HandGear Holding(string? defId)
    {
        var sack = SackOf(GoblinVariantId.HOBGOBLIN);
        if (defId is not null)
        {
            var place = sack.FindPlace(new ItemInstance("a", defId))!;
            sack.Place(new ItemInstance("a", defId), place.Area, place.Origin, place.Rotation);
        }

        return new HandRules(Balance).Gear(sack);
    }

    private static Sack SackOf(GoblinVariantId goblin) => new(Catalog.GoblinVariants[goblin], Catalog.Items);

    /// <summary>The Hobgoblin on his way, with everything packed where it fits first.</summary>
    private static Campaign Out(ItemInstance[] stash)
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 1, stash, null) { Unlocked = [GoblinVariantId.HOBGOBLIN] }, Catalog, Balance);
        var pack = campaign.FindRoom(GoblinVariantId.HOBGOBLIN, stash.Select(item => item.InstanceId));
        campaign.StartRun(GoblinVariantId.HOBGOBLIN, 1, 5, pack);
        return campaign;
    }
}
