using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.ProcGen;

/// <summary>
/// Builds the three floors of a run. They are filled in order, because an item that has already
/// turned up in the run becomes less likely on later floors.
/// </summary>
public sealed class RunGenerator
{
    private readonly DungeonGenerator _dungeons;
    private readonly Populator _populator;
    private readonly LootPlacer _loot;
    private readonly HeroRules _heroes;

    public RunGenerator(CatalogBundle catalog, Tuning tuning)
    {
        _dungeons = new DungeonGenerator(catalog, tuning);
        _populator = new Populator(catalog, tuning);
        _loot = new LootPlacer(catalog, tuning);
        _heroes = new HeroRules(tuning);
    }

    /// <param name="heat">
    /// The player's Heat when the run starts. High Heat fills the vault beyond the floor's loot
    /// budget, so replaying a seed exactly also needs the same Heat.
    /// </param>
    public IReadOnlyList<RunFloor> Generate(FloorDef theme, long seed, double heat = 0)
    {
        var timesSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        var floors = new List<RunFloor>();
        for (var number = theme.FirstFloor; number <= theme.LastFloor; number++)
        {
            var dungeon = EnrichVault(_dungeons.Generate(theme, number, seed), _heroes.VaultGoldMultiplier(heat));
            var population = _populator.Fill(dungeon, theme);
            floors.Add(new RunFloor(dungeon, population, _loot.Fill(dungeon, theme, population, timesSeen)));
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
