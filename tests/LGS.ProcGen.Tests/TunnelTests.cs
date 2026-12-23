using LGS.Core.Model;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class TunnelTests
{
    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Dens_MatchTheRules(int number)
    {
        var counts = new HashSet<int>();
        foreach (var dungeon in Many(number))
        {
            counts.Add(dungeon.Dens.Count);
            Assert.Equal(Enumerable.Range(0, AllRooms(dungeon).Length), AllRooms(dungeon).Select(room => room.Index));
            Assert.All(dungeon.Dens, den =>
            {
                Assert.Null(den.Archetype);
                Assert.True(den.LootBudgetGP > 0);
                Assert.InRange(den.Size.Width, 3, 4);
                Assert.InRange(den.Size.Height, 3, 4);
            });
            Assert.Equal(
                (int)Math.Round(Theme(number).LootBudgetGP * 0.15), dungeon.Dens.Sum(den => den.LootBudgetGP));
        }

        Assert.Equal([2, 3, 4], counts.Order());
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Tunnels_TouchNothingButTheirTwoRooms(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var rooms = AllRooms(dungeon);
            var corridors = OutsideRooms(dungeon, dungeon.Corridors);
            foreach (var tunnel in dungeon.Tunnels)
            {
                AssertWalkable(tunnel.Path);
                Assert.Contains(Around(tunnel.Path[0]), rooms[tunnel.FromRoom].Contains);
                Assert.Contains(Around(tunnel.Path[^1]), rooms[tunnel.ToRoom].Contains);

                var tiles = tunnel.Tiles.ToArray();
                Assert.All(tiles, tile => Assert.True(
                    tile.X > 0 && tile.Y > 0 && tile.X < dungeon.Size.Width - 1 && tile.Y < dungeon.Size.Height - 1));
                Assert.DoesNotContain(tiles.SelectMany(Around), corridors.Contains);

                var others = rooms.Where(room => room.Index != tunnel.FromRoom && room.Index != tunnel.ToRoom).ToArray();
                Assert.DoesNotContain(tiles.SelectMany(Around), tile => others.Any(room => room.Contains(tile)));
            }
        }
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Tunnels_AreAboutOneThirdCulverts(int number)
    {
        var culverts = 0;
        var total = 0;
        foreach (var dungeon in Many(number))
        {
            var count = dungeon.Tunnels.Count(tunnel => tunnel.Kind == PassageKind.CULVERT);
            Assert.True(count < dungeon.Tunnels.Count);
            Assert.All(dungeon.Tunnels, tunnel => Assert.Equal(tunnel.Kind == PassageKind.VENT ? 1 : 2, tunnel.Width));
            culverts += count;
            total += dungeon.Tunnels.Count;
        }

        Assert.InRange(culverts / (double)total, 0.28, 0.42);
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Tunnels_AreFew_AndEachHasAPurpose(int number)
    {
        var shortcutCounts = new HashSet<int>();
        foreach (var dungeon in Many(number))
        {
            var shortcuts = dungeon.Tunnels.Where(tunnel => tunnel.ToRoom < dungeon.Rooms.Count).ToArray();
            shortcutCounts.Add(shortcuts.Length);
            Assert.InRange(dungeon.Tunnels.Count, 2, 5);
            Assert.All(shortcuts, tunnel => Assert.InRange(
                tunnel.ToRoom - tunnel.FromRoom, 2, dungeon.Rooms.Count - 2));
            Assert.All(dungeon.Dens, den => Assert.Single(dungeon.Tunnels, tunnel => tunnel.ToRoom == den.Index));
            Assert.Equal(dungeon.Dens.Count + shortcuts.Length, dungeon.Tunnels.Count);
        }

        Assert.Equal([0, 1, 2], shortcutCounts.Order());
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void SmallGoblins_ReachEveryRoomAndDen(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var reached = Walkable(dungeon, bodyWidth: 1, [.. dungeon.Corridors, .. dungeon.Tunnels]);
            Assert.All(AllRooms(dungeon), room => Assert.Contains(room.Center, reached));
        }
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Hobgoblins_ReachEveryMainRoom_ButNeverEveryDen(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var reached = Walkable(dungeon, bodyWidth: 2, [.. dungeon.Corridors, .. dungeon.Tunnels]);
            Assert.All(dungeon.Rooms, room => Assert.Contains(room.Center, reached));
            Assert.Contains(dungeon.Dens, den => !reached.Contains(den.Center));

            // Each culvert must be passable end to end for a two-tile body.
            foreach (var culvert in dungeon.Tunnels.Where(tunnel => tunnel.Kind == PassageKind.CULVERT))
            {
                var tiles = culvert.Tiles.ToHashSet();
                Assert.All(culvert.Path, tile => Assert.All(Body(tile, 2), covered => Assert.Contains(covered, tiles)));
                Assert.Contains(AllRooms(dungeon)[culvert.ToRoom].Center, reached);
            }
        }
    }
}
