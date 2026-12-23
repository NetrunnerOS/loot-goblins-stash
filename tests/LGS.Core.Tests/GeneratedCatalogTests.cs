using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class GeneratedCatalogTests
{
    [Fact]
    public void FullCatalog_LoadsAndMatchesGddCounts()
    {
        var bundle = CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data"));

        Assert.Equal(108, bundle.Items.Count);
        Assert.Equal(33, bundle.Perks.Count);
        Assert.Equal(10, bundle.Denizens.Count);
        Assert.Equal(5, bundle.GoblinVariants.Count);
        Assert.Equal(4, bundle.Floors.Count);

        Assert.Equal(165, bundle.GoblinVariants[GoblinVariantId.HOBGOBLIN].HpMax);
        Assert.Equal(19, bundle.GoblinVariants[GoblinVariantId.HOBGOBLIN].SafeLoadKg);
        Assert.Equal(6, bundle.GoblinVariants[GoblinVariantId.ALCHEMIST].ReagentSlots);
        Assert.Equal(0.15, bundle.Denizens[DenizenId.CRUCIBLE_OOZE].Spawn.BaseChance);
        Assert.Empty(FloorDefValidator.ValidateSet(bundle.Floors.Values));
    }

    [Fact]
    public void ItemAndCurseMultipliers_MatchBalanceRegistry()
    {
        var tuning = TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));
        var bundle = CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data"));

        foreach (var item in bundle.Items.Values)
        {
            Assert.Equal(tuning.Value("valuation.condition.shattered"), item.Condition.Shattered);
            Assert.Equal(tuning.Value("valuation.condition.battleWorn"), item.Condition.BattleWorn);
            Assert.Equal(tuning.Value("valuation.condition.intact"), item.Condition.Intact);
            Assert.Equal(tuning.Value("valuation.condition.masterwork"), item.Condition.Masterwork);
        }

        foreach (var curse in bundle.Items.Values
                     .Where(item => item.Curse is not null)
                     .Select(item => item.Curse!))
        {
            Assert.Equal(tuning.Value("valuation.affix.barnabyBarter"), curse.BarnabyMultiplier);
            Assert.Equal(tuning.Value("valuation.affix.hexWeaverPurified"), curse.HexWeaverPurifiedMultiplier);
        }

        Assert.All(
            bundle.Items.Values.Where(item => item.Tags.Contains(ItemTag.ROYAL)),
            item => Assert.Equal(tuning.Value("heat.royalTagPerItem"), (double)item.RoyalHeat!.Value));
    }

    [Fact]
    public void Variants_MatchSignedOffProfile()
    {
        var variants = CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data")).GoblinVariants;

        Assert.Equal((100, 11.0), (variants[GoblinVariantId.SNEAK].HpMax, variants[GoblinVariantId.SNEAK].SafeLoadKg));
        Assert.Equal(new GridFootprint(5, 4), variants[GoblinVariantId.SNEAK].SackGrid);
        Assert.Equal((115, 23.0), (variants[GoblinVariantId.HOARDER].HpMax, variants[GoblinVariantId.HOARDER].SafeLoadKg));
        Assert.Equal(new GridFootprint(7, 6), variants[GoblinVariantId.HOARDER].SackGrid);
        Assert.Equal((100, 13.0), (variants[GoblinVariantId.ALCHEMIST].HpMax, variants[GoblinVariantId.ALCHEMIST].SafeLoadKg));
        Assert.Equal(6, variants[GoblinVariantId.ALCHEMIST].ReagentSlots);
        Assert.Equal(1.25, variants[GoblinVariantId.PRY_RAT].StaminaRegenMult);
        Assert.Equal(GoblinUnlockKind.MILESTONE, variants[GoblinVariantId.PRY_RAT].Unlock.Kind);

        var hob = variants[GoblinVariantId.HOBGOBLIN];
        Assert.Equal((165, 19.0), (hob.HpMax, hob.SafeLoadKg));
        Assert.Equal(new GridFootprint(6, 6), hob.SackGrid);
        Assert.Equal(GoblinUnlockKind.RAID_SURVIVAL, hob.Unlock.Kind);
        Assert.False(hob.Ventilation.OneTileVents);
        Assert.Equal(1.5, hob.BaseNoiseBonusM);
        Assert.Equal(0.70, hob.Stance.CrouchNoiseMult);
        Assert.Equal(0.75, hob.Stance.VisibilityCrouch);
        Assert.Equal(1.35, hob.Stance.VisibilityStand);
        Assert.Equal(0.65, hob.BribeCostMultiplier);
    }

    [Fact]
    public void TwelveFloors_ChangeThemeEveryThree()
    {
        var bundle = CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data"));
        var floors = Enumerable.Range(1, FloorDef.FloorCount).ToArray();
        var themes = floors.Select(floor => bundle.ThemeOf(floor)!).ToArray();

        Assert.Equal(floors.Select(floor => (FloorId)((floor - 1) / 3)), themes.Select(theme => theme.Id));
        Assert.Equal([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 5], floors.Select(floor => themes[floor - 1].HeroLevelOn(floor)));
        Assert.Equal([532, 1315, 2098, 2882], themes.Select(theme => theme.LootBudgetGP).Distinct());
        Assert.Null(bundle.ThemeOf(0));
        Assert.Null(bundle.ThemeOf(13));
        Assert.Equal([3], bundle.Denizens[DenizenId.SUMP_WARDEN_MURK].Spawn.GuaranteedFloors!);
        Assert.Equal([9], bundle.Denizens[DenizenId.HEX_WEAVER].Spawn.GuaranteedFloors!);
    }

    [Fact]
    public void EveryDenizen_HasARoomOnEachFloorItLivesOn()
    {
        var bundle = CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data"));
        var lairs = bundle.Floors.Values.SelectMany(floor => floor.SpecialistLairs).ToHashSet();

        // Rooms that are nobody's lair on any floor, such as SKIRMISH, can appear anywhere.
        var homeless =
            from denizen in bundle.Denizens.Values
            from floor in denizen.Habitats
            where !denizen.RoomArchetypes.Any(room =>
                !lairs.Contains(room) || bundle.Floors[floor].SpecialistLairs.Contains(room))
            select $"{denizen.Id} on {floor}";

        Assert.Empty(homeless);
    }
}
