namespace LGS.Art.Tests;

public sealed class ColorTests
{
    // Reference pairs from Sharma, Wu and Dalal, "The CIEDE2000 Color-Difference Formula" (2005), table 1.
    [Theory]
    [InlineData(50, 2.6772, -79.7751, 50, 0, -82.7485, 2.0425)]
    [InlineData(50, -1.3802, -84.2814, 50, 0, -82.7485, 1.0000)]
    [InlineData(50, 0, 0, 50, -1, 2, 2.3669)]
    [InlineData(50, 2.49, -0.001, 50, -2.49, 0.0011, 7.2195)]
    [InlineData(50, 2.5, 0, 73, 25, -18, 27.1492)]
    [InlineData(60.2574, -34.0099, 36.2677, 60.4626, -34.1751, 39.4387, 1.2644)]
    [InlineData(22.7233, 20.0904, -46.694, 23.0331, 14.973, -42.5619, 2.0373)]
    [InlineData(2.0776, 0.0795, -1.135, 0.9033, -0.0636, -0.5514, 0.9082)]
    public void DeltaE_MatchesPublishedValues(
        double l1, double a1, double b1, double l2, double a2, double b2, double expected)
    {
        var first = new Lab(l1, a1, b1);
        var second = new Lab(l2, a2, b2);

        Assert.Equal(expected, ColorDifference.Ciede2000(first, second), 4);
        Assert.Equal(expected, ColorDifference.Ciede2000(second, first), 4);
    }

    [Fact]
    public void Lab_OfMidGrey_IsNeutral()
    {
        var lab = Lab.From(Rgba.FromHex("#777777"));

        Assert.Equal(50.03, lab.L, 1);
        Assert.Equal(0, lab.A, 1);
        Assert.Equal(0, lab.B, 1);
    }

    [Fact]
    public void RepoPalette_HasThirtySwatchesAndThreeProfiles()
    {
        var palette = TestArt.Palette;

        Assert.Equal(30, palette.Swatches.Count);
        Assert.Equal(Rgba.FromHex("#16141A"), palette.Ink);
        Assert.Equal(["PAINTERLY", "STANDARD", "STRICT"], palette.Profiles.Keys.Order());
        Assert.Equal(6.0, palette.Profiles["STRICT"].P95MaxDeltaE);
    }

    [Fact]
    public void Nearest_SnapsAnOffColourToItsSwatch()
    {
        var match = TestArt.Palette.Nearest(Rgba.FromHex("#D8A639"));

        Assert.Equal(Rgba.FromHex("#D9A738"), match.Color);
        Assert.InRange(match.DeltaE, 0.01, 1);
    }

    [Theory]
    [InlineData("\"inkSwatchId\": \"ink_primary\"", "\"inkSwatchId\": \"nope\"")]
    [InlineData("\"#F3EAD6\"", "\"#FFFFFF\"")]
    [InlineData("\"#F3EAD6\"", "\"F3EAD\"")]
    [InlineData("\"CIEDE2000\"", "\"CIE76\"")]
    public void BrokenPalette_IsRejected(string find, string replace)
    {
        var json = File.ReadAllText(TestArt.PalettePath).Replace(find, replace);

        Assert.Throws<ArtException>(() => Palette.Parse(json));
    }
}
