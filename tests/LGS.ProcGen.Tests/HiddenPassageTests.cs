using LGS.Core.Model;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class HiddenPassageTests
{
    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void HiddenPassages_AreRare_AndStaySeparate(int number)
    {
        var found = Many(number).Where(dungeon => dungeon.HiddenPassage is not null).ToArray();

        Assert.InRange(found.Length / (double)Seeds, 0.05, 0.11);
        foreach (var dungeon in found)
        {
            var route = dungeon.HiddenPassage!.Route;
            Assert.Equal((PassageKind.HIDDEN, 2), (route.Kind, route.Width));
            if (dungeon.HiddenPassage.SecretRoom is not null)
            {
                continue;
            }

            Assert.True(route.ToRoom - route.FromRoom >= 2 && route.ToRoom < dungeon.Rooms.Count);
            AssertWalkable(route.Path);
            Assert.Contains(Around(route.Path[0]), dungeon.Rooms[route.FromRoom].Contains);
            Assert.Contains(Around(route.Path[^1]), dungeon.Rooms[route.ToRoom].Contains);

            var taken = OutsideRooms(dungeon, dungeon.Corridors.Concat(dungeon.Tunnels))
                .Concat(AllRooms(dungeon)
                    .Where(room => room.Index != route.FromRoom && room.Index != route.ToRoom)
                    .SelectMany(Tiles))
                .ToHashSet();
            Assert.DoesNotContain(route.Tiles.SelectMany(Around), taken.Contains);
        }
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void SecretRooms_AreReachedOnlyByTheHiddenPassage(int number)
    {
        var generator = WithTuning(("procgen.hidden.chance", 1), ("procgen.secretRoom.chance", 1));
        var boons = new HashSet<SecretBoon>();
        for (var seed = 0; seed < 300; seed++)
        {
            var dungeon = generator.Generate(Theme(number), number, seed);
            if (dungeon.HiddenPassage is not { } hidden)
            {
                continue;
            }

            var secret = hidden.SecretRoom!;
            var rooms = AllRooms(dungeon);
            boons.Add(secret.Boon);
            Assert.Equal(rooms.Length, secret.Room.Index);
            Assert.Equal(secret.Room.Index, hidden.Route.ToRoom);
            Assert.InRange(hidden.Route.FromRoom, 0, dungeon.Rooms.Count - 1);
            Assert.Contains(Around(hidden.Route.Path[^1]), secret.Room.Contains);
            Assert.Equal(Theme(number).LootBudgetGP, rooms
                .Where(room => room.Archetype != RoomArchetypeId.HIGH_SECURITY_VAULT).Sum(room => room.LootBudgetGP));

            Passage[] open = [.. dungeon.Corridors, .. dungeon.Tunnels];
            var floor = rooms.SelectMany(Tiles).Concat(open.SelectMany(passage => passage.Tiles)).ToHashSet();
            Assert.DoesNotContain(TilesWithWall(secret.Room), floor.Contains);
            Assert.Contains(secret.Room.Center, Walkable(dungeon, bodyWidth: 2, [.. open, hidden.Route]));
        }

        Assert.Equal(Enum.GetValues<SecretBoon>(), boons.Order());
    }

    [Fact]
    public void SecretRooms_AreOneInAHundredHiddenPassages()
    {
        var generator = WithTuning(("procgen.hidden.chance", 1));
        var found = Enumerable.Range(0, 5000)
            .Select(seed => generator.Generate(Theme(1), 1, seed).HiddenPassage)
            .Where(hidden => hidden is not null)
            .ToArray();

        Assert.InRange(found.Count(hidden => hidden!.SecretRoom is not null) / (double)found.Length, 0.006, 0.014);
    }

    [Fact]
    public void HiddenPassages_FitTheirFloor()
    {
        HiddenPassageKind[] anywhere = [HiddenPassageKind.CRACKED_WALL, HiddenPassageKind.BOLTED_SHORTCUT];

        Assert.Equal([.. anywhere, HiddenPassageKind.CANAL], Kinds(FloorId.F1_SUNKEN_CISTERN));
        Assert.Equal([.. anywhere, HiddenPassageKind.RAFTERS], Kinds(FloorId.F2_CLOCKWORK_RELIQUARY));
        Assert.Equal([.. anywhere, HiddenPassageKind.RAFTERS], Kinds(FloorId.F3_ASHFALL_OSSUARY));
        Assert.Equal(anywhere, Kinds(FloorId.F4_SOVEREIGNS_VAULT));

        static IEnumerable<HiddenPassageKind> Kinds(FloorId theme) => Enumerable.Range(((int)theme * 3) + 1, 3)
            .SelectMany(Many)
            .Where(dungeon => dungeon.HiddenPassage is not null)
            .Select(dungeon => dungeon.HiddenPassage!.Kind)
            .Distinct()
            .Order();
    }
}
