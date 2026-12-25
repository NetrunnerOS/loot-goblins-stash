using LGS.Core.Model;

namespace LGS.Headless.Tests;

/// <summary>
/// Plays whole runs and locks how they end, so that a change in any rule, number or dungeon shows up. To accept a
/// deliberate change, run the tests once with LGS_UPDATE_CONTRACTS=1 and commit docs/contracts/golden-replays.txt.
/// </summary>
public sealed class GoldenReplayTests
{
    private static readonly (RunSetup Setup, double MaxLoad)[] Runs =
    [
        (new RunSetup(GoblinVariantId.SNEAK, 1, 1), 1),
        (new RunSetup(GoblinVariantId.HOARDER, 2, 2), 1.6),
        (new RunSetup(GoblinVariantId.ALCHEMIST, 3, 3), 1),
        (new RunSetup(GoblinVariantId.PRY_RAT, 4, 4, Heat: 80), 1),
        (new RunSetup(GoblinVariantId.HOBGOBLIN, 1, 5), 1.3),
        (new RunSetup(GoblinVariantId.SNEAK, 4, 999_999_999_999), 1.6),
        (new RunSetup(GoblinVariantId.HOARDER, 1, 6) { Perks = [8, 9, 11, 12, 26] }, 1.5),
        (new RunSetup(GoblinVariantId.PRY_RAT, 2, 7) { Perks = [20, 22, 24, 27, 28] }, 1),
        (new RunSetup(GoblinVariantId.SNEAK, 2, 11) { TripsBefore = 1 }, 1),
        (new RunSetup(GoblinVariantId.HOARDER, 3, 12) { TripsBefore = 5 }, 1.3),
        (new RunSetup(GoblinVariantId.ALCHEMIST, 4, 13, Heat: 40) { TripsBefore = 9 }, 1),
        (new RunSetup(GoblinVariantId.HOBGOBLIN, 3, 14) { TripsBefore = 9 }, 1.3),
    ];

    [Fact]
    public void WholeRuns_ReplayExactly_AndMatchTheGoldenOnes()
    {
        var lines = Runs.AsParallel().AsOrdered().Select(entry =>
        {
            var (setup, load) = entry;
            var run = Samples.Play(setup, load);
            var check = Replay.FromJson(run.ToReplay().ToJson()).Check(Samples.Catalog, Samples.Balance);
            Assert.True(check.Matches, $"{setup} differs after {check.DifferentAfterSeconds} s.");
            Assert.Equal(run.Result!.End, ((HeadlessRun)check.Stage).Result!.End);
            Assert.Equal(run.Ticks, check.Stage.Ticks);
            return $"{setup.Goblin} theme {setup.Theme} seed {setup.Seed} heat {setup.Heat} perks [{string.Join(' ', setup.Perks)}] {Ways(run)}" +
                $"{run.Result.End} after {run.Ticks} ticks {run.Fingerprints[^1]}";
        }).ToArray();

        var path = Path.Combine(Samples.Root, "docs", "contracts", "golden-replays.txt");
        if (Environment.GetEnvironmentVariable("LGS_UPDATE_CONTRACTS") == "1")
        {
            File.WriteAllText(path, string.Join('\n', lines) + "\n");
        }

        Assert.Equal(File.ReadAllLines(path), lines);
    }

    /// <summary>The ways chosen, on trips where there was something to choose.</summary>
    private static string Ways(HeadlessRun run)
    {
        var ways = run.ToReplay().Actions.OfType<TakeWay>().Select(way => $"{way.Squad}/{way.Mood}").ToArray();
        return ways.Length == 0 ? "" : $"ways [{string.Join(' ', ways)}] ";
    }
}
