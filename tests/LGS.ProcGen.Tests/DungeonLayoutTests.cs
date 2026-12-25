using LGS.Core.Model;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class DungeonLayoutTests
{
    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void EverySeed_GivesAValidRoute(int number)
    {
        var floor = Theme(number);
        var hasVault = number % 3 == 0;
        var counts = new HashSet<int>();

        foreach (var dungeon in Many(number))
        {
            var rooms = dungeon.Rooms;
            var last = rooms.Count - 1;
            counts.Add(rooms.Count);

            Assert.Equal(RoomArchetypeId.HERO_SPINE_HUB, rooms[0].Archetype);
            Assert.Equal(RoomArchetypeId.SKIRMISH, rooms[1].Archetype);
            Assert.Equal(
                hasVault ? RoomArchetypeId.HIGH_SECURITY_VAULT : RoomArchetypeId.HERO_SPINE_HUB, rooms[last].Archetype);
            Assert.DoesNotContain(
                dungeon.AllRooms, room => room.Archetype == RoomArchetypeId.HIGH_SECURITY_VAULT && room.Index != last);
            var camp = Assert.Single(rooms, room => room.Archetype == RoomArchetypeId.CAMP_ALCOVE);
            Assert.InRange(camp.Index / (double)last, 0.5, 0.8);

            // The vault's gold comes on top.
            Assert.Equal(floor.LootBudgetGP, dungeon.AllRooms
                .Where(room => room.Archetype != RoomArchetypeId.HIGH_SECURITY_VAULT).Sum(room => room.LootBudgetGP));
            Assert.Equal(0, rooms[0].LootBudgetGP);
            Assert.All(dungeon.AllRooms.Skip(1), room => Assert.True(room.LootBudgetGP > 0));
            if (hasVault)
            {
                Assert.InRange(rooms[last].LootBudgetGP / (double)floor.LootBudgetGP, 0.249, 0.351);
            }
        }

        Assert.Equal(Enumerable.Range(floor.MinRooms, floor.MaxRooms - floor.MinRooms + 1), counts.Order());
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void WithoutAVault_SideRoomsHoldMoreThanMainRooms(int number)
    {
        var main = Many(number).SelectMany(dungeon => dungeon.Rooms.Skip(1))
            .Where(room => room.Archetype != RoomArchetypeId.HIGH_SECURITY_VAULT)
            .Average(room => room.LootBudgetGP);
        var side = Many(number).SelectMany(dungeon => dungeon.Branches).Average(room => room.LootBudgetGP);

        Assert.InRange(side / main, number % 3 == 0 ? 0.9 : 1.8, number % 3 == 0 ? 1.1 : 2.2);
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Rooms_NeverTouch_AndStayOnTheMap(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var used = new HashSet<GridPoint>();
            foreach (var room in dungeon.AllRooms)
            {
                Assert.True(room.Origin.X > 0 && room.Origin.X + room.Size.Width < dungeon.Size.Width);
                Assert.True(room.Origin.Y > 0 && room.Origin.Y + room.Size.Height < dungeon.Size.Height);
                Assert.DoesNotContain(TilesWithWall(room), used.Contains);
                used.UnionWith(Tiles(room));
            }
        }
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Corridors_JoinRoomsInOrder_WithoutEnteringOthers(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var rooms = AllRooms(dungeon);
            for (var i = 0; i < dungeon.Corridors.Count; i++)
            {
                var corridor = dungeon.Corridors[i];
                Assert.Equal(PassageKind.CORRIDOR, corridor.Kind);
                if (i < dungeon.Rooms.Count - 1)
                {
                    Assert.Equal((i, i + 1), (corridor.FromRoom, corridor.ToRoom));
                }

                Assert.Contains(corridor.Path[0], rooms[corridor.FromRoom].Floor);
                Assert.Contains(corridor.Path[^1], rooms[corridor.ToRoom].Floor);
                AssertWalkable(corridor.Path);

                var others = rooms.Where(room => room.Index != corridor.FromRoom && room.Index != corridor.ToRoom).ToArray();
                Assert.DoesNotContain(corridor.Tiles, tile => others.Any(room => room.Contains(tile)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void EveryFloor_HasSideRoomsAndALoop_ButOneWayIntoTheVault(int number)
    {
        var branchCounts = new HashSet<int>();
        var loopCounts = new HashSet<int>();
        foreach (var dungeon in Many(number))
        {
            var ordinary = dungeon.Branches.Except(Lairs(dungeon)).ToArray();
            branchCounts.Add(ordinary.Length);
            Assert.All(ordinary, room => Assert.Contains(
                room.Archetype, new RoomArchetypeId?[] { RoomArchetypeId.SKIRMISH, RoomArchetypeId.STOREROOM }));

            var pairs = dungeon.Corridors.Select(corridor => (corridor.FromRoom, corridor.ToRoom)).ToArray();
            Assert.Equal(pairs.Length, pairs.Distinct().Count());

            // Every room is joined, so each corridor beyond "one fewer than the rooms" closes a loop.
            var rooms = dungeon.Rooms.Count + dungeon.Branches.Count;
            loopCounts.Add(pairs.Length - (rooms - 1));
            var reached = Walkable(dungeon, bodyWidth: 2, dungeon.Corridors);
            Assert.All(dungeon.Rooms.Concat(dungeon.Branches), room => Assert.Contains(room.Center, reached));

            var vault = dungeon.Rooms.Count - 1;
            if (number % 3 == 0)
            {
                Assert.Single(pairs, pair => pair.FromRoom == vault || pair.ToRoom == vault);
            }
        }

        Assert.Equal([1, 2, 3], branchCounts.Order());
        Assert.Equal([1, 2], loopCounts.Order());
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void RoomShapes_FitTheTheme_AndNeverSplitARoom(int number)
    {
        var shapes = new HashSet<RoomShape>();
        foreach (var room in Many(number).SelectMany(dungeon => dungeon.Rooms.Concat(dungeon.Branches)))
        {
            shapes.Add(room.Shape);
            Assert.All(Body(room.Center, 2), tile => Assert.Contains(tile, room.Floor));
            Assert.All(room.Floor, tile => Assert.True(
                tile.X >= room.Origin.X && tile.X < room.Origin.X + room.Size.Width &&
                tile.Y >= room.Origin.Y && tile.Y < room.Origin.Y + room.Size.Height));
            Assert.Equal(room.Shape == RoomShape.RECTANGLE, room.Floor.Count == room.Size.Width * room.Size.Height);

            var reached = new HashSet<GridPoint> { room.Center };
            var queue = new Queue<GridPoint>([room.Center]);
            while (queue.TryDequeue(out var tile))
            {
                foreach (var next in Beside(tile).Where(next => room.Contains(next) && reached.Add(next)))
                {
                    queue.Enqueue(next);
                }
            }

            Assert.Equal(room.Floor.Count, reached.Count);
        }

        Assert.Equal(Theme(number).RoomShapes.Where(entry => entry.Value > 0).Select(entry => entry.Key).Order(), shapes.Order());
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void DifferentSeeds_GiveDifferentDungeons(int number) =>
        Assert.Equal(Seeds, Many(number).Select(Describe).Distinct().Count());

    [Fact]
    public void FloorsOfOneTheme_DifferWithinARun()
    {
        var floors = Enumerable.Range(1, 3).Select(number => Describe(Generator.Generate(Theme(number), number, 42)));

        Assert.Equal(3, floors.Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => Generator.Generate(Theme(1), 4, 42));
    }

    [Fact]
    public void SameSeed_GivesTheSameDungeon()
    {
        var theme = Theme(1);

        Assert.Equal(Describe(Generator.Generate(theme, 1, 42)), Describe(Generator.Generate(theme, 1, 42)));
    }
}
