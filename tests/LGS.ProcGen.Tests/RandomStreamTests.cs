using LGS.Core.Determinism;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class RandomStreamTests
{
    [Fact]
    public void FreshSeeds_DoNotRepeat()
    {
        var seeds = Enumerable.Range(0, Seeds).Select(_ => RandomStream.FreshSeed()).ToArray();

        Assert.Equal(Seeds, seeds.Distinct().Count());
        Assert.All(seeds, seed => Assert.InRange(seed, 0, 999_999_999_999));
    }

    [Fact]
    public void RandomStream_IsFrozen_SoOldSeedsKeepWorking()
    {
        var stream = new RandomStream(42, "test");

        Assert.Equal(ExpectedRolls, Enumerable.Range(0, 5).Select(_ => stream.Next(1, 1000)));
        Assert.NotEqual(
            new RandomStream(42, "test").NextDouble(),
            new RandomStream(42, "other").NextDouble());
    }

    [Fact]
    public void RandomStream_CoversItsWholeRangeEvenly()
    {
        var stream = new RandomStream(7, "range");
        var counts = Enumerable.Range(0, 60_000).GroupBy(_ => stream.Next(-2, 3)).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal([-2, -1, 0, 1, 2, 3], counts.Keys.Order());
        Assert.All(counts.Values, count => Assert.InRange(count, 9_500, 10_500));
        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Next(2, 1));
    }

    private static readonly int[] ExpectedRolls = [800, 932, 773, 485, 508];
}
