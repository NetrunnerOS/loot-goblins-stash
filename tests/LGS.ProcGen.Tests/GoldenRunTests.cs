using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LGS.Core.Model;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

/// <summary>
/// Locks whole generated runs, because a saved run is rebuilt from its seed. To accept a deliberate
/// change, run the tests once with LGS_UPDATE_CONTRACTS=1 and commit docs/contracts/golden-runs.txt.
/// </summary>
public sealed class GoldenRunTests
{
    private static readonly (long Seed, double Heat)[] Inputs = [(0, 0), (42, 0), (42, 80), (999_999_999_999, 0)];

    /// <summary>Every mood once, and both prizes that change the floor itself.</summary>
    private static readonly Way[][] Chosen =
    [
        [Odd(MoodId.RAT_WARREN), Odd(MoodId.BRIGHT_LIGHTS), Odd(MoodId.HAUL_DAY)],
        [Odd(MoodId.SHORT_CANDLE), Odd(MoodId.ECHO), Odd(MoodId.FLOODED)],
        [Odd(MoodId.NO_WAY_HOME), Odd(MoodId.FULL_HOUSE), Odd(MoodId.TWO_PARTIES)],
        [Odd(MoodId.CALM, PrizeId.RICH_FLOOR), Odd(MoodId.CALM, PrizeId.TREASURE), Odd(MoodId.ECHO, PrizeId.TREASURE)],
    ];

    [Fact]
    public void Runs_MatchGoldenRuns()
    {
        var path = Path.Combine(Root(), "docs", "contracts", "golden-runs.txt");
        var generator = new RunGenerator(Catalog, ChangedTuning());
        var actual = (
            from theme in Catalog.Floors.Values.OrderBy(theme => theme.Index)
            from input in Inputs
            from floor in generator.Generate(theme, input.Seed, input.Heat)
            select string.Create(
                CultureInfo.InvariantCulture,
                $"floor {floor.Dungeon.FloorNumber} seed {input.Seed} heat {input.Heat} {Hash(floor)}")).Concat(
            from theme in Catalog.Floors.Values.OrderBy(theme => theme.Index)
            from ways in Chosen
            from entry in generator.Generate(theme, 42, ways: ways).Zip(ways)
            select $"floor {entry.First.Dungeon.FloorNumber} seed 42 mood {entry.Second.Mood} prize {entry.Second.Prize?.ToString() ?? "none"} {Hash(entry.First)}")
            .ToArray();

        if (Environment.GetEnvironmentVariable("LGS_UPDATE_CONTRACTS") == "1")
        {
            File.WriteAllText(path, string.Join('\n', actual) + "\n");
        }

        var changed = actual.Except(File.ReadAllLines(path)).ToArray();
        Assert.True(
            changed.Length == 0,
            $"Seeds now give different dungeons, which also changes saved runs. See docs/contracts/procgen_contracts.md.\n" +
            string.Join('\n', changed));
        Assert.Equal(actual, File.ReadAllLines(path));
    }

    [Fact]
    public void Hash_NoticesASmallChange()
    {
        var floor = new RunGenerator(Catalog, ChangedTuning()).Generate(Theme(1), 42)[0];
        var loot = floor.Contents.Loot;
        var moved = loot[0] with { Tile = new GridPoint(loot[0].Tile.X + 1, loot[0].Tile.Y) };

        Assert.NotEqual(
            Hash(floor), Hash(floor with { Contents = floor.Contents with { Loot = [moved, .. loot.Skip(1)] } }));
    }

    private static Way Odd(MoodId mood, PrizeId? prize = null) => new(SquadId.VETERANS, mood) { Prize = prize };

    private static string Hash(RunFloor floor)
    {
        var text = new StringBuilder();
        var dungeon = floor.Dungeon;
        text.Append(CultureInfo.InvariantCulture, $"{dungeon.Theme} {dungeon.Size.Width}x{dungeon.Size.Height}\n");
        foreach (var room in dungeon.AllRooms)
        {
            Room(room);
        }

        foreach (var passage in dungeon.Corridors.Concat(dungeon.Tunnels))
        {
            Way(passage);
        }

        if (dungeon.HiddenPassage is { } hidden)
        {
            text.Append(CultureInfo.InvariantCulture, $"{hidden.Kind} {hidden.SecretRoom?.Boon}\n");
            Way(hidden.Route);
            if (hidden.SecretRoom is { } secret)
            {
                Room(secret.Room);
            }
        }

        var (home, down, denizens) = floor.Population;
        text.Append(CultureInfo.InvariantCulture, $"home {home.RoomIndex} {At(home.Tile)}\n");
        text.Append(CultureInfo.InvariantCulture, $"down {down?.RoomIndex} {(down is null ? "" : At(down.Tile))}\n");
        foreach (var denizen in denizens)
        {
            text.Append(CultureInfo.InvariantCulture, $"{denizen.Id} {denizen.RoomIndex} {At(denizen.Tile)}\n");
        }

        foreach (var mess in floor.Contents.Mess)
        {
            text.Append(CultureInfo.InvariantCulture, $"{mess.Kind} {mess.RoomIndex} {At(mess.Tile)}\n");
        }

        foreach (var (item, room, tile, bonus) in floor.Contents.Loot)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"{item.InstanceId} {item.DefId} {item.Condition} {item.StackUnits} {room} {At(tile)} {bonus}\n");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];

        void Room(DungeonRoom room) => text.Append(
            CultureInfo.InvariantCulture,
            $"{room.Index} {room.Archetype} {room.Shape} {At(room.Origin)} {room.Size.Width}x{room.Size.Height} " +
            $"{room.LootBudgetGP} {Path(room.Floor.OrderBy(tile => tile.Y).ThenBy(tile => tile.X))}\n");

        void Way(Passage passage) => text.Append(
            CultureInfo.InvariantCulture,
            $"{passage.Kind} {passage.FromRoom}-{passage.ToRoom} {Path(passage.Path)}\n");

        static string Path(IEnumerable<GridPoint> tiles) => string.Join(' ', tiles.Select(At));

        static string At(GridPoint tile) => string.Create(CultureInfo.InvariantCulture, $"{tile.X},{tile.Y}");
    }
}
