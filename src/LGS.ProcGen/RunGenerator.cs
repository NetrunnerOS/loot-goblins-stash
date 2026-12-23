using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// Builds the three floors of a run. They are filled in order, because an item that has already
/// turned up in the run becomes less likely on later floors.
/// </summary>
public sealed class RunGenerator
{
    private readonly DungeonGenerator _dungeons;
    private readonly LootPlacer _loot;

    public RunGenerator(CatalogBundle catalog, Tuning tuning)
    {
        _dungeons = new DungeonGenerator(tuning);
        _loot = new LootPlacer(catalog, tuning);
    }

    public IReadOnlyList<RunFloor> Generate(FloorDef theme, long seed)
    {
        var timesSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        var floors = new List<RunFloor>();
        for (var number = theme.FirstFloor; number <= theme.LastFloor; number++)
        {
            var dungeon = _dungeons.Generate(theme, number, seed);
            floors.Add(new RunFloor(dungeon, _loot.Fill(dungeon, theme, timesSeen)));
        }

        return floors;
    }
}
