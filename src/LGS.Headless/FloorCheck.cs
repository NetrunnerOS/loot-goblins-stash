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
    /// <returns>
    /// What is wrong with the three floors of a first trip, and of a later one with treasure chests and with moods that
    /// take turns from seed to seed. Empty when all is well.
    /// </returns>
    public IReadOnlyList<string> Problems(int theme, long seed)
    {
        var problems = new List<string>();
        var def = catalog.Floors.Values.Single(def => def.Index == theme);
        foreach (var floor in _generator.Generate(def, seed).Concat(_generator.Generate(def, seed, ways: Ways(seed))))
        {
            Check(floor, GoblinVariantId.SNEAK, problems);
            Check(floor, GoblinVariantId.HOBGOBLIN, problems);
        }

        return problems;
    }

    /// <summary>How many floors <see cref="Problems"/> looks at.</summary>
    public const int FloorsPerSeed = 2 * FloorDef.FloorsPerTheme;

    private static Way[] Ways(long seed)
    {
        var moods = Enum.GetValues<MoodId>();
        return [.. Enumerable.Range(0, FloorDef.FloorsPerTheme).Select(floor =>
        {
            var mood = moods[(int)((seed + floor) % moods.Length)];

            // The last floor always has a dumbwaiter.
            return new Way(SquadId.VETERANS, mood == MoodId.NO_WAY_HOME && floor == FloorDef.FloorsPerTheme - 1 ? MoodId.CALM : mood)
            {
                Prize = PrizeId.TREASURE,
            };
        })];
    }

    /// <summary>Checks one floor for one goblin.</summary>
    public void Check(RunFloor floor, GoblinVariantId id, List<string> problems)
    {
        var goblin = catalog.GoblinVariants[id];
        var closed = new FloorGraph(floor, goblin, tuning, passageOpen: false);
        if (floor.HasWayHome)
        {
            Require(closed, floor.Population.WayHome.Tile, "the dumbwaiter");
        }

        if (floor.Population.WayDown is { } down)
        {
            Require(closed, down.Tile, "the stairs");
        }

        var dens = floor.Dungeon.Dens.Select(den => den.Index).ToHashSet();
        FloorGraph? opened = null;
        foreach (var loot in floor.Contents.Loot)
        {
            if (loot.Bonus && !floor.Contents.Chests.Contains(loot.Item.InstanceId))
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
