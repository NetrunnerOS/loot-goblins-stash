using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>What curses do to the items in a sack. How the floor reacts is tested with the goblins.</summary>
public sealed class CurseRulesTests
{
    private const string Idol = "063";
    private const string Skull = "064";
    private const string Coin = "067";
    private const string Hourglass = "068";
    private const string Mirror = "069";
    private const string Goblet = "070";
    private const string Gauntlet = "071";
    private const string Lute = "072";
    private const string Crown = "076";
    private const string Dagger = "002";
    private const string Pouch = "041";

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    [Theory]
    [InlineData(Dagger)]
    [InlineData(Mirror)]
    [InlineData(Gauntlet)]
    [InlineData(Lute)]
    public void ItemsWithoutAClock_DoNothingOverTime(string id)
    {
        var run = Carry(id);

        Assert.Empty(run.StepCurses(1000));
        Assert.Null(Only(run).Instance.CurseState);
        Assert.Null(CurseRules.SecondsToFlip(Only(run).Def, Only(run).Instance));
    }

    [Theory]
    [InlineData(Skull, 25, CurseHappening.NOISE, 8)]
    [InlineData(Crown, 15, CurseHappening.DAMAGE, 1)]
    [InlineData(Hourglass, 60, CurseHappening.DAMAGE, 10)]
    public void AClock_RunsOutAgainAndAgain(string id, double every, CurseHappening what, double amount)
    {
        var run = Carry(id);
        for (var i = 0; i < 3; i++)
        {
            Assert.Empty(run.StepCurses(every - 1));
            var happened = Assert.Single(run.StepCurses(1));
            Assert.Equal((id, what, amount), (happened.Item.DefId, happened.What, happened.Amount));
        }
    }

    [Fact]
    public void TheCoin_ScreamsOnce()
    {
        var run = Carry(Coin);

        Assert.Equal(14, Assert.Single(run.StepCurses(0.1)).Amount);
        Assert.Empty(run.StepCurses(100));
    }

    [Fact]
    public void OnlyTheLute_IsLoudWhenSprinting()
    {
        Assert.Equal(10, CurseRules.SprintNoiseM(Carry(Lute).Sack));
        Assert.Equal(0, CurseRules.SprintNoiseM(Carry(Coin).Sack));
        Assert.Equal(0, CurseRules.SprintNoiseM(Carry(Dagger).Sack));
    }

    [Fact]
    public void TheIdol_GrowsUntilItsCurseIsLifted()
    {
        var run = Carry(Idol);
        run.StepCurses(60);
        Assert.Equal(2.5, run.Sack.CarriedKg, 6);
        run.StepCurses(6000);
        Assert.Equal(10, run.Sack.CarriedKg, 6);

        run.Sack.Cleanse("c");
        Assert.Equal(2, run.Sack.CarriedKg, 6);
        Assert.Empty(run.StepCurses(6000));
    }

    [Fact]
    public void Flipping_StartsTheHourglassOver_AndTurnsAnythingElse()
    {
        var run = Carry(Hourglass);
        Assert.Equal(60, SecondsLeft());
        run.StepCurses(45);
        Assert.Equal(15, SecondsLeft());
        Assert.Equal(SackResult.OK, run.Flip("c"));
        Assert.Equal((60, 180), (SecondsLeft(), Only(run).Placement.Rotation));
        Assert.Equal(SackResult.OK, run.Flip("c"));
        Assert.Equal(0, Only(run).Placement.Rotation);

        var dagger = Carry(Dagger);
        Assert.Equal(SackResult.OK, dagger.Flip("c"));
        Assert.Equal(180, Only(dagger).Placement.Rotation);
        Assert.Equal(SackResult.LOCKED, Carry(Gauntlet).Flip("c"));

        double? SecondsLeft() => CurseRules.SecondsToFlip(Only(run).Def, Only(run).Instance);
    }

    /// <summary>The goblet covers squares (1, 1) and (1, 2).</summary>
    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(2, 2, true)]
    [InlineData(1, 0, true)]
    [InlineData(1, 3, true)]
    [InlineData(0, 0, false)]
    [InlineData(2, 3, false)]
    [InlineData(3, 1, false)]
    public void TheGoblet_EatsOnlyFromAPouchBesideIt(int x, int y, bool eats)
    {
        var run = Carry(Goblet, 1, 1);
        Assert.Equal(SackResult.OK, run.Take(Coins("p", 12), SackArea.MAIN, new GridPoint(x, y), 0));

        Assert.Equal(eats ? 1 : 0, run.StepCurses(60).Count);
        Assert.Equal(eats ? 7 : 12, run.Sack.Items.Single(item => item.Def.Id == Pouch).Instance.StackUnits);
        Assert.Equal(eats ? 10 : 0, run.Sack.Items.Single(item => item.Def.Id == Goblet).Instance.BonusGP);
    }

    [Fact]
    public void TheGoblet_EmptiesOnePouch_LeavesSmallChange_AndIgnoresOtherItems()
    {
        var run = Carry(Goblet, 1, 1);
        run.Take(new ItemInstance("d", Dagger), SackArea.MAIN, new GridPoint(2, 1), 0);
        run.Take(Coins("p", 5), SackArea.MAIN, new GridPoint(0, 1), 0);
        run.Take(Coins("q", 4), SackArea.MAIN, new GridPoint(1, 0), 0);

        Assert.Single(run.StepCurses(60));
        Assert.Empty(run.StepCurses(60));
        Assert.Equal(["c", "d", "q"], run.Sack.Items.Select(item => item.Instance.InstanceId).Order());
    }

    [Fact]
    public void GoldTheGobletAte_CountsForEveryBuyer()
    {
        var values = new ValuationRules(Balance);
        var plain = new LootItem(Catalog.Items[Goblet], new ItemInstance("c", Goblet));
        var fed = plain with { Instance = plain.Instance with { BonusGP = 30 } };

        Assert.Equal(values.GrossGP(plain) + 30, values.GrossGP(fed), 6);
        Assert.Equal(values.BarnabyCreditGP(plain) + 30, values.BarnabyCreditGP(fed), 6);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => values.GrossGP(plain with { Instance = plain.Instance with { BonusGP = -1 } }));
    }

    private static ItemInstance Coins(string id, int gold) => new(id, Pouch) { StackUnits = gold };

    private static SackItem Only(Run run) => Assert.Single(run.Sack.Items);

    /// <summary>A run with one item, called c, in the sack.</summary>
    private static Run Carry(string id, int x = 0, int y = 0)
    {
        var run = new Campaign(Catalog, Balance).StartRun(GoblinVariantId.SNEAK, 1, 5);
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("c", id), SackArea.MAIN, new GridPoint(x, y), 0));
        return run;
    }
}
