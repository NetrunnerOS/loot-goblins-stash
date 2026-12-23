using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

public sealed class GeneratedFloorTests
{
    private const double SmallBodyM = 1.2;
    private const double HobgoblinBodyM = 3.2;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EveryItemAndExit_CanBeReached(int theme)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            foreach (var floor in Samples.Generator.Generate(Theme(theme), seed))
            {
                Check(floor, GoblinVariantId.SNEAK, SmallBodyM);
                Check(floor, GoblinVariantId.HOBGOBLIN, HobgoblinBodyM);
            }
        }

        static void Check(RunFloor floor, GoblinVariantId id, double body)
        {
            var small = id == GoblinVariantId.SNEAK;
            var map = new GoblinMap(floor.Dungeon, Samples.Catalog.GoblinVariants[id].Ventilation, body, passageOpen: true);
            var spots = Samples.Reachable(map, Entrance(floor, small)).Keys.ToArray();

            // The Hobgoblin cannot get into every den, on purpose.
            var dens = floor.Dungeon.Dens.Select(den => den.Index).ToHashSet();
            var tiles = floor.Contents.Loot
                .Where(loot => small || !dens.Contains(loot.RoomIndex))
                .Select(loot => loot.Tile)
                .Append(floor.Population.WayHome.Tile)
                .Concat(floor.Population.WayDown is { } down ? [down.Tile] : []);
            Assert.All(tiles, tile => Assert.True(
                spots.Any(spot => spot.DistanceTo(WorldPoint.MiddleOf(tile)) <= (body / 2) + 2.4 && map.CanSee(spot, tile)),
                $"{id} cannot reach {tile} on floor {floor.Dungeon.FloorNumber}, seed {floor.Dungeon.Seed}."));
        }
    }

    [Theory]
    [InlineData(GoblinVariantId.SNEAK)]
    [InlineData(GoblinVariantId.HOBGOBLIN)]
    public void ARun_CanBeWalkedFromStartToFinish(GoblinVariantId id)
    {
        for (var seed = 0; seed < 15; seed++)
        {
            var campaign = new Campaign(Samples.Catalog, Samples.Balance);
            campaign.StartRun(id, 1, seed);
            foreach (var floor in Samples.Generator.Generate(Theme(1), seed))
            {
                var goblin = new GoblinOnFloor(campaign, floor, Samples.Catalog, Samples.Balance);
                var down = floor.Population.WayDown;
                Travel(goblin, floor, (down ?? floor.Population.WayHome).Tile, id == GoblinVariantId.SNEAK);
                if (down is not null)
                {
                    Assert.Null(goblin.Leave(FloorExit.DOWN, new TaxStatus()));
                    continue;
                }

                Assert.NotNull(goblin.CallDumbwaiter());
                goblin.Run(8);
                Assert.Equal(RunEnd.FINISHED, goblin.Leave(FloorExit.HOME, new TaxStatus())!.End);
            }

            Assert.Equal(1, campaign.FinishedThemes);
        }
    }

    [Fact]
    public void TheBell_BringsHeroesToTheDumbwaiter()
    {
        var floor = Samples.Generator.Generate(Theme(1), 3)[0];
        var squad = new HeroSquad(floor.Dungeon, Samples.Catalog.Heroes, level: 1, Samples.Balance);
        var near = squad.Heroes[0].Position;
        squad.Hear(new WorldPoint(near.X + 100, near.Y), 20);
        squad.Step(Samples.Tick, null);
        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.DELVE, squad.StateOf(hero)));

        squad.Hear(near, 20);
        squad.Step(Samples.Tick, null);
        Assert.All(squad.Heroes, hero =>
        {
            Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(hero));
            Assert.Equal(near, hero.LastKnown);
        });
    }

    private static FloorDef Theme(int index) => Samples.Catalog.Floors.Values.Single(floor => floor.Index == index);

    private static WorldPoint Entrance(RunFloor floor, bool small)
    {
        var middle = WorldPoint.MiddleOf(floor.Dungeon.Rooms[0].Center);
        return small ? middle : new WorldPoint(middle.X + 1, middle.Y + 1);
    }

    private static void Travel(GoblinOnFloor goblin, RunFloor floor, GridPoint tile, bool small)
    {
        var fits = Samples.Catalog.GoblinVariants[small ? GoblinVariantId.SNEAK : GoblinVariantId.HOBGOBLIN].Ventilation;
        var map = new GoblinMap(floor.Dungeon, fits, small ? SmallBodyM : HobgoblinBodyM, passageOpen: false);
        Assert.Equal(Entrance(floor, small), goblin.Position);
        var from = Samples.Reachable(map, goblin.Position);
        var goal = from.Keys.First(spot => spot.DistanceTo(WorldPoint.MiddleOf(tile)) <= 2.5 && map.CanSee(spot, tile));
        var path = new Stack<WorldPoint>();
        for (var spot = goal; spot != from[spot]; spot = from[spot])
        {
            path.Push(spot);
        }

        foreach (var spot in path)
        {
            Assert.True(goblin.WalkTo(spot), $"Stuck at {goblin.Position} on the way to {spot}, seed {floor.Dungeon.Seed}.");
        }
    }
}
