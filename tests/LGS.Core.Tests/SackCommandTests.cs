using LGS.Cli;

namespace LGS.Core.Tests;

public sealed class SackCommandTests
{
    private static (int ExitCode, string Output) Run(params string[] args)
    {
        var output = new StringWriter { NewLine = "\n" };
        var exitCode = SackCommand.Run(args, Path.Combine(RepoPaths.Root(), "data"), output);
        return (exitCode, output.ToString());
    }

    [Fact]
    public void PacksAndPrintsASack()
    {
        var (exitCode, output) = Run("SNEAK", "001@0,0", "041x150@1,0", "071@2,0r90", "pocket:046@1,0");

        Assert.Equal(0, exitCode);
        Assert.StartsWith(
            """
            Sneak sack, 5x4
              A B C . .
              A . C . .
              . . . . .
              . . . . .
            Secret pocket, 2x1
              . D

              A  #001 Rusted Squire’s Shortsword
              B  #041 Soggy Leather Coin Pouch x150
              C  #071 Parasitic Iron Gauntlet (locked)
              D  #046 Ruby Noble Signet Ring

            Carrying
            """.ReplaceLineEndings("\n"),
            output);
        Assert.Matches(@"Carrying [\d.]+ kg of [\d.]+ kg safe load, [A-Z_]+\n$", output);
    }

    [Fact]
    public void ReportsRefusedItems_AndStillPrintsTheRest()
    {
        var (exitCode, output) = Run("sneak", "003@0,0", "001@1,1");

        Assert.Equal(1, exitCode);
        Assert.StartsWith("001@1,1: OVERLAP\n", output);
        Assert.Contains("  A A . . .\n  A A . . .\n", output);
    }

    [Theory]
    [InlineData()]
    [InlineData("DRAGON")]
    [InlineData("0")]
    [InlineData("SNEAK", "sword")]
    [InlineData("SNEAK", "001@0,0r45")]
    [InlineData("SNEAK", "999@0,0")]
    [InlineData("SNEAK", "041x151@0,0")]
    [InlineData("SNEAK", "041x99999999999@0,0")]
    public void ExplainsBadInput(params string[] args)
    {
        var (exitCode, output) = Run(args);

        Assert.Equal(2, exitCode);
        Assert.Contains("Usage:", output);
    }
}
