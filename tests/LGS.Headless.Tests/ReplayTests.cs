using LGS.Cli;
using LGS.Core.Model;

namespace LGS.Headless.Tests;

public sealed class ReplayTests
{
    private static readonly Replay Recorded = Samples.Play(new RunSetup(GoblinVariantId.SNEAK, 1, 1)).ToReplay();

    [Fact]
    public void ASmallChange_IsNoticed_AndPlaced()
    {
        // One move goes on for a tick longer.
        var at = Enumerable.Range(0, Recorded.Actions.Count).First(i => i > 100 && Recorded.Actions[i] is Go);
        var actions = Recorded.Actions.ToArray();
        actions[at] = (Go)actions[at] with { Ticks = ((Go)actions[at]).Ticks + 1 };
        var ticks = Recorded.Actions.Take(at).OfType<Go>().Sum(go => go.Ticks);

        var check = (Recorded with { Actions = actions }).Check(Samples.Catalog, Samples.Balance);

        Assert.False(check.Matches);
        Assert.InRange(check.DifferentAfterSeconds!.Value, (ticks / 10) - 10, (ticks / 10) + 1);
    }

    [Fact]
    public void ARecordingThatStopsEarlyOrGoesOn_DoesNotMatch()
    {
        var early = Recorded with { Actions = [.. Recorded.Actions.Take(200)] };
        Assert.False(early.Check(Samples.Catalog, Samples.Balance).Matches);

        var shorter = Recorded with { Fingerprints = [.. Recorded.Fingerprints.SkipLast(1)] };
        Assert.False(shorter.Check(Samples.Catalog, Samples.Balance).Matches);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"version":1,"actions":[{"do":"fly"}]}""")]
    public void SomethingElse_IsRefused(string json) => Assert.Throws<ReplayException>(() => Replay.FromJson(json));

    [Fact]
    public void AnotherVersion_IsRefused() => Assert.Throws<ReplayException>(
        () => Replay.FromJson((Recorded with { Version = Replay.CurrentVersion + 1 }).ToJson()));

    [Fact]
    public void Commands_RecordReplayAndCheck()
    {
        var file = Path.GetTempFileName();
        try
        {
            var played = Command(0, "play", "sneak", "1", "1", file);
            Assert.Contains(Recorded.Fingerprints[^1], played);
            Assert.Contains("The replay matches.", Command(0, "replay", file));

            File.WriteAllText(file, (Recorded with { Actions = [.. Recorded.Actions.Take(200)] }).ToJson());
            Assert.Contains("The replay differs after", Command(1, "replay", file));

            File.WriteAllText(file, "?");
            Command(2, "replay", file);
        }
        finally
        {
            File.Delete(file);
        }

        Assert.Contains("0 problems on 24 floors", Command(0, "check", "2"));
        Assert.Contains("of 2 runs", Command(0, "play", "sneak", "1", "x2"));
        Command(2, "play", "sneak", "5");
        Command(2, "play", "nobody", "1");
        Command(2, "check", "0");
        Command(2, "replay", file + ".missing");
    }

    private static string Command(int code, params string[] args)
    {
        var output = new StringWriter();
        Assert.Equal(code, RunCommand.Run(args, Samples.DataRoot, output));
        return output.ToString();
    }
}
