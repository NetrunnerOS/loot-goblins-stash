using System.Text.Json.Nodes;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class HeroRulesTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly string BalancePath = Path.Combine(DataRoot, "tuning", "balance.json");
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(BalancePath);
    private static readonly HeroRules Rules = new(Balance);
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);

    [Theory]
    [InlineData(HeroClassId.VANGUARD, 160, 184, 256)]
    [InlineData(HeroClassId.ROGUE, 90, 104, 144)]
    [InlineData(HeroClassId.MAGE, 70, 81, 112)]
    [InlineData(HeroClassId.CLERIC, 110, 127, 176)]
    public void Health_RisesBy15PercentPerLevel(HeroClassId id, int levelOne, int levelTwo, int levelFive)
    {
        var hero = Catalog.Heroes[id];

        Assert.Equal(levelOne, Rules.MaxHealth(hero, 1));
        Assert.Equal(levelTwo, Rules.MaxHealth(hero, 2));
        Assert.Equal(levelFive, Rules.MaxHealth(hero, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.MaxHealth(hero, 0));
    }

    [Theory]
    [InlineData(HeroClassId.VANGUARD, 30, 35, 48)]
    [InlineData(HeroClassId.ROGUE, 20, 23, 32)]
    [InlineData(HeroClassId.MAGE, 25, 29, 40)]
    [InlineData(HeroClassId.CLERIC, 15, 17, 24)]
    public void HitDamage_RisesBy15PercentPerLevel(HeroClassId id, int levelOne, int levelTwo, int levelFive)
    {
        var hero = Catalog.Heroes[id];

        Assert.Equal(levelOne, Rules.HitDamage(hero, 1));
        Assert.Equal(levelTwo, Rules.HitDamage(hero, 2));
        Assert.Equal(levelFive, Rules.HitDamage(hero, 5));
    }

    [Fact]
    public void EachClass_HasItsOwnSpecial()
    {
        Assert.Equal([HeroClassId.VANGUARD], Only(hero => !hero.CanBeKnockedOver));
        Assert.Equal([HeroClassId.ROGUE], Only(hero => hero.SeesThroughPlayingDead));
        Assert.Equal([HeroClassId.ROGUE], Only(hero => hero.CutsOff));
        Assert.Equal([HeroClassId.ROGUE], Only(hero => hero.SightMult == 1.25));
        Assert.Equal([HeroClassId.MAGE], Only(hero => hero.CarriesLight));
        Assert.Equal([HeroClassId.MAGE], Only(hero => hero.HitReachM > 2));
        Assert.Equal([HeroClassId.CLERIC], Only(hero => hero.HealsAtCamp));

        static IEnumerable<HeroClassId> Only(Func<HeroClassDef, bool> special) =>
            Catalog.Heroes.Values.Where(special).Select(hero => hero.Id);
    }

    [Theory]
    [InlineData(0, 3, 1)]
    [InlineData(49.9, 3, 1)]
    [InlineData(50, 4, 1.15)]
    [InlineData(79.9, 4, 1.15)]
    [InlineData(80, 5, 1.3)]
    [InlineData(100, 5, 1.3)]
    public void Heat_RaisesHeroLevelAndVaultGold(double heat, int expectedLevel, double expectedGold)
    {
        Assert.Equal(expectedLevel, Rules.Level(3, heat));
        Assert.Equal(expectedGold, Rules.VaultGoldMultiplier(heat), 9);
    }

    [Fact]
    public void BadHeatOrLevel_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.HeatBoost(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.HeatBoost(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.Level(0, 0));

        var json = JsonNode.Parse(File.ReadAllText(BalancePath))!;
        json["constants"]!["heat.boost.firstAt"]!["value"] = 90;
        Assert.Throws<DataValidationException>(() => new HeroRules(TuningLoader.Load(json.ToJsonString())));
    }

    [Theory]
    [InlineData(0.4, 168, 0)]
    [InlineData(1.0, 160, 0)]
    [InlineData(1.1, 147.2, 0)]
    [InlineData(1.25, 128, 1)] // Only the Rogue catches up.
    [InlineData(1.3, 76, 4)] // Too heavy to sprint.
    public void Greed_DecidesWhoCanOutrunYou(double loadRatio, double expectedPct, int heroesFaster)
    {
        var sprint = new MovementRules(Balance).Sprint(new LoadRules(Balance).Evaluate(loadRatio, 1));

        Assert.Equal(3 * expectedPct / 100, sprint, 9);
        Assert.Equal(heroesFaster, Catalog.Heroes.Values.Count(hero => Rules.ChaseMetresPerSecond(hero) > sprint));
    }

    [Theory]
    [InlineData(0, ViewZone.CENTER)]
    [InlineData(30, ViewZone.CENTER)]
    [InlineData(31, ViewZone.PERIPHERAL)]
    [InlineData(90, ViewZone.PERIPHERAL)]
    [InlineData(91, ViewZone.NONE)]
    public void View_HasACentreAndEdges(double degreesOffFacing, ViewZone expected) =>
        Assert.Equal(expected, new DetectionRules(Balance).Zone(degreesOffFacing));
}
