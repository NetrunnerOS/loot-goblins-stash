using LGS.Core.Model;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>The sample floor has rooms at x 0 to 9 and 30 to 39, a corridor along rows 4 and 5, and a vent along row 1.</summary>
public sealed class WallPlanTests
{
    private const WallSide Left = WallSide.LEFT;
    private const WallSide Right = WallSide.RIGHT;

    [Fact]
    public void ARoom_HasTallWallsAtItsBack()
    {
        var plan = Sample(tile => tile.X < 10);

        Assert.All(Enumerable.Range(0, 9), y => Assert.Equal(new WallPiece(WallHeight.TALL, false, false), plan.At(new(0, y), Left)));
        Assert.All(Enumerable.Range(0, 9), x => Assert.Equal(new WallPiece(WallHeight.TALL, false, false), plan.At(new(x, 0), Right)));
        Assert.Null(plan.At(new(5, 5), Left));

        // The ends near the viewer are open.
        Assert.Equal(new WallPiece(WallHeight.TALL, false, true), plan.At(new(0, 9), Left));
        Assert.Equal(new WallPiece(WallHeight.TALL, false, true), plan.At(new(9, 0), Right));
    }

    [Fact]
    public void ACorridorWall_StepsUpWhereItNoLongerHidesTheRoom()
    {
        var plan = Sample(tile => tile.X < 20);

        Assert.Equal(new WallPiece(WallHeight.LOW, true, false), plan.At(new(10, 4), Right));
        Assert.Equal(WallHeight.LOW, plan.At(new(11, 4), Right)!.Height);
        Assert.Equal(new WallPiece(WallHeight.MID, true, false), plan.At(new(12, 4), Right));
        Assert.Equal(new WallPiece(WallHeight.TALL, true, false), plan.At(new(13, 4), Right));
    }

    [Fact]
    public void AWall_IsTallUntilThePlayerKnowsWhatIsBehindIt()
    {
        Assert.Equal(WallHeight.TALL, Sample(tile => tile.Y == 4 && tile.X is >= 10 and < 20).At(new(10, 4), Right)!.Height);
        Assert.Equal(WallHeight.LOW, Sample(_ => true).At(new(10, 4), Right)!.Height);
    }

    [Fact]
    public void Tunnels_HaveLowWalls()
    {
        var plan = Sample(_ => true);

        Assert.All(Enumerable.Range(10, 20), x => Assert.Equal(WallHeight.LOW, plan.At(new(x, 1), Right)!.Height));
    }

    [Fact]
    public void UnexploredFloor_HasNoWalls() => Assert.Null(Sample(tile => tile.X < 10).At(new(30, 0), Right));

    [Fact]
    public void GeneratedFloors_NeverHideKnownFloor()
    {
        var pillars = 0;
        foreach (var floor in from theme in Samples.Catalog.Floors.Values
                              from seed in Enumerable.Range(0, 10)
                              from floor in Samples.Generator.Generate(theme, seed)
                              select floor)
        {
            var map = new GoblinMap(floor.Dungeon, Samples.Catalog.GoblinVariants[GoblinVariantId.SNEAK].Ventilation, 1.2, true);
            var plan = new WallPlan(map, map.Tiles.ToHashSet());
            foreach (var tile in map.Tiles)
            {
                Check(plan, map, tile, Left, tile with { X = tile.X - 1 }, tile with { X = tile.X - 2, Y = tile.Y - 1 });
                Check(plan, map, tile, Right, tile with { Y = tile.Y - 1 }, tile with { X = tile.X - 1, Y = tile.Y - 2 });
                pillars += plan.IsPillar(tile with { X = tile.X + 1 }) ? 1 : 0;
            }
        }

        Assert.True(pillars > 0);

        static void Check(WallPlan plan, GoblinMap map, GridPoint tile, WallSide side, GridPoint next, GridPoint behind)
        {
            var wall = plan.At(tile, side);
            Assert.Equal(plan.IsWall(next), wall is not null);
            if (wall?.Height is WallHeight.TALL or WallHeight.MID)
            {
                Assert.False(map.IsOpen(tile with { X = tile.X - 1, Y = tile.Y - 1 }) || map.IsOpen(behind));
                Assert.Equal(Ground.FLOOR, map.GroundAt(WorldPoint.MiddleOf(tile)));
            }
        }
    }

    private static WallPlan Sample(Func<GridPoint, bool> explored)
    {
        var map = new GoblinMap(
            Samples.Floor().Dungeon, Samples.Catalog.GoblinVariants[GoblinVariantId.SNEAK].Ventilation, 1.2, false);
        return new WallPlan(map, map.Tiles.Where(explored).ToHashSet());
    }
}
