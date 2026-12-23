using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class CatalogSchemaTests
{
    [Fact]
    public void Perk_MatchesSchema_AndRoundTrips()
    {
        Assert.True(CatalogSchemas.Perk.IsValid(TestData.Perk));

        var perk = Deserialize<PerkDef>(TestData.Perk);

        Assert.Equal(PerkTree.HOARDER, perk.Tree);
        Assert.Equal(PerkTier.T1, perk.Tier);
        Assert.Equal(1.50, Assert.IsType<ShiftTearThresholdEffect>(Assert.Single(perk.Effects)).ToL);
    }

    [Fact]
    public void Perk_WithOutOfRangeId_IsRejected()
    {
        var invalid = TestData.Perk.Replace("\"id\": 9", "\"id\": 34", StringComparison.Ordinal);

        Assert.False(CatalogSchemas.Perk.IsValid(invalid));
    }

    [Fact]
    public void Denizen_MatchesSchema_AndRoundTrips()
    {
        Assert.True(CatalogSchemas.Denizen.IsValid(TestData.Denizen));

        var denizen = Deserialize<DenizenDef>(TestData.Denizen);

        Assert.Equal(DenizenId.SKITTER_QUEEN_VESPERA, denizen.Id);
        Assert.Equal(3, denizen.Habitats.Count);
        Assert.True(denizen.Senses.WebTremor);
        Assert.Equal([3], denizen.Spawn.GuaranteedFloors!);
        Assert.Contains("093", denizen.Bribe.Accepts);
        Assert.Empty(DenizenDefValidator.Validate(denizen));
    }

    [Fact]
    public void Denizen_WithUnknownFloor_IsRejected()
    {
        var invalid = TestData.Denizen.Replace("F1_SUNKEN_CISTERN", "F5_BOGUS", StringComparison.Ordinal);

        Assert.False(CatalogSchemas.Denizen.IsValid(invalid));
    }

    [Fact]
    public void HobgoblinVariant_MatchesSchema_AndCarriesSignedOffProfile()
    {
        Assert.True(CatalogSchemas.GoblinVariant.IsValid(TestData.Hobgoblin));

        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin);

        Assert.Equal(165, hob.HpMax);
        Assert.Equal(32, hob.SafeLoadKg);
        Assert.Equal(new GridFootprint(6, 6), hob.SackGrid);
        Assert.False(hob.Ventilation.OneTileVents);
        Assert.True(hob.Ventilation.TwoTileCulverts);
        Assert.Equal(1.5, hob.BaseNoiseBonusM);
        Assert.Equal(0.70, hob.Stance.CrouchNoiseMult);
        Assert.Equal(0.75, hob.Stance.VisibilityCrouch);
        Assert.Equal(1.35, hob.Stance.VisibilityStand);
        Assert.Equal(1.60, hob.Stance.VisibilityLimp);
        Assert.Equal(new GridFootprint(2, 1), hob.SecretPocket);
        Assert.Equal(0, hob.ReagentSlots);
        Assert.Equal(1.0, hob.StaminaRegenMult);
        Assert.Equal(0.65, hob.BribeCostMultiplier);
        Assert.Equal(GoblinUnlockKind.RAID_SURVIVAL, hob.Unlock.Kind);
        Assert.Empty(GoblinVariantDefValidator.Validate(hob));
    }

    [Fact]
    public void HobgoblinVariant_WithOneTileVents_IsRejectedByDomainValidator()
    {
        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin) with
        {
            Ventilation = new VentilationProfile(true, true),
        };

        Assert.Contains(
            GoblinVariantDefValidator.Validate(hob),
            error => error.Contains("1-tile", StringComparison.Ordinal));
    }

    [Fact]
    public void Floor_MatchesSchema_AndRoundTrips()
    {
        Assert.True(CatalogSchemas.Floor.IsValid(TestData.Floor));

        var floor = Deserialize<FloorDef>(TestData.Floor);

        Assert.Equal(FloorId.F1_SUNKEN_CISTERN, floor.Id);
        Assert.Equal(532, floor.LootBudgetGP);
        Assert.Contains(RoomArchetypeId.MURK_CANAL, floor.SpecialistLairs);
        Assert.Empty(FloorDefValidator.Validate(floor));
    }

    [Fact]
    public void Theme_KnowsItsFloorsAndHeroLevels()
    {
        var theme = Deserialize<FloorDef>(TestData.Floor);

        Assert.Equal((1, 3), (theme.FirstFloor, theme.LastFloor));
        Assert.Equal(2, theme.HeroLevelOn(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => theme.HeroLevelOn(4));
    }

    [Fact]
    public void Theme_WithTooFewRoomsOrHeroLevels_IsRejected()
    {
        var theme = Deserialize<FloorDef>(TestData.Floor);

        Assert.NotEmpty(FloorDefValidator.Validate(theme with { MinRooms = 3 }));
        Assert.NotEmpty(FloorDefValidator.Validate(theme with { MaxRooms = 3 }));
        Assert.NotEmpty(FloorDefValidator.Validate(theme with { HeroLevels = [1, 1] }));
        Assert.NotEmpty(FloorDefValidator.Validate(theme with { RoomShapes = new Dictionary<RoomShape, int>() }));
    }

    [Fact]
    public void Denizen_GuaranteedOutsideItsHabitats_IsRejected()
    {
        var denizen = Deserialize<DenizenDef>(TestData.Denizen);
        var spawn = denizen.Spawn with { GuaranteedFloors = [10] };

        Assert.NotEmpty(DenizenDefValidator.Validate(denizen with { Spawn = spawn }));
    }

    [Fact]
    public void FloorSet_WithDuplicateIndex_IsRejected()
    {
        var floor = Deserialize<FloorDef>(TestData.Floor);
        var second = floor with { Id = FloorId.F2_CLOCKWORK_RELIQUARY };

        var errors = FloorDefValidator.ValidateSet([floor, second]);

        Assert.Contains(errors, error => error.Contains("indices", StringComparison.Ordinal));
    }

    [Fact]
    public void PerkOutsideItsTreeRange_IsRejected()
    {
        Assert.Contains(
            PerkDefValidator.Validate(Perk(1, PerkTree.HOARDER)),
            error => error.Contains("range", StringComparison.Ordinal));
    }

    [Fact]
    public void CoreTierWithoutInnateUnlock_IsRejected()
    {
        var perk = new PerkDef(1, "Bad Core", PerkTree.SNEAK, PerkTier.CORE, [], new PerkUnlock(PerkUnlockKind.XP));

        Assert.Contains(
            PerkDefValidator.Validate(perk),
            error => error.Contains("CORE", StringComparison.Ordinal));
    }

    [Fact]
    public void NonPositivePerkMultiplier_IsRejected()
    {
        var perk = new PerkDef(1, "Bad Multiplier", PerkTree.SNEAK, PerkTier.T1,
            [new StripTimeMultiplierEffect(0)], new PerkUnlock(PerkUnlockKind.XP));

        Assert.Contains(
            PerkDefValidator.Validate(perk),
            error => error.Contains("STRIP_TIME_MULT", StringComparison.Ordinal));
    }

    [Fact]
    public void InnateMirror_MustMatchVariantStats()
    {
        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin);
        var mirror = Perk(29, PerkTree.HOBGOBLIN, PerkTier.CORE);

        Assert.Empty(PerkDefValidator.ValidateInnateMirror(hob, mirror));

        var bad = mirror with { Effects = [new SetSafeLoadEffect(99)] };
        Assert.Contains(
            PerkDefValidator.ValidateInnateMirror(hob, bad),
            error => error.Contains("mirror", StringComparison.Ordinal));
    }

    [Fact]
    public void PerkLoadout_AllowsExactlyFiveEquipped()
    {
        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin);
        var perks = PerkCatalog();
        var loadout = new PerkLoadout(hob.Id, hob.InnatePerkId, [23, 24, 25, 26, 27], [29, 23, 24, 25, 26, 27]);

        Assert.Empty(PerkLoadoutValidator.Validate(loadout, hob, perks));
    }

    [Fact]
    public void PerkLoadout_RejectsCrossTreePerk()
    {
        var sneak = Deserialize<GoblinVariantDef>(TestData.Hobgoblin) with
        {
            Id = GoblinVariantId.SNEAK,
            InnatePerkId = 1,
        };
        var perks = PerkCatalog();
        perks[1] = Perk(1, PerkTree.SNEAK, PerkTier.CORE);
        var loadout = new PerkLoadout(sneak.Id, sneak.InnatePerkId, [30], [1, 30]);

        Assert.Contains(
            PerkLoadoutValidator.Validate(loadout, sneak, perks),
            error => error.Contains("HOBGOBLIN", StringComparison.Ordinal));
    }

    [Fact]
    public void PerkLoadout_RejectsInnateMismatch()
    {
        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin);
        var perks = PerkCatalog();
        var loadout = new PerkLoadout(hob.Id, hob.InnatePerkId, [30, 23], [29, 30, 23]);

        Assert.Empty(PerkLoadoutValidator.Validate(loadout, hob, perks));
        Assert.Contains(
            PerkLoadoutValidator.Validate(loadout with { InnatePerkId = 1 }, hob, perks),
            error => error.Contains("innate", StringComparison.Ordinal));
    }

    [Fact]
    public void PerkLoadout_RejectsMoreThanFiveEquipped()
    {
        var hob = Deserialize<GoblinVariantDef>(TestData.Hobgoblin);
        var perks = PerkCatalog();
        var loadout = new PerkLoadout(
            hob.Id,
            hob.InnatePerkId,
            [23, 24, 25, 26, 27, 28],
            [29, 23, 24, 25, 26, 27, 28]);

        Assert.Contains(
            PerkLoadoutValidator.Validate(loadout, hob, perks),
            error => error.Contains("at most 5", StringComparison.Ordinal));
    }

    private static T Deserialize<T>(string json) =>
        Assert.IsType<T>(JsonSerializer.Deserialize<T>(json, LgsJson.Options));

    private static Dictionary<int, PerkDef> PerkCatalog() => new()
    {
        [29] = Perk(29, PerkTree.HOBGOBLIN, PerkTier.CORE),
        [30] = Perk(30, PerkTree.HOBGOBLIN),
        [23] = Perk(23, PerkTree.UNIVERSAL),
        [24] = Perk(24, PerkTree.UNIVERSAL),
        [25] = Perk(25, PerkTree.UNIVERSAL),
        [26] = Perk(26, PerkTree.UNIVERSAL),
        [27] = Perk(27, PerkTree.UNIVERSAL),
        [28] = Perk(28, PerkTree.UNIVERSAL),
    };

    private static PerkDef Perk(int id, PerkTree tree, PerkTier tier = PerkTier.T1) =>
        new(id, $"Perk {id}", tree, tier, [], new PerkUnlock(PerkUnlockKind.XP));
}
