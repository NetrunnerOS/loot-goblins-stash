using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.Cli;

/// <summary>Generates a dungeon and prints it as a map.</summary>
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
        var theme = args.Length is 1 or 2 && int.TryParse(args[0], out number)
            ? CatalogLoader.LoadFromDirectory(dataRoot).ThemeOf(number)
            : null;
        var seed = RandomStream.FreshSeed();
        if (theme is null ||
            (args.Length == 2 && !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out seed)))
        {
            output.WriteLine(Usage);
            return 2;
        }

        var tuning = TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json"));
        Print(new DungeonGenerator(tuning).Generate(theme, number, seed), theme.Name, output);
        return 0;
    }

    private static void Print(Dungeon dungeon, string themeName, TextWriter output)
    {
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

            map[room.Center.Y][room.Center.X] = room == secret?.Room ? 'S' : Symbol(room);
        }

        output.WriteLine($"Floor {dungeon.FloorNumber}, {themeName}, seed {dungeon.Seed}, {dungeon.Rooms.Count} rooms, {dungeon.Branches.Count} side rooms, {dungeon.Dens.Count} dens");
        foreach (var row in map.Select(row => new string(row).TrimEnd()).SkipWhile(row => row.Length == 0))
        {
            output.WriteLine(row);
        }

        output.WriteLine("E entrance, F fight, H hall, C camp, V vault, B storeroom, D den, + corridor, = culvert, - vent, ? hidden");
        if (dungeon.HiddenPassage is not null)
        {
            output.WriteLine($"Hidden passage: {dungeon.HiddenPassage.Kind}");
        }

        if (secret is not null)
        {
            output.WriteLine($"Super secret room (S): {secret.Boon}");
        }

        output.WriteLine(string.Join(", ", dungeon.AllRooms.Select(room => $"{Symbol(room)} {room.LootBudgetGP}")) + " GP");
    }

    private static char Symbol(DungeonRoom room) => room switch
    {
        { Index: 0 } => 'E',
        { Archetype: null } => 'D',
        { Archetype: RoomArchetypeId.STOREROOM } => 'B',
        { Archetype: RoomArchetypeId.SKIRMISH } => 'F',
        { Archetype: RoomArchetypeId.CAMP_ALCOVE } => 'C',
        { Archetype: RoomArchetypeId.HIGH_SECURITY_VAULT } => 'V',
        _ => 'H',
    };
}
