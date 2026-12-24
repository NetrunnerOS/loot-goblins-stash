namespace LGS.Art.Tests;

/// <summary>Checks the art that is really in the repository.</summary>
public sealed class RepoArtTests
{
    private static readonly ArtProject Project = ArtProject.Open(RepoPaths.Root());

    [Fact]
    public void FinishedArt_HasNoErrors() =>
        Assert.Empty(Project.Validate(ArtGate.Dev).Where(problem => problem.IsError));

    [Fact]
    public void AtlasesAndManifest_AreUpToDate() => Assert.True(
        Project.StaleFiles().Count == 0,
        "Art changed. Run: dotnet run --project tools/atlas-pack");

    /// <summary>The names that game/scripts/Stonework.cs asks for.</summary>
    [Theory]
    [InlineData("f1")]
    [InlineData("f2")]
    [InlineData("f3")]
    [InlineData("f4")]
    public void EveryTheme_HasAllTiles(string theme)
    {
        string[] sides = ["left", "right"];
        string[] heights = ["low", "mid", "tall"];
        string[] doors = ["cracked", "bolted"];
        string[] wanted =
        [
            .. Numbered("floor", 36), .. Numbered("vent", 9), .. Numbered("culvert", 9), .. Numbered("canal", 9),
            .. Numbered("rafters", 9), .. Numbered("pillar", 3), "stairs", .. doors.Select(door => $"slab.{door}"),
            .. sides.SelectMany(side => (string[])
            [
                $"grate.{side}", .. Numbered($"edge.{side}", 4), .. doors.Select(door => $"door.{door}.{side}"),
                .. heights.Select(height => $"cap.{height}.{side}"),
                .. heights.SelectMany(height => Numbered($"wall.{height}.{side}", 4)).SelectMany(wall => (string[])[wall, $"{wall}-start"]),
            ]),
        ];
        var there = Project.Build().Manifest.Entries;

        Assert.Empty(wanted.Where(name => !there.ContainsKey($"env.{theme}.{name}")));
    }

    /// <summary>The names that game/scripts/BodySprite.cs asks for.</summary>
    [Fact]
    public void Goblin_HasAllMoves()
    {
        string[] moving = ["walk", "run", "sneak", "heavy"];
        string[] still = ["stand", "crouch", "strain"];
        string[] wanted =
        [
            .. moving.SelectMany(move => new[] { "sw", "w", "s", "nw", "n" }.SelectMany(view => Numbered($"{move}.{view}", 8))),
            .. still.SelectMany(move => new[] { "sw", "nw", "n" }.SelectMany(view => Numbered($"{move}.{view}", 4))),
            "dead.sw.0",
        ];
        var there = Project.Build().Manifest.Entries;

        Assert.Empty(wanted.Where(name => !there.ContainsKey($"char.goblin.sneak.{name}")));
    }

    /// <summary>His blows are what game/scripts/Blows.cs asks for. Nobody has painted his back yet, so he has three views.</summary>
    [Theory]
    [InlineData("hobgoblin")]
    [InlineData("hobgoblin-bare")]
    public void Hobgoblin_HasAllMoves_WithAndWithoutAShield(string who)
    {
        string[] moving = ["walk", "run", "sneak", "heavy"];
        string[] still = ["stand", "crouch", "strain"];
        string[] wanted =
        [
            .. moving.SelectMany(move => new[] { "sw", "w", "s" }.SelectMany(view => Numbered($"{move}.{view}", 8))),
            .. still.SelectMany(move => Numbered($"{move}.sw", 4)),
            .. Numbered("sap.sw", 6), .. Numbered("parry.sw", 4), "dead.sw.0",
        ];
        var there = Project.Build().Manifest.Entries;

        Assert.Empty(wanted.Where(name => !there.ContainsKey($"char.goblin.{who}.{name}")));
    }

    /// <summary>He never walks, so he only breathes.</summary>
    [Fact]
    public void Barnaby_Breathes()
    {
        var there = Project.Build().Manifest.Entries;

        Assert.All(Numbered("stand.sw", 4), name => Assert.Contains($"char.denizen.barnaby.{name}", there.Keys));
    }

    private static IEnumerable<string> Numbered(string name, int count) => Enumerable.Range(0, count).Select(i => $"{name}.{i}");
}
