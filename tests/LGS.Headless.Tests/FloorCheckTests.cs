using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.Headless.Tests;

public sealed class FloorCheckTests
{
    private static readonly FloorCheck Check = new(Samples.Catalog, Samples.Balance);

    /// <summary>A sample of the 10,000 seeds that <c>check 10000</c> goes through by hand.</summary>
    [Fact]
    public void EveryFloor_CanBeFinished()
    {
        var problems = Enumerable.Range(1000, 100).AsParallel()
            .SelectMany(seed => Enumerable.Range(1, FloorDef.ThemeCount).SelectMany(theme => Check.Problems(theme, seed)));

        Assert.Empty(problems);
    }

    [Fact]
    public void StairsAndLootNobodyCanReach_AreFound()
    {
        var floor = new RunGenerator(Samples.Catalog, Samples.Balance).Generate(Samples.Catalog.ThemeOf(1)!, 1)[0];
        var nowhere = new GridPoint(-50, -50);
        var broken = floor with
        {
            Population = floor.Population with { WayDown = new ExitSpot(0, nowhere) },
            Contents = floor.Contents with { Loot = [floor.Contents.Loot[0] with { Tile = nowhere }] },
        };

        var problems = new List<string>();
        Check.Check(broken, GoblinVariantId.SNEAK, problems);

        Assert.Equal(2, problems.Count);
        Assert.Contains("the SNEAK cannot reach the stairs", problems[0]);
    }
}
