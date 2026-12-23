using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Cli;

/// <summary>Walks a hero squad through a dungeon and prints how it reacts to a goblin on its route.</summary>
public static class SquadCommand
{
    private const double StepSeconds = 0.1;
    private const double MaxSeconds = 600;

    private const string Usage = """
        Usage: squad <floor 1-12> [seed] [heat 0-100]
          A Sneak stands halfway along the heroes' route, then vanishes once hunted for 3 seconds.
        """;

    /// <returns>0 when a walk was printed, 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        var catalog = CatalogLoader.LoadFromDirectory(dataRoot);
        var tuning = TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json"));
        var number = 0;
        var theme = args.Length is >= 1 and <= 3 && int.TryParse(args[0], out number) ? catalog.ThemeOf(number) : null;
        var seed = RandomStream.FreshSeed();
        var heat = 0;
        if (theme is null ||
            (args.Length > 1 && !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out seed)) ||
            (args.Length > 2 && !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out heat)) ||
            heat > tuning.Value("heat.max"))
        {
            output.WriteLine(Usage);
            return 2;
        }

        var dungeon = new DungeonGenerator(catalog, tuning).Generate(theme, number, seed);
        var level = new HeroRules(tuning).Level(theme.HeroLevelOn(number), heat);
        Print(dungeon, new HeroSquad(dungeon, catalog.Heroes, level, tuning), catalog, output);
        return 0;
    }

    private static void Print(Dungeon dungeon, HeroSquad squad, CatalogBundle catalog, TextWriter output)
    {
        output.WriteLine($"Floor {dungeon.FloorNumber}, seed {dungeon.Seed}, level {squad.Level} heroes: " +
            string.Join(", ", squad.Heroes.Select(hero => $"{hero.Def.DisplayName} {hero.MaxHealth} health")));

        var route = new HeroMap(dungeon).Route;
        GoblinPresence? goblin = new(
            route[route.Count / 2],
            DetectionRules.Visibility(catalog.GoblinVariants[GoblinVariantId.SNEAK], Posture.STAND),
            NoiseRadiusM: 0);
        var huntedFor = 0.0;
        var states = squad.Heroes.Select(squad.StateOf).ToArray();
        for (var step = 1; step * StepSeconds <= MaxSeconds && squad.ProgressM < squad.RouteLengthM; step++)
        {
            squad.Step(StepSeconds, goblin);
            var time = step * StepSeconds;
            for (var i = 0; i < states.Length; i++)
            {
                var hero = squad.Heroes[i];
                if (squad.StateOf(hero) != states[i])
                {
                    states[i] = squad.StateOf(hero);
                    Log(time, $"{hero.Def.DisplayName,-8} {states[i],-11} suspicion {hero.Meter:0}");
                }
            }

            huntedFor += states.Contains(HeroState.GOBLIN_HUNT) ? StepSeconds : 0;
            if (goblin is not null && huntedFor >= 3)
            {
                goblin = null;
                Log(time, "The goblin vanishes");
            }
        }

        output.WriteLine(squad.ProgressM < squad.RouteLengthM
            ? $"Stopped after {MaxSeconds:0} s"
            : $"The squad reached the end of its {squad.RouteLengthM:0} m route");

        void Log(double time, string text) =>
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{time,6:0.0} s  {text}"));
    }
}
