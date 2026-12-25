using System.Diagnostics;
using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Cli;

/// <summary>Plays whole runs with no screen, replays recorded ones, and checks many dungeons.</summary>
public static class RunCommand
{
    private const string Usage = """
        Usage: play <goblin> <theme 1-4> [seed] [replay file]    plays one run and can record it
               play <goblin> <theme 1-4> x<runs> [max load]      plays many and adds them up (max load 1 is the safe load)
               replay <replay file>                              plays a recording again and compares it
               check <seeds>                                     looks for dungeons that cannot be finished
        """;

    /// <returns>0 when all went well, 1 when a replay differs or a dungeon is broken, 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        var catalog = CatalogLoader.LoadFromDirectory(dataRoot);
        var tuning = TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json"));
        try
        {
            return args switch
            {
                ["play", var goblin, var theme, ['x', .. var runs]] =>
                    PlayMany(Setup(goblin, theme), Number(runs), 1, catalog, tuning, output),
                ["play", var goblin, var theme, ['x', .. var runs], var load] =>
                    PlayMany(Setup(goblin, theme), Number(runs), Decimal(load), catalog, tuning, output),
                ["play", var goblin, var theme] =>
                    PlayOne(Setup(goblin, theme) with { Seed = RandomStream.FreshSeed() }, null, catalog, tuning, output),
                ["play", var goblin, var theme, var seed] =>
                    PlayOne(Setup(goblin, theme) with { Seed = Number(seed) }, null, catalog, tuning, output),
                ["play", var goblin, var theme, var seed, var file] =>
                    PlayOne(Setup(goblin, theme) with { Seed = Number(seed) }, file, catalog, tuning, output),
                ["replay", var file] => PlayAgain(file, catalog, tuning, output),
                ["check", var seeds] => CheckFloors(Number(seeds), catalog, tuning, output),
                _ => throw new FormatException("Unknown command."),
            };
        }
        catch (Exception ex) when (ex is ReplayException or IOException or UnauthorizedAccessException)
        {
            output.WriteLine(ex.Message);
            return 2;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            output.WriteLine(ex.Message);
            output.WriteLine(Usage);
            return 2;
        }
    }

    private static int PlayOne(RunSetup setup, string? file, CatalogBundle catalog, Tuning tuning, TextWriter output)
    {
        var run = new HeadlessRun(catalog, tuning, setup);
        new AutoPlayer(run, catalog, tuning).PlayToEnd();
        Print(run, output);
        if (file is not null)
        {
            File.WriteAllText(file, run.ToReplay().ToJson());
            output.WriteLine($"Recorded in {file}");
        }

        return 0;
    }

    private static int PlayAgain(string file, CatalogBundle catalog, Tuning tuning, TextWriter output)
    {
        var check = Replay.FromJson(File.ReadAllText(file)).Check(catalog, tuning);
        Print(check.Stage, output);
        output.WriteLine(check.Matches
            ? "The replay matches."
            : $"The replay differs after {check.DifferentAfterSeconds} s. The game's rules or data may have changed since.");
        return check.Matches ? 0 : 1;
    }

    private static int PlayMany(
        RunSetup setup, long runs, double maxLoad, CatalogBundle catalog, Tuning tuning, TextWriter output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runs);
        var played = new (RunEnd End, double Minutes, int NetGP, bool Spotted)[runs];
        Parallel.For(0, runs, seed =>
        {
            var run = new HeadlessRun(catalog, tuning, setup with { Seed = seed });
            var trip = run.Campaign.Run!;
            var result = new AutoPlayer(run, catalog, tuning, maxLoad).PlayToEnd();
            played[seed] = (result.End, Minutes(run), result.NetGP, trip.Spotted);
        });

        foreach (var end in Enum.GetValues<RunEnd>())
        {
            var some = played.Where(run => run.End == end).ToArray();
            output.WriteLine(some.Length == 0
                ? $"{end,-9}  none"
                : Text($"{end,-9} {(double)some.Length / runs,5:0%}, {some.Average(run => run.Minutes):0.0} minutes, {some.Average(run => run.NetGP):0} GP on average"));
        }

        output.WriteLine(Text($"Spotted in {(double)played.Count(run => run.Spotted) / runs:0%} of {runs} runs"));
        return 0;
    }

    private static int CheckFloors(long seeds, CatalogBundle catalog, Tuning tuning, TextWriter output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seeds);
        var clock = Stopwatch.StartNew();
        var check = new FloorCheck(catalog, tuning);
        var problems = new string[seeds][];
        Parallel.For(0, seeds, seed => problems[seed] =
            [.. Enumerable.Range(1, FloorDef.ThemeCount).SelectMany(theme => check.Problems(theme, seed))]);
        var found = problems.SelectMany(list => list).ToArray();
        foreach (var problem in found.Take(20))
        {
            output.WriteLine(problem);
        }

        output.WriteLine(Text(
            $"{found.Length} problems on {seeds * FloorDef.ThemeCount * FloorCheck.FloorsPerSeed} floors from {seeds} seeds, in {clock.Elapsed.TotalSeconds:0} s"));
        return found.Length == 0 ? 0 : 1;
    }

    private static void Print(HeadlessStage stage, TextWriter output)
    {
        output.WriteLine(stage.Start.Raid is { } raid
            ? $"{raid.Defender.Goblin} against raiders of level {raid.Level}, seed {raid.Seed}"
            : $"{stage.Start.Run!.Goblin} from Floor {stage.Start.Run.Floor}, seed {stage.Start.Run.Seed}");
        var minutes = Text($"{Minutes(stage):0.0} minutes");
        if (stage is HeadlessRun { Result: { } result })
        {
            output.WriteLine(Text(
                $"{result.End} after {minutes}: {result.NetGP} GP, kept {result.Kept.Count} items, lost {result.Lost.Count}, +{result.HeatGained:0.##} Heat"));
        }
        else if (stage is HeadlessRaid { Result: { } end })
        {
            output.WriteLine(
                $"{end.Outcome} after {minutes}: lost {end.LostBait.Count + end.Stolen.Count} items and {end.StolenGold} GP, {end.Gear.Count} items of gear");
        }

        output.WriteLine($"Fingerprint {stage.Fingerprints.LastOrDefault("none")}");
    }

    private static double Minutes(HeadlessStage stage) => stage.Ticks * HeadlessStage.TickSeconds / 60;

    private static RunSetup Setup(string goblin, string theme) =>
        Number(theme) is >= 1 and <= FloorDef.ThemeCount and var number
            ? new RunSetup(Enum.Parse<GoblinVariantId>(goblin, ignoreCase: true), (int)number, 0)
            : throw new FormatException($"There is no theme {theme}.");

    private static long Number(string text) => long.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    private static double Decimal(string text) =>
        double.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
