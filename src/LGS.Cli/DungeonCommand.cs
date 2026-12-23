using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.Cli;

/// <summary>Generates a dungeon and prints it as a map with its loot.</summary>
public static class DungeonCommand
{
    private const string Usage = """
        Usage: dungeon <floor 1-12> [seed]
          Leave the seed out for a new random dungeon.
        """;

    /// <returns>0 when a dungeon was printed, 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        var number = 0;
        var catalog = CatalogLoader.LoadFromDirectory(dataRoot);
        var theme = args.Length is 1 or 2 && int.TryParse(args[0], out number) ? catalog.ThemeOf(number) : null;
        var seed = RandomStream.FreshSeed();
        if (theme is null ||
            (args.Length == 2 && !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out seed)))
        {
            output.WriteLine(Usage);
            return 2;
        }

        var tuning = TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json"));

        // The whole run is built, because loot depends on what earlier floors held.
        var floor = new RunGenerator(catalog, tuning).Generate(theme, seed)
            .Single(candidate => candidate.Dungeon.FloorNumber == number);
        Print(floor, theme.Name, output);
        PrintLoot(floor, catalog, new ValuationRules(tuning), output);
        return 0;
    }

    private static void Print(RunFloor floor, string themeName, TextWriter output)
    {
        var dungeon = floor.Dungeon;
        var map = Enumerable.Range(0, dungeon.Size.Height)
            .Select(_ => Enumerable.Repeat(' ', dungeon.Size.Width).ToArray())
            .ToArray();
        Passage[] hidden = dungeon.HiddenPassage is null ? [] : [dungeon.HiddenPassage.Route];

        // Vents go first, so that a culvert shows where the two share tiles.
        foreach (var passage in dungeon.Tunnels.OrderByDescending(tunnel => tunnel.Kind).Concat(dungeon.Corridors).Concat(hidden))
        {
            foreach (var tile in passage.Tiles)
            {
                map[tile.Y][tile.X] = passage.Kind switch
                {
                    PassageKind.VENT => '-',
                    PassageKind.CULVERT => '=',
                    PassageKind.HIDDEN => '?',
                    _ => '+',
                };
            }
        }

        var secret = dungeon.HiddenPassage?.SecretRoom;
        DungeonRoom[] secretRooms = secret is null ? [] : [secret.Room];
        foreach (var room in dungeon.AllRooms.Concat(secretRooms))
        {
            foreach (var tile in room.Floor)
            {
                map[tile.Y][tile.X] = '.';
            }
        }

        foreach (var mess in floor.Contents.Mess)
        {
            map[mess.Tile.Y][mess.Tile.X] = 'x';
        }

        foreach (var loot in floor.Contents.Loot)
        {
            map[loot.Tile.Y][loot.Tile.X] = '$';
        }

        // Letters go last, so that loot in the middle of a room does not hide what the room is.
        foreach (var room in dungeon.AllRooms.Concat(secretRooms))
        {
            map[room.Center.Y][room.Center.X] = room == secret?.Room ? 'S' : Symbol(room);
        }

        var population = floor.Population;
        foreach (var denizen in population.Denizens)
        {
            map[denizen.Tile.Y][denizen.Tile.X] = denizen.Id == DenizenId.BARNABY ? '@' : 'm';
        }

        map[population.WayHome.Tile.Y][population.WayHome.Tile.X] = '^';
        if (population.WayDown is { } down)
        {
            map[down.Tile.Y][down.Tile.X] = '>';
        }

        output.WriteLine($"Floor {dungeon.FloorNumber}, {themeName}, seed {dungeon.Seed}, {dungeon.Rooms.Count} rooms, {dungeon.Branches.Count} side rooms, {dungeon.Dens.Count} dens");
        foreach (var row in map.Select(row => new string(row).TrimEnd()).SkipWhile(row => row.Length == 0))
        {
            output.WriteLine(row);
        }

        output.WriteLine("E entrance, F fight, H hall, C camp, V vault, B storeroom, L lair, D den, + corridor, = culvert, - vent, ? hidden, $ loot, x signs of a fight, m monster, @ Barnaby, ^ dumbwaiter home, > stairs down");
        output.WriteLine($"Monsters: {string.Join(", ", population.Denizens.Select(denizen => denizen.Id))}");
        if (dungeon.HiddenPassage is not null)
        {
            output.WriteLine($"Hidden passage: {dungeon.HiddenPassage.Kind}");
        }

        if (secret is not null)
        {
            output.WriteLine($"Super secret room (S): {secret.Boon}");
        }

    }

    private static void PrintLoot(RunFloor floor, CatalogBundle catalog, ValuationRules valuation, TextWriter output)
    {
        foreach (var room in floor.Dungeon.AllRooms)
        {
            var loot = floor.Contents.Loot.Where(placed => placed.RoomIndex == room.Index).Select(Describe);
            output.WriteLine($"{Symbol(room)} {room.LootBudgetGP} GP: {string.Join(", ", loot)}");
        }

        var bonus = floor.Contents.Loot.Where(placed => placed.Bonus).Select(Describe).ToArray();
        if (bonus.Length > 0)
        {
            output.WriteLine($"S on top: {string.Join(", ", bonus)}");
        }

        string Describe(PlacedLoot placed)
        {
            var item = catalog.Items[placed.Item.DefId];
            var condition = placed.Item.Condition == ConditionTier.INTACT
                ? ""
                : placed.Item.Condition.ToString().ToLowerInvariant().Replace('_', '-') + " ";
            return $"{condition}{item.Name} ({valuation.GrossGP(new LootItem(item, placed.Item)):0.#})";
        }
    }

    private static char Symbol(DungeonRoom room) => room switch
    {
        { Index: 0 } => 'E',
        { Archetype: null } => 'D',
        { Archetype: RoomArchetypeId.STOREROOM } => 'B',
        { Archetype: RoomArchetypeId.SKIRMISH } => 'F',
        { Archetype: RoomArchetypeId.CAMP_ALCOVE } => 'C',
        { Archetype: RoomArchetypeId.HIGH_SECURITY_VAULT } => 'V',
        { Archetype: RoomArchetypeId.HERO_SPINE_HUB } => 'H',
        _ => 'L',
    };
}
