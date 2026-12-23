using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>The sample floor has rooms at x 0 to 9 and 30 to 39 tiles, joined by a corridor and tunnels.</summary>
public sealed class GoblinSightTests
{
    [Fact]
    public void ARoom_IsDarkUntilTheGoblinHasBeenInIt()
    {
        var floor = Samples.Floor();
        var (campaign, goblin) = Samples.Start(floor);
        var sight = new GoblinSight(goblin, campaign.Run!, floor, Samples.Balance);
        var far = new GridPoint(35, 5);

        Assert.True(floor.Dungeon.Rooms[0].Floor.IsSubsetOf(sight.Explored));
        Assert.DoesNotContain(far, sight.Explored);

        Walk(goblin, sight, 40);
        Assert.Contains(new GridPoint(20, 5), sight.Explored);
        Assert.DoesNotContain(far, sight.Explored);

        Walk(goblin, sight, 64);
        Assert.Contains(far, sight.InSight);

        // The first room is still known, but its corners are out of sight.
        Assert.Contains(new GridPoint(0, 0), sight.Explored);
        Assert.DoesNotContain(new GridPoint(0, 0), sight.InSight);
        Assert.False(sight.CanSee(new WorldPoint(1, 1)));
    }

    [Fact]
    public void Loot_StaysWhereItWasLastSeen()
    {
        var floor = Samples.Floor(loot:
        [
            new PlacedLoot(new ItemInstance("near", "001"), 0, new GridPoint(1, 1), false),
            new PlacedLoot(new ItemInstance("far", "001"), 1, new GridPoint(35, 5), false),
        ]);
        var (campaign, goblin) = Samples.Start(floor);
        var sight = new GoblinSight(goblin, campaign.Run!, floor, Samples.Balance);
        Assert.Equal(["near"], sight.Loot.Select(loot => loot.Item.InstanceId));

        // Someone takes it while the goblin is in the other room.
        Walk(goblin, sight, 64);
        campaign.Run!.HeroTakes(new ItemInstance("near", "001"));
        sight.Look();
        Assert.Equal(["far", "near"], sight.Loot.Select(loot => loot.Item.InstanceId).Order());

        Walk(goblin, sight, 12);
        Assert.Equal(["far"], sight.Loot.Select(loot => loot.Item.InstanceId));
    }

    private static void Walk(GoblinOnFloor goblin, GoblinSight sight, double x)
    {
        for (var i = 0; i < 600 && Math.Abs(goblin.Position.X - x) > 0.3; i++)
        {
            goblin.Step(Samples.Tick, new GoblinInput(x - goblin.Position.X, 0, Stance.WALK));
            sight.Look();
        }

        Assert.InRange(goblin.Position.X, x - 0.3, x + 0.3);
    }

    [Fact]
    public void AtHome_TheGoblinSeesEverything_WhereverItIs()
    {
        var floor = Samples.Floor(loot: new PlacedLoot(new ItemInstance("gem", "059"), 1, new GridPoint(38, 8), false));
        var (campaign, goblin) = Samples.Start(floor);
        var sight = new GoblinSight(goblin, campaign.Run!, floor, Samples.Balance, watchesAll: true);
        Assert.Equal(goblin.Map.Tiles.Order(ByPlace).ToArray(), sight.Explored.Order(ByPlace).ToArray());
        Assert.Equal(sight.Explored.Count, sight.InSight.Count);
        Assert.True(sight.CanSee(new WorldPoint(70, 10)));
        Assert.Equal("gem", Assert.Single(sight.Loot).Item.InstanceId);
    }

    private static readonly Comparer<GridPoint> ByPlace = Comparer<GridPoint>.Create((a, b) => (a.X, a.Y).CompareTo((b.X, b.Y)));
}
