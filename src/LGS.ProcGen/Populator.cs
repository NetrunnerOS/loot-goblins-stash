using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// PROPOSED stage 6 of dungeon generation: the ways out, the lair's owner, Barnaby and ordinary
/// monsters. It only says where they are. Loot is laid around them afterwards.
/// </summary>
public sealed class Populator
{
    private readonly CatalogBundle _catalog;
    private readonly int _minGroups;
    private readonly int _maxGroups;
    private readonly int _fullHouse;

    public Populator(CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _minGroups = (int)tuning.Value("monsters.groupsMin");
        _maxGroups = (int)tuning.Value("monsters.groupsMax");
        _fullHouse = (int)tuning.Value("mood.fullHouse.groups");
    }

    public DungeonPopulation Fill(Dungeon dungeon, FloorDef theme)
    {
        var exits = Stream("exits");
        var monsters = Stream("monsters");
        var plan = RunPlan.For(_catalog, theme, dungeon.Seed);
        var spots = dungeon.Rooms.Concat(dungeon.Branches)
            .ToDictionary(room => room.Index, room => new RoomSpots(room, dungeon));

        var homes = WaysHome(dungeon);
        var home = PlaceExit(homes[exits.Next(0, homes.Count - 1)]);
        var down = theme.HasVault(dungeon.FloorNumber) ? null : PlaceExit(dungeon.Rooms[^1]);

        var placed = new List<PlacedDenizen>();
        if (plan.Lairs.TryGetValue(dungeon.FloorNumber, out var lair))
        {
            var room = dungeon.AllRooms.Single(room => room.Archetype == lair);
            Place(RunPlan.OwnerOf(_catalog, theme, lair).Id, room);
        }

        if (plan.BarnabyFloor == dungeon.FloorNumber)
        {
            var halls = dungeon.Rooms.Skip(1).Where(room => room.Archetype == RoomArchetypeId.HERO_SPINE_HUB).ToArray();
            Place(DenizenId.BARNABY, halls[monsters.Next(0, halls.Length - 1)]);
        }

        // Each group has a fight room to itself, so a floor with one fight room has one group.
        var fights = dungeon.AllRooms.Where(room => room.Archetype == RoomArchetypeId.SKIRMISH).ToArray();
        monsters.Shuffle(fights);
        var factions = Living(DenizenRole.CORE_FACTION);
        var groups = monsters.Next(_minGroups, _maxGroups);
        foreach (var room in dungeon.Mood == MoodId.FULL_HOUSE ? FullHouse() : fights.Take(groups))
        {
            Place(factions[monsters.Next(0, factions.Length - 1)].Id, room);
        }

        foreach (var anomaly in Living(DenizenRole.ANOMALY))
        {
            if (monsters.NextDouble() < anomaly.Spawn.BaseChance)
            {
                Place(anomaly.Id, fights[monsters.Next(0, fights.Length - 1)]);
            }
        }

        return new DungeonPopulation(home, down, placed);

        RandomStream Stream(string name) => new(dungeon.Seed, $"floor{dungeon.FloorNumber}.{name}");

        DenizenDef[] Living(DenizenRole role) =>
        [
            .. _catalog.Denizens.Values
                .Where(denizen => denizen.Role == role && denizen.Habitats.Contains(theme.Id))
                .OrderBy(denizen => denizen.Id),
        ];

        ExitSpot PlaceExit(DungeonRoom room) => new(room.Index, spots[room.Index].TakeForExit(exits)!.Value);

        // Once the fight rooms are full, halls and storerooms get a group too. The first rooms and the stairs stay free.
        IEnumerable<DungeonRoom> FullHouse()
        {
            var others = dungeon.Rooms.Skip(2).SkipLast(1).Where(room => room.Archetype == RoomArchetypeId.HERO_SPINE_HUB)
                .Concat(dungeon.Branches.Where(room => room.Archetype == RoomArchetypeId.STOREROOM))
                .Where(room => !placed.Exists(denizen => denizen.RoomIndex == room.Index))
                .ToArray();
            monsters.Shuffle(others);
            return fights.Concat(others).Take(_fullHouse).ToArray();
        }

        void Place(DenizenId id, DungeonRoom room) =>
            placed.Add(new PlacedDenizen(id, room.Index, spots[room.Index].Take(monsters)!.Value));
    }

    /// <summary>
    /// Rooms where the dumbwaiter can be: a hall or side room at least two rooms from the entrance,
    /// tunnels included, and not the last room. On a vault floor, where going home finishes the
    /// theme, it is also past the camp and at least three rooms away by corridor.
    /// </summary>
    internal static IReadOnlyList<DungeonRoom> WaysHome(Dungeon dungeon)
    {
        var hasVault = dungeon.Rooms[^1].Archetype == RoomArchetypeId.HIGH_SECURITY_VAULT;
        var camp = dungeon.Rooms.Single(room => room.Archetype == RoomArchetypeId.CAMP_ALCOVE).Index;
        var walk = Distances(dungeon, dungeon.Corridors);
        var crawl = Distances(dungeon, dungeon.Corridors.Concat(dungeon.Tunnels));
        var main = dungeon.Rooms.Skip(1).SkipLast(1)
            .Where(room => room.Archetype == RoomArchetypeId.HERO_SPINE_HUB && (!hasVault || room.Index > camp));

        // The corridors after the main route's lead to each side room in turn.
        var side = dungeon.Branches
            .Where((room, index) => room.Archetype is RoomArchetypeId.SKIRMISH or RoomArchetypeId.STOREROOM &&
                (!hasVault || dungeon.Corridors[dungeon.Rooms.Count - 1 + index].FromRoom >= camp));
        return [.. main.Concat(side)
            .Where(room => crawl[room.Index] >= 2 && walk[room.Index] >= (hasVault ? 3 : 2))];
    }

    /// <summary>How many rooms away from the entrance each room is.</summary>
    private static Dictionary<int, int> Distances(Dungeon dungeon, IEnumerable<Passage> passages)
    {
        var links = passages
            .SelectMany(passage => new[] { (passage.FromRoom, passage.ToRoom), (passage.ToRoom, passage.FromRoom) })
            .ToLookup(link => link.Item1, link => link.Item2);
        var distances = new Dictionary<int, int> { [dungeon.Rooms[0].Index] = 0 };
        var queue = new Queue<int>(distances.Keys);
        while (queue.TryDequeue(out var room))
        {
            foreach (var next in links[room])
            {
                if (distances.TryAdd(next, distances[room] + 1))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return distances;
    }
}
