using LGS.Core.Model;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class PopulationTests
{
    private static readonly Populator Populator = new(Catalog, ChangedTuning());

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void EveryFloor_HasAWayHome_FarFromTheEntrance(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var home = Populator.Fill(dungeon, Theme(number)).WayHome;
            var room = AllRooms(dungeon)[home.RoomIndex];

            Assert.Contains(room.Archetype, new RoomArchetypeId?[]
            {
                RoomArchetypeId.HERO_SPINE_HUB, RoomArchetypeId.SKIRMISH, RoomArchetypeId.STOREROOM,
            });
            Assert.True(room.Archetype != RoomArchetypeId.SKIRMISH || dungeon.Branches.Contains(room));
            Assert.NotEqual(dungeon.Rooms.Count - 1, room.Index);

            // Nobody can go straight there from the entrance, not even through a tunnel.
            var passages = dungeon.Corridors.Concat(dungeon.Tunnels).ToArray();
            Assert.NotEqual(0, room.Index);
            Assert.DoesNotContain(passages, passage => Joins(passage, 0, room.Index));
            Assert.Contains(home.Tile, HobgoblinTiles(dungeon));

            if (number % 3 == 0)
            {
                var camp = dungeon.Rooms.Single(main => main.Archetype == RoomArchetypeId.CAMP_ALCOVE).Index;
                var isMain = room.Index < dungeon.Rooms.Count;
                Assert.True(isMain
                    ? room.Index > camp
                    : dungeon.Corridors.Any(corridor => corridor.ToRoom == room.Index && corridor.FromRoom >= camp));

                // At least three rooms away: no room beside the entrance leads to it either.
                Assert.DoesNotContain(
                    Enumerable.Range(1, dungeon.Rooms.Count + dungeon.Branches.Count - 1),
                    middle => dungeon.Corridors.Any(corridor => Joins(corridor, 0, middle)) &&
                        dungeon.Corridors.Any(corridor => Joins(corridor, middle, room.Index)));
            }
        }

        static bool Joins(Passage passage, int a, int b) =>
            (passage.FromRoom, passage.ToRoom) == (a, b) || (passage.FromRoom, passage.ToRoom) == (b, a);
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void Stairs_EndTheRoute_ExceptOnVaultFloors(int number)
    {
        foreach (var dungeon in Many(number))
        {
            var down = Populator.Fill(dungeon, Theme(number)).WayDown;
            if (number % 3 == 0)
            {
                Assert.Null(down);
                continue;
            }

            Assert.Equal(dungeon.Rooms.Count - 1, down!.RoomIndex);
            Assert.Contains(down.Tile, HobgoblinTiles(dungeon));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EachLair_AppearsOncePerRun_WithItsOwner(int index)
    {
        var theme = Catalog.Floors.Values.Single(floor => floor.Index == index);
        var expected = theme.SpecialistLairs.Except([RoomArchetypeId.HIGH_SECURITY_VAULT]).ToArray();
        var floorsOfLair = expected.ToDictionary(lair => lair, _ => new SortedSet<int>());
        for (var seed = 0; seed < 300; seed++)
        {
            var found = new List<RoomArchetypeId>();
            for (var number = theme.FirstFloor; number <= theme.LastFloor; number++)
            {
                var dungeon = Many(number)[seed];
                var owners = Populator.Fill(dungeon, theme).Denizens
                    .Where(placed => Catalog.Denizens[placed.Id].Role
                        is not (DenizenRole.CORE_FACTION or DenizenRole.ANOMALY or DenizenRole.NPC_BROKER))
                    .ToArray();
                var lairs = Lairs(dungeon);
                Assert.Equal(lairs.Length, owners.Length);
                if (lairs.Length == 0)
                {
                    continue;
                }

                var lair = Assert.Single(lairs);
                var owner = Assert.Single(owners);
                Assert.Equal(lair.Index, owner.RoomIndex);
                Assert.Contains(lair.Archetype!.Value, Catalog.Denizens[owner.Id].RoomArchetypes);
                Assert.True(lair.LootBudgetGP > 0);

                // Only Floor 12's lair is on the heroes' route, right outside the vault.
                Assert.Equal(number == 12, lair.Index == dungeon.Rooms.Count - 2);
                Assert.True(number == 12 || dungeon.Branches.Contains(lair));
                found.Add(lair.Archetype.Value);
                floorsOfLair[lair.Archetype.Value].Add(number);
            }

            Assert.Equal(expected.Order(), found.Order());
        }

        foreach (var (lair, floors) in floorsOfLair)
        {
            Assert.Equal(
                (index, lair) switch
                {
                    (1, RoomArchetypeId.MURK_CANAL) => [3],
                    (1, _) => [1, 2],
                    (2, _) => [4, 5, 6],
                    (3, RoomArchetypeId.HEX_WEAVER_SHRINE) => [9],
                    (3, _) => [7, 8],
                    _ => new[] { 12 },
                },
                floors);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Barnaby_WaitsOnceInAHall_BeforeTheVaultFloor(int index)
    {
        var theme = Catalog.Floors.Values.Single(floor => floor.Index == index);
        var floors = new SortedSet<int>();
        for (var seed = 0; seed < 300; seed++)
        {
            var visits = (
                from number in Enumerable.Range(theme.FirstFloor, 3)
                let dungeon = Many(number)[seed]
                from placed in Populator.Fill(dungeon, theme).Denizens
                where placed.Id == DenizenId.BARNABY
                select (Number: number, Room: AllRooms(dungeon)[placed.RoomIndex])).ToArray();

            var visit = Assert.Single(visits);
            Assert.Equal(RoomArchetypeId.HERO_SPINE_HUB, visit.Room.Archetype);
            Assert.NotEqual(0, visit.Room.Index);
            floors.Add(visit.Number);
        }

        Assert.Equal([theme.FirstFloor, theme.FirstFloor + 1], floors);
    }

    [Theory]
    [MemberData(nameof(DungeonSamples.AllFloors), MemberType = typeof(DungeonSamples))]
    public void OrdinaryMonsters_HoldFightRooms(int number)
    {
        var theme = Theme(number);
        var counts = new HashSet<int>();
        var kinds = new HashSet<DenizenId>();
        var oozes = 0;
        foreach (var dungeon in Many(number))
        {
            var monsters = Populator.Fill(dungeon, theme).Denizens
                .Where(placed => Catalog.Denizens[placed.Id].Role is DenizenRole.CORE_FACTION or DenizenRole.ANOMALY)
                .ToArray();
            Assert.All(monsters, placed =>
            {
                Assert.Equal(RoomArchetypeId.SKIRMISH, AllRooms(dungeon)[placed.RoomIndex].Archetype);
                Assert.Contains(theme.Id, Catalog.Denizens[placed.Id].Habitats);
            });
            var groups = monsters.Where(placed => placed.Id != DenizenId.CRUCIBLE_OOZE).ToArray();
            Assert.Equal(groups.Length, groups.Select(group => group.RoomIndex).Distinct().Count());
            counts.Add(groups.Length);
            kinds.UnionWith(groups.Select(group => group.Id));
            oozes += monsters.Length - groups.Length;
        }

        Assert.Equal([1, 2], counts.Order());
        Assert.Equal(
            theme.Index switch
            {
                3 => [DenizenId.ORC_BRUISER, DenizenId.SKELETON_CREW, DenizenId.TRAPSMITH],
                4 => [DenizenId.TRAPSMITH],
                _ => new[] { DenizenId.ORC_BRUISER, DenizenId.TRAPSMITH },
            },
            kinds.Order());
        Assert.InRange(oozes / (double)Seeds, theme.Index == 4 ? 0 : 0.11, theme.Index == 4 ? 0 : 0.19);
    }

    /// <summary>Every tile the two-tile Hobgoblin covers on its way through corridors and rooms.</summary>
    private static HashSet<GridPoint> HobgoblinTiles(Dungeon dungeon) =>
        Walkable(dungeon, bodyWidth: 2, dungeon.Corridors).SelectMany(tile => Body(tile, 2)).ToHashSet();
}
