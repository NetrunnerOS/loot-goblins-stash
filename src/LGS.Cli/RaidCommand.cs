using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Cli;

/// <summary>Plays many stash raids with no screen, and adds them up.</summary>
public static class RaidCommand
{
    private const string Usage = """
        Usage: raid <level 1-5> x<raids> [u<burrow upgrades 0-4>] [bait % of the stash]    without a share it tries 2, 8 and 16%
        """;

    private static readonly (string Name, DefenderSkill Skill)[] Skills =
        [("clumsy", DefenderSkill.Clumsy), ("average", DefenderSkill.Average), ("good", DefenderSkill.Good)];

    /// <returns>0, or 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        try
        {
            if (args is not [var levelText, ['x', .. var raidsText], .. var rest])
            {
                throw new FormatException("Unknown command.");
            }

            var (upgrades, bait) = rest is [['u', .. var built], .. var others] ? (Number(built), others) : (0, rest);
            if (bait.Length > 1)
            {
                throw new FormatException("Unknown command.");
            }

            var (level, raids) = (Number(levelText), Number(raidsText));
            ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 5);
            ArgumentOutOfRangeException.ThrowIfLessThan(raids, 1);
            ArgumentOutOfRangeException.ThrowIfNegative(upgrades);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(upgrades, RaidRules.TopBurrowLevel);

            var trial = new RaidTrial(
                CatalogLoader.LoadFromDirectory(dataRoot), TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json")));
            foreach (var (name, skill) in Skills)
            {
                foreach (var share in bait.Length == 0 ? [2, 8, 16] : new[] { Number(bait[0]) })
                {
                    var results = new RaidTrialResult[raids];
                    Parallel.For(0, results.Length, seed => results[seed] = trial.Play(level, skill, share / 100.0, seed, upgrades));
                    output.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{name,-8} bait {share,2}%  repel {Share(RaidOutcome.TOTAL_REPEL),4:0%}  con {Share(RaidOutcome.SUCCESSFUL_CON),4:0%}  breach {Share(RaidOutcome.SANCTUM_BREACH),4:0%}  {results.Average(raid => raid.ChangeGP),6:0} GP  {results.Average(raid => raid.Seconds),3:0} s"));

                    double Share(RaidOutcome outcome) => (double)results.Count(raid => raid.Raid.Outcome == outcome) / results.Length;
                }
            }

            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            output.WriteLine(ex.Message);
            output.WriteLine(Usage);
            return 2;
        }
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
