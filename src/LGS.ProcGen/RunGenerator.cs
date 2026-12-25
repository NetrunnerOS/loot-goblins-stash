using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.ProcGen;

/// <summary>
/// Builds the floors of a run. They are filled in order, because an item that has already
/// turned up in the run becomes less likely on later floors.
/// </summary>
public sealed class RunGenerator
{
    private readonly DungeonGenerator _dungeons;
    private readonly Populator _populator;
    private readonly LootPlacer _loot;
    private readonly HeroRules _heroes;
    private readonly WayRules _ways;

    public RunGenerator(CatalogBundle catalog, Tuning tuning)
    {
        _dungeons = new DungeonGenerator(catalog, tuning);
        _populator = new Populator(catalog, tuning);
        _loot = new LootPlacer(catalog, tuning);
        _heroes = new HeroRules(tuning);
        _ways = new WayRules(tuning);
    }

    /// <param name="heat">
    /// The player's Heat when the run starts. High Heat fills the vault beyond the floor's loot
    /// budget, so replaying a seed exactly also needs the same Heat.
    /// </param>
    /// <param name="ways">
    /// The way into each floor so far, from the first one. A floor never depends on the ways below it. Null for all three
    /// floors, with nothing odd about them.
    /// </param>
    public IReadOnlyList<RunFloor> Generate(FloorDef theme, long seed, double heat = 0, IReadOnlyList<Way>? ways = null)
    {
        ways ??= [.. Enumerable.Repeat(Way.Usual, FloorDef.FloorsPerTheme)];
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ways.Count, FloorDef.FloorsPerTheme, nameof(ways));
        var timesSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        var floors = new List<RunFloor>();
        foreach (var (index, way) in ways.Index())
        {
            var amount = _ways.Amount(way);
            var def = way.Prize == PrizeId.RICH_FLOOR
                ? theme with { LootBudgetGP = (int)Math.Round(theme.LootBudgetGP * (1 + amount)) }
                : theme;
            var dungeon = EnrichVault(
                _dungeons.Generate(def, theme.FirstFloor + index, seed, way.Mood), _heroes.VaultGoldMultiplier(heat));
            var population = _populator.Fill(dungeon, def);
            var chests = way.Prize == PrizeId.TREASURE ? (int)amount : 0;
            floors.Add(new RunFloor(dungeon, population, _loot.Fill(dungeon, def, population, timesSeen, chests)));
        }

        return floors;
    }

    private static Dungeon EnrichVault(Dungeon dungeon, double multiplier) => dungeon with
    {
        Rooms = [.. dungeon.Rooms.Select(room => room.Archetype == RoomArchetypeId.HIGH_SECURITY_VAULT
            ? room with { LootBudgetGP = (int)Math.Round(room.LootBudgetGP * multiplier) }
            : room)],
    };
}
