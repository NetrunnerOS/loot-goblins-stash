using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class ValueAndHeatTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly ValuationRules Value = new(Balance);
    private static readonly HeatRules Heat = new(Balance);

    private static LootItem Loot(string id, Func<ItemInstance, ItemInstance>? change = null)
    {
        var instance = new ItemInstance($"i{id}", id);
        return new LootItem(Catalog.Items[id], change?.Invoke(instance) ?? instance);
    }

    [Theory]
    [InlineData(ConditionTier.SHATTERED, 337.5)]
    [InlineData(ConditionTier.BATTLE_WORN, 562.5)]
    [InlineData(ConditionTier.INTACT, 750)]
    [InlineData(ConditionTier.MASTERWORK, 1012.5)]
    public void Gross_ScalesWithCondition(ConditionTier condition, double expected) =>
        Assert.Equal(expected, Value.GrossGP(Loot("020", item => item with { Condition = condition })), 9);

    [Theory]
    [InlineData(null, false, 750)]
    [InlineData(null, true, 750)]
    [InlineData(2, false, 487.5)]
    [InlineData(1, true, 1050)]
    [InlineData(2, true, 1575)]
    [InlineData(3, true, 2100)]
    public void Gross_ScalesWithAffix(int? tier, bool identified, double expected) =>
        Assert.Equal(
            expected,
            Value.GrossGP(Loot("020", item => item with { AffixTier = tier, Identified = identified })),
            9);

    [Fact]
    public void CursedItem_BestWithBarnaby_ThenPurified_ThenSyndicate()
    {
        var cursed = Loot("063");
        var purified = Loot("063", item => item with { CurseState = new CurseState(false, []) });

        Assert.Equal(54, Value.GrossGP(cursed), 9);
        Assert.Equal(252, Value.GrossGP(purified), 9);
        Assert.Equal(315, Value.BarnabyCreditGP(cursed), 9);
        Assert.Throws<ArgumentException>(() => Value.BarnabyCreditGP(purified));
        Assert.Throws<ArgumentException>(() => Value.BarnabyCreditGP(Loot("020")));
    }

    [Fact]
    public void Stacks_CoinsAtFaceValue_CountsMultiply()
    {
        Assert.Equal(120, Value.GrossGP(Loot("041", item => item with { StackUnits = 120 })), 9);
        Assert.Equal(75, Value.GrossGP(Loot("043", item => item with { StackUnits = 3 })), 9);
    }

    [Theory]
    [InlineData(false, false, false, 0.15)]
    [InlineData(true, false, false, 0.09)]
    [InlineData(false, true, false, 0.10)]
    [InlineData(true, true, false, 0.04)]
    [InlineData(true, true, true, 0.00)]
    public void TaxRate_CombinesPerkLedgerAndRebate(bool dodger, bool ledger, bool rebate, double expected) =>
        Assert.Equal(expected, Value.TaxRate(new TaxStatus(dodger, ledger, rebate)), 9);

    [Fact]
    public void InvalidLoot_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Value.GrossGP(Loot("020", i => i with { StackUnits = 2 })));
        Assert.Throws<ArgumentOutOfRangeException>(() => Value.GrossGP(Loot("043", i => i with { StackUnits = 6 })));
        Assert.Throws<ArgumentOutOfRangeException>(() => Value.GrossGP(Loot("043", i => i with { StackUnits = 0 })));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Value.GrossGP(Loot("020", i => i with { AffixTier = 4, Identified = true })));
        Assert.Throws<ArgumentException>(() => Value.GrossGP(Loot("020", i => i with { DefId = "021" })));
    }

    [Fact]
    public void WorkedExample_GreedRoyalLootAndBeingSeenAllAddHeat()
    {
        LootItem[] plain = [Loot("047"), Loot("052"), Loot("058")];
        LootItem[] royal = [Loot("020")];

        var plainValue = Value.Extract(plain, new TaxStatus());
        var royalValue = Value.Extract(royal, new TaxStatus());

        Assert.Equal(new ExtractionValue(715, 0.15, 607), plainValue);
        Assert.Equal(new ExtractionValue(750, 0.15, 637), royalValue);
        Assert.Equal(6.07, Heat.Gain(plainValue.NetGP, HeatRules.CountRoyal(plain), spotted: false), 9);
        Assert.Equal(18.37, Heat.Gain(royalValue.NetGP, HeatRules.CountRoyal(royal), spotted: false), 9);
        Assert.Equal(33.37, Heat.Gain(royalValue.NetGP, HeatRules.CountRoyal(royal), spotted: true), 9);
    }

    [Fact]
    public void UnknownRaidOutcome_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Heat.AfterRaid((RaidOutcome)99));

    [Fact]
    public void EmptyRun_HasNoValueOrHeat()
    {
        Assert.Equal(0, Value.Extract([], new TaxStatus()).NetGP);
        Assert.Equal(20, Heat.AfterExtraction(20, 0, 0, spotted: false));
    }

    [Fact]
    public void Heat_StopsAtMaximum() => Assert.Equal(100, Heat.AfterExtraction(95, 5000, 1, spotted: true));

    [Theory]
    [InlineData(RaidOutcome.TOTAL_REPEL, 0)]
    [InlineData(RaidOutcome.SUCCESSFUL_CON, 15)]
    [InlineData(RaidOutcome.SANCTUM_BREACH, 40)]
    public void Heat_AfterRaid_IsFixed(RaidOutcome outcome, double expected) =>
        Assert.Equal(expected, Heat.AfterRaid(outcome));
}
