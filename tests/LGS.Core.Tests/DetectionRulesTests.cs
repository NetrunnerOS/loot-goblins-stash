using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class DetectionRulesTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly DetectionRules Rules = new(
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json")));
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly GoblinVariantDef Sneak = Catalog.GoblinVariants[GoblinVariantId.SNEAK];

    private static double Sight(int level, TileLight light, Posture posture, double distanceM) =>
        Rules.SightPerSecond(level, ViewZone.CENTER, light, DetectionRules.Visibility(Sneak, posture), distanceM);

    [Theory]
    [InlineData(1, TileLight.TORCHLIT, Posture.STAND, 6, 2.9)]
    [InlineData(1, TileLight.DIM, Posture.STAND, 4, 3.9)]
    [InlineData(1, TileLight.DIM, Posture.CROUCH, 4, 33.3)]
    [InlineData(5, TileLight.TORCHLIT, Posture.STAND, 6, 1.2)]
    [InlineData(5, TileLight.DIM, Posture.STAND, 4, 1.6)]
    [InlineData(5, TileLight.DIM, Posture.CROUCH, 4, 5.6)]
    [InlineData(5, TileLight.DARK, Posture.CROUCH, 2, 8.3)]
    public void SecondsUntilHunt_MatchAgreedPacing(
        int level, TileLight light, Posture posture, double distanceM, double expectedSeconds)
    {
        var sight = Sight(level, light, posture, distanceM);

        Assert.Equal(AlertLevel.SUSPICIOUS, Rules.Alert(Rules.Step(0, sight, expectedSeconds - 0.1)));
        Assert.Equal(AlertLevel.HUNTING, Rules.Alert(Rules.Step(0, sight, expectedSeconds + 0.1)));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 2)]
    [InlineData(5, 1.5)]
    public void ASuspiciousHero_GivesAWarning_EvenUpClose(int level, double expectedSeconds)
    {
        var sight = Sight(level, TileLight.TORCHLIT, Posture.STAND, 1);
        var toSuspicion = 40 / (sight - 12);
        var toHunt = toSuspicion + expectedSeconds;

        Assert.Equal(AlertLevel.SUSPICIOUS, Rules.Alert(Rules.StepBeforeHunt(0, sight, level, toHunt - 0.01)));
        Assert.Equal(AlertLevel.HUNTING, Rules.Alert(Rules.StepBeforeHunt(0, sight, level, toHunt + 0.01)));

        // The same in small steps as in one go.
        var meter = 0.0;
        for (var i = 0; i < 10; i++)
        {
            meter = Rules.StepBeforeHunt(meter, sight, level, 0.1);
        }

        Assert.Equal(Rules.StepBeforeHunt(0, sight, level, 1), meter, 9);
    }

    [Fact]
    public void TheWarning_LeavesFaintSightingsAlone()
    {
        Assert.Equal(Rules.Step(60, 25, 1), Rules.StepBeforeHunt(60, 25, 1, 1));
        Assert.Equal(Rules.Step(60, 0, 1), Rules.StepBeforeHunt(60, 0, 1, 1));
    }

    [Fact]
    public void CrouchingInTheDark_IsNeverNoticedByALevelOneHero()
    {
        Assert.Equal(0, Rules.Step(0, Sight(1, TileLight.DARK, Posture.CROUCH, 2), 600), 6);
        Assert.Equal(0, Rules.Step(0, Sight(1, TileLight.DARK, Posture.CROUCH, 3), 600));
    }

    [Fact]
    public void Sight_RisesWithHeroLevel()
    {
        var levelOne = Sight(1, TileLight.DIM, Posture.STAND, 4);

        Assert.Equal(37.5, levelOne, 9);
        Assert.Equal(levelOne * 1.5, Sight(3, TileLight.DIM, Posture.STAND, 4), 9);
        Assert.Equal(levelOne * 2, Sight(5, TileLight.DIM, Posture.STAND, 4), 9);
    }

    [Fact]
    public void Sight_DependsOnViewZone_AndIsCappedUpClose()
    {
        Assert.Equal(0, Rules.SightPerSecond(9, ViewZone.NONE, TileLight.TORCHLIT, 1, 0));
        Assert.Equal(15.625, Rules.SightPerSecond(1, ViewZone.PERIPHERAL, TileLight.DIM, 1, 4), 9);
        Assert.Equal(
            Sight(1, TileLight.DIM, Posture.STAND, 0.5),
            Sight(1, TileLight.DIM, Posture.STAND, 0));
    }

    [Fact]
    public void Limping_IsEasierToSeeThanStanding() =>
        Assert.True(Sight(1, TileLight.DIM, Posture.LIMP, 4) > Sight(1, TileLight.DIM, Posture.STAND, 4));

    [Fact]
    public void Hiding_DrainsTheMeter()
    {
        Assert.Equal(76, Rules.Step(100, 0, 2), 9);
        Assert.Equal(0, Rules.Step(10, 0, 5));
    }

    [Fact]
    public void Step_DoesNotDependOnFrameRate()
    {
        var sight = Sight(1, TileLight.DIM, Posture.STAND, 4);
        var meter = 0.0;
        for (var i = 0; i < 60; i++)
        {
            meter = Rules.Step(meter, sight, 1.0 / 60);
        }

        Assert.Equal(Rules.Step(0, sight, 1), meter, 9);
    }

    [Theory]
    [InlineData(1, 8, 8, false, true)]
    [InlineData(1, 8, 8.1, false, false)]
    [InlineData(1, 9, 5, true, true)]
    [InlineData(1, 9, 5.1, true, false)]
    [InlineData(5, 10, 11.9, false, true)]
    [InlineData(5, 10, 12.1, false, false)]
    [InlineData(5, 0, 0, false, false)]
    public void Hears_UsesNoiseWallsAndLevel(
        int level, double noiseM, double distanceM, bool blocked, bool expected) =>
        Assert.Equal(expected, Rules.Hears(level, noiseM, distanceM, blocked));

    [Fact]
    public void Hearing_MakesHeroSuspicious_ButNeverLowersTheMeter()
    {
        Assert.Equal(45, Rules.AfterHearing(0));
        Assert.Equal(AlertLevel.SUSPICIOUS, Rules.Alert(Rules.AfterHearing(0)));
        Assert.Equal(80, Rules.AfterHearing(80));
    }

    [Theory]
    [InlineData(39.9, AlertLevel.CALM)]
    [InlineData(40, AlertLevel.SUSPICIOUS)]
    [InlineData(99.9, AlertLevel.SUSPICIOUS)]
    [InlineData(100, AlertLevel.HUNTING)]
    public void Alert_FollowsThresholds(double meter, AlertLevel expected) =>
        Assert.Equal(expected, Rules.Alert(meter));

    [Fact]
    public void InvalidInputs_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Sight(0, TileLight.DIM, Posture.STAND, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => Sight(1, TileLight.DIM, Posture.STAND, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Hears(0, 5, 5, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Step(0, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetectionRules.Visibility(Sneak, (Posture)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.SightPerSecond(1, (ViewZone)99, TileLight.DIM, 1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.SightPerSecond(1, ViewZone.CENTER, (TileLight)99, 1, 4));
    }
}
