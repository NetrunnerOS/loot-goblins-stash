namespace LGS.Art.Tests;

public sealed class FixerTests
{
    private const string Dagger = "batch-09/item/icon/002__notch-blade-rogue-dagger@1x.png";

    [Fact]
    public void Fix_SnapsColoursAddsTheOutlineAndKeepsTransparency()
    {
        var raw = TestArt.Icon(outline: 0);
        raw[20, 20] = Rgba.FromHex("#D8A639");
        raw[21, 20] = Rgba.FromHex("#FFFFFF");

        var result = ArtFixer.Fix(raw, TestArt.Palette, TestArt.Palette.Profiles["STRICT"], needsOutline: true);

        Assert.Empty(TestArt.Validator.Check(Dagger["batch-09/".Length..], result, ArtGate.SwapFinal));
        Assert.Equal(TestArt.Palette.Swatches["hoard_gold"], result[20, 20]);
        Assert.Equal(TestArt.Palette.Ink, result[5, 20]);
        Assert.Equal(TestArt.Palette.Swatches["hoard_gold"], result[6, 20]);
        Assert.Equal(0, result[3, 20].A);
    }

    [Fact]
    public void Fix_LeavesAGoodOutlineAlone()
    {
        var raw = TestArt.Icon(outline: 1);

        var result = ArtFixer.Fix(raw, TestArt.Palette, TestArt.Palette.Profiles["STRICT"], needsOutline: true);

        Assert.Equal(raw.Pixels, result.Pixels);
    }

    [Fact]
    public void FixBatch_WritesRuntimeArtAndRecordsItsSource()
    {
        using var repo = new TempRepo();
        TestArt.Icon(outline: 0).Save(repo.Source(Dagger));

        var written = repo.Project.FixBatch("batch-09");

        Assert.Equal([Dagger], written);
        Assert.Empty(repo.Project.Validate(ArtGate.SwapFinal));
        var origin = repo.Project.Build().Manifest.Entries["item.icon.002"];
        Assert.Equal($"game/assets/source/{Dagger}", origin.QuantizedFrom);
        Assert.Equal(ArtProject.Sha256(File.ReadAllBytes(repo.Source(Dagger))), origin.SourceSha256);
    }

    [Fact]
    public void FixBatch_NeverReplacesFinishedArt()
    {
        using var repo = new TempRepo();
        TestArt.Icon(outline: 0).Save(repo.Source(Dagger));
        TestArt.Icon(outline: 1).Save(repo.Runtime(Dagger));
        var before = File.ReadAllBytes(repo.Runtime(Dagger));

        var error = Assert.Throws<ArtException>(() => repo.Project.FixBatch("batch-09"));

        Assert.Contains(Dagger, error.Message);
        Assert.Equal(before, File.ReadAllBytes(repo.Runtime(Dagger)));
    }

    [Theory]
    [InlineData("../data")]
    [InlineData("atlas")]
    [InlineData("missing")]
    public void FixBatch_RejectsAnUnusableBatchName(string batch)
    {
        using var repo = new TempRepo();

        Assert.Throws<ArtException>(() => repo.Project.FixBatch(batch));
    }
}
