using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.HeroAI.Tests;

public sealed class CutOffTests
{
    // Two rooms joined by a straight corridor along row 4 and a longer one around the south.
    private static readonly WorldPoint Goblin = new(52, 10);

    [Fact]
    public void FromFloor7_TheRogueTakesTheOtherWayAround()
    {
        var squad = Hunting(7);
        squad.Step(Samples.Tick, Samples.Standing(Goblin.X, Goblin.Y));

        Assert.True(squad.Get(HeroClassId.ROGUE).CuttingOff);
        Assert.False(squad.Get(HeroClassId.VANGUARD).CuttingOff);

        // Out of the Rogue's own sight, the Vanguard's calls keep the hunt going.
        var lowest = 0.0;
        for (var i = 0; i < 200; i++)
        {
            squad.Step(Samples.Tick, new GoblinPresence(Goblin, 0.65, NoiseRadiusM: 30));
            lowest = Math.Max(lowest, squad.Get(HeroClassId.ROGUE).Position.Y);
        }

        Assert.InRange(lowest, 22, 26);
        Assert.InRange(squad.Get(HeroClassId.ROGUE).Position.DistanceTo(Goblin), 0, 2);
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(7, false)]
    public void OnEarlierFloors_OrAlone_TheRogueRunsStraightAtIt(int floor, bool vanguard)
    {
        var squad = Hunting(floor);
        squad.Get(HeroClassId.VANGUARD).Health = vanguard ? 1 : 0;
        squad.Step(Samples.Tick, Samples.Standing(Goblin.X, Goblin.Y));

        Assert.False(squad.Get(HeroClassId.ROGUE).CuttingOff);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(12)]
    public void OnRealFloors_AWayAround_NeverUsesTheChasersLastCorridor(int floor)
    {
        var found = 0;
        for (var seed = 0; seed < 20; seed++)
        {
            var dungeon = Samples.Generate(floor, seed);
            var map = new HeroMap(dungeon);
            var rooms = dungeon.Rooms.Concat(dungeon.Branches).SelectMany(room => room.Floor).ToHashSet();
            for (var stop = 1; stop < map.Stops.Count; stop++)
            {
                var (chaser, goal) = (map.Route[map.Stops[stop - 1]], map.Route[map.Stops[stop]]);
                if (map.FindWayAround(chaser, goal, chaser) is not { } around)
                {
                    continue;
                }

                bool InRoom(WorldPoint spot) => rooms.Contains(new GridPoint(spot.Tile.X - 1, spot.Tile.Y - 1));

                found++;
                Assert.Equal(goal, around[^1]);
                var corridor = map.FindPath(chaser, goal).Reverse()
                    .SkipWhile(InRoom).TakeWhile(spot => !InRoom(spot)).ToArray();
                Assert.NotEmpty(corridor);
                Assert.Empty(corridor.Intersect(around));
            }
        }

        Assert.True(found >= 10, $"Only {found} ways around.");
    }

    private static HeroSquad Hunting(int floor)
    {
        var squad = Samples.Squad(Loop(floor));
        foreach (var (hero, x) in squad.Heroes.Zip([14, 12, 10, 10]))
        {
            hero.Position = new WorldPoint(x, 10);
        }

        foreach (var hero in squad.Heroes.Take(2))
        {
            hero.Meter = 100;
            hero.Alert = HeroState.GOBLIN_HUNT;
            hero.OnRoute = null;
            hero.LastKnown = Goblin;
        }

        return squad;
    }

    private static Dungeon Loop(int floor) => new(
        Seed: 0,
        floor,
        FloorId.F3_ASHFALL_OSSUARY,
        new GridFootprint(30, 16),
        [Room(0, 0), Room(1, 22)],
        Branches: [],
        Dens: [],
        [
            new Passage(PassageKind.CORRIDOR, 0, 1, [.. Enumerable.Range(8, 14).Select(x => new GridPoint(x, 4))]),
            new Passage(PassageKind.CORRIDOR, 0, 1,
            [
                .. Enumerable.Range(8, 3).Select(y => new GridPoint(4, y)),
                .. Enumerable.Range(4, 22).Select(x => new GridPoint(x, 11)),
                .. Enumerable.Range(8, 3).Reverse().Select(y => new GridPoint(25, y)),
            ]),
        ],
        Tunnels: [],
        HiddenPassage: null);

    private static DungeonRoom Room(int index, int left) =>
        new(index, new GridPoint(left, 0), new GridFootprint(8, 8), 0)
        {
            Shape = RoomShape.RECTANGLE,
            Archetype = RoomArchetypeId.HERO_SPINE_HUB,
            Floor = (from x in Enumerable.Range(left, 8) from y in Enumerable.Range(0, 8) select new GridPoint(x, y)).ToHashSet(),
        };
}
