using LGS.Core.Model;

namespace LGS.Art.Tests;

/// <summary>Checks the art that is really in the repository.</summary>
public sealed class RepoArtTests
{
    private static readonly ArtProject Project = ArtProject.Open(RepoPaths.Root());

    /// <summary>Everything that the game can ask for, packed once for all tests.</summary>
    private static readonly Lazy<IReadOnlyCollection<string>> There = new(() => Project.Build().Manifest.Entries.Keys.ToHashSet());

    /// <summary>The ways that someone who walks is painted from.</summary>
    private static readonly string[] Walking = ["sw", "w", "s", "nw", "n"];

    /// <summary>Someone who stands still turns a little toward the viewer.</summary>
    private static readonly string[] Standing = ["sw", "nw", "n"];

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
        var there = There.Value;

        Assert.Empty(wanted.Where(name => !there.Contains($"env.{theme}.{name}")));
    }

    /// <summary>The names that game/scripts/BodySprite.cs asks for.</summary>
    [Fact]
    public void Goblin_HasAllMoves()
    {
        string[] moving = ["walk", "run", "sneak", "heavy"];
        string[] still = ["stand", "crouch", "strain"];
        string[] wanted =
        [
            .. moving.SelectMany(move => Walking.SelectMany(view => Numbered($"{move}.{view}", 8))),
            .. still.SelectMany(move => Standing.SelectMany(view => Numbered($"{move}.{view}", 4))),
            "dead.sw.0",
        ];
        var there = There.Value;

        Assert.Empty(wanted.Where(name => !there.Contains($"char.goblin.sneak.{name}")));
    }

    /// <summary>His blows are what game/scripts/Blows.cs asks for.</summary>
    [Theory]
    [InlineData("hobgoblin")]
    [InlineData("hobgoblin-bare")]
    public void Hobgoblin_HasAllMoves_WithAndWithoutAShield(string who)
    {
        string[] moving = ["walk", "run", "sneak", "heavy"];
        string[] still = ["stand", "crouch", "strain"];
        string[] wanted =
        [
            .. moving.SelectMany(move => Walking.SelectMany(view => Numbered($"{move}.{view}", 8))),
            .. still.SelectMany(move => Standing.SelectMany(view => Numbered($"{move}.{view}", 4))),
            .. new[] { "sw", "nw" }.SelectMany(view => Numbered($"sap.{view}", 6).Concat(Numbered($"parry.{view}", 4))),
            "dead.sw.0",
        ];
        var there = There.Value;

        Assert.Empty(wanted.Where(name => !there.Contains($"char.goblin.{who}.{name}")));
    }

    /// <summary>Barnaby never walks, and the Carrion Rooks perch the same way whoever looks at them.</summary>
    [Fact]
    public void EveryMonster_WalksStandsAndLiesDown()
    {
        var there = There.Value;
        var missing =
            from id in Enum.GetValues<DenizenId>()
            where id != DenizenId.BARNABY
            let views = id == DenizenId.CARRION_ROOKS ? ["sw"] : Standing
            from name in (string[])
            [
                .. Walking.SelectMany(view => Numbered($"walk.{view}", 8)),
                .. views.SelectMany(view => Numbered($"stand.{view}", 4)),
                "dead.sw.0",
                .. id == DenizenId.CARRION_ROOKS ? ["perch.sw.0"] : Array.Empty<string>(),
            ]
            let key = $"char.denizen.{id.ToString().ToLowerInvariant().Replace('_', '-')}.{name}"
            where !there.Contains(key)
            select key;

        Assert.Empty(missing);
    }

    /// <summary>He never walks, so he only breathes.</summary>
    [Fact]
    public void Barnaby_Breathes()
    {
        var there = There.Value;

        Assert.All(Numbered("stand.sw", 4), name => Assert.Contains($"char.denizen.barnaby.{name}", there));
    }

    private static IEnumerable<string> Numbered(string name, int count) => Enumerable.Range(0, count).Select(i => $"{name}.{i}");
}
