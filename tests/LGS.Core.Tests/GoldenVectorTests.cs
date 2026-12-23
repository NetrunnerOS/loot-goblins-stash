using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>
/// The §2.7 golden vectors from Vinny's design summary. Where the game has moved on, Vinny chose the game
/// (2026-12-23), so those vectors expect the game's value and record the design's beside it.
/// </summary>
public sealed class GoldenVectorTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly LoadRules Load = new(Balance);

    [Theory]
    [InlineData(9, 0.5, LoadTier.NIMBLE)]
    [InlineData(18, 1.0, LoadTier.STANDARD)]
    [InlineData(24.3, 1.35, LoadTier.HEAVY)]
    [InlineData(28.8, 1.6, LoadTier.SEAM_STRAIN)]
    [InlineData(28.9, 1.6056, LoadTier.PINNED)]
    public void Load_TierAtAnEighteenKiloSafeLoad(double carriedKg, double ratio, LoadTier tier)
    {
        var profile = Load.Evaluate(carriedKg, 18);

        Assert.Equal(ratio, profile.Ratio, 4);
        Assert.Equal(tier, profile.Tier);
    }

    [Fact]
    public void Load_HeavySpeedAndNoise()
    {
        Assert.Equal(72, Load.Evaluate(24.3, 18).SpeedPct, 9);
        Assert.Equal(84, Load.Evaluate(1.2, 1).SpeedPct, 9);
        Assert.Equal(7.06, Load.Evaluate(1.2, 1).BaseNoiseM, 9);
    }

    [Theory]
    [InlineData(1.50, 0.36)]
    [InlineData(1.60, 0.60)]
    public void SeamTear_NewSack(double ratio, double expected) =>
        Assert.Equal(expected, new SeamTearRules(Balance).Probability(ratio, 1), 9);

    // The design adds wear to the chance; the game multiplies by it, and never tears at or below the limit.
    [Theory]
    [InlineData(1.40, 0.80, 0.144, 0.32)]
    [InlineData(1.35, 0.00, 0.00, 0.85)]
    public void SeamTear_WornSack_FollowsTheGame(double ratio, double durability, double game, double design)
    {
        Assert.Equal(game, new SeamTearRules(Balance).Probability(ratio, durability), 9);
        Assert.NotEqual(design, game);
    }

    // The design gives 1 Heat per 250 gold, rounded down; the game gives 1 per 100, so that greed matters more.
    [Theory]
    [InlineData(1200, 1, false, 24, 16)]
    [InlineData(6500, 3, true, 100, 77)]
    public void Heat_FollowsTheGame(int gold, int royal, bool spotted, double game, double design)
    {
        Assert.Equal(game, new HeatRules(Balance).AfterExtraction(0, gold, royal, spotted), 9);
        Assert.NotEqual(design, game);
    }

    [Fact]
    public void Noise_WalkingSneak_AndCrouchingHobgoblin()
    {
        var noise = new NoiseRules(Balance);
        var load = Load.Evaluate(0.8, 1);
        var packed = new SackContactReport(6, [new("a", "b"), new("b", "c"), new("c", "d")]);

        Assert.Equal(8.25, noise.RadiusM(load, packed, Goblin(GoblinVariantId.SNEAK), Stance.WALK), 9);
        Assert.Equal(
            4.20,
            noise.RadiusM(load, new SackContactReport(0, []), Goblin(GoblinVariantId.HOBGOBLIN), Stance.CROUCH),
            9);
    }

    [Fact]
    public void Value_MasterworkTierTwoAfterTax()
    {
        var def = Catalog.Items["020"] with { BaseGP = 280 };
        var item = new ItemInstance("i1", def.Id)
        {
            Condition = ConditionTier.MASTERWORK, AffixTier = 2, Identified = true,
        };

        Assert.Equal(674, new ValuationRules(Balance).Extract([new LootItem(def, item)], new TaxStatus()).NetGP);
    }

    // The vectors have no pacing scale, so detection.kVis is divided out. They describe a level 1 hero.
    [Theory]
    [InlineData(GoblinVariantId.SNEAK, TileLight.TORCHLIT, Posture.STAND, 3, 0.373)]
    [InlineData(GoblinVariantId.SNEAK, TileLight.DIM, Posture.CROUCH, 2, 0.120)]
    [InlineData(GoblinVariantId.HOBGOBLIN, TileLight.DARK, Posture.CROUCH, 1, 0.180)]
    public void Sight_BeforeThePacingScale(
        GoblinVariantId goblin, TileLight light, Posture posture, double distanceM, double expected)
    {
        var sight = new DetectionRules(Balance).SightPerSecond(
            1, ViewZone.CENTER, light, DetectionRules.Visibility(Goblin(goblin), posture), distanceM);

        Assert.Equal(expected, sight / Balance.Value("detection.kVis"), 3);
    }

    private static GoblinVariantDef Goblin(GoblinVariantId id) => Catalog.GoblinVariants[id];
}
