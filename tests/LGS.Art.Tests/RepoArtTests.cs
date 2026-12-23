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
}
