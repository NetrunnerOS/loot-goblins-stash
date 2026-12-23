using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Goblins;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Headless;

/// <summary>Finds floors that cannot be finished, or loot that nobody can ever get.</summary>
public sealed class FloorCheck(CatalogBundle catalog, Tuning tuning)
{
    private readonly RunGenerator _generator = new(catalog, tuning);

    /// <summary>
    /// Both body sizes must reach every way out without opening the hidden passage. A small goblin
    /// must reach all loot, and the Hobgoblin all loot outside the dens, which are not meant for it.
    /// </summary>
    /// <returns>What is wrong with the three floors of a run. Empty when all is well.</returns>
    public IReadOnlyList<string> Problems(int theme, long seed)
    {
        var problems = new List<string>();
        foreach (var floor in _generator.Generate(catalog.Floors.Values.Single(def => def.Index == theme), seed))
        {
            Check(floor, GoblinVariantId.SNEAK, problems);
            Check(floor, GoblinVariantId.HOBGOBLIN, problems);
        }

        return problems;
    }

    /// <summary>Checks one floor for one goblin.</summary>
    public void Check(RunFloor floor, GoblinVariantId id, List<string> problems)
    {
        var goblin = catalog.GoblinVariants[id];
        var closed = new FloorGraph(floor, goblin, tuning, passageOpen: false);
        Require(closed, floor.Population.WayHome.Tile, "the dumbwaiter");
        if (floor.Population.WayDown is { } down)
        {
            Require(closed, down.Tile, "the stairs");
        }

        var dens = floor.Dungeon.Dens.Select(den => den.Index).ToHashSet();
        FloorGraph? opened = null;
        foreach (var loot in floor.Contents.Loot)
        {
            if (loot.Bonus)
            {
                Require(opened ??= new FloorGraph(floor, goblin, tuning, passageOpen: true), loot.Tile, loot.Item.InstanceId);
            }
            else if (goblin.Ventilation.OneTileVents || !dens.Contains(loot.RoomIndex))
            {
                Require(closed, loot.Tile, loot.Item.InstanceId);
            }
        }

        void Require(FloorGraph graph, GridPoint tile, string what)
        {
            if (graph.SpotsNear(tile).Count == 0)
            {
                problems.Add($"Floor {floor.Dungeon.FloorNumber}, seed {floor.Dungeon.Seed}: the {id} cannot reach {what}.");
            }
        }
    }
}
