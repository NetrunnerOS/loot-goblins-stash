namespace LGS.Art.Tests;

public sealed class ValidatorTests
{
    private const string Dagger = "item/icon/002__notch-blade-rogue-dagger@1x.png";

    private static IReadOnlyList<ArtProblem> Check(string path, ArtImage image, ArtGate gate = ArtGate.SwapFinal) =>
        TestArt.Validator.Check(path, image, gate);

    private static void AssertOnly(string rule, IReadOnlyList<ArtProblem> problems) =>
        Assert.Equal([rule], problems.Select(problem => problem.Rule));

    [Theory]
    [InlineData("item/icon/001__rusted-squires-shortsword@1x.png", "item.icon.001")]
    [InlineData("fx/actor/acid@1x.png", "fx.actor.acid")]
    [InlineData("fx/item/cursed-back-1__2x3@1x.png", "fx.item.cursed-back-1.2x3")]
    [InlineData("ui/sack/panel__burlap@1x.png", "ui.sack.panel")]
    public void Path_GivesTheLogicalKey(string path, string key) =>
        Assert.Equal(key, TestArt.Classes.Resolve(path).Key);

    [Theory]
    [InlineData("env/f1/wall.tall.left.0@1x.png", 32, 96)]
    [InlineData("env/f4/floor.35@1x.png", 64, 32)]
    [InlineData("env/prop/dumbwaiter@1x.png", 64, 96)]
    public void TileCanvas_DependsOnThePieceAndNotOnTheTheme(string path, int width, int height)
    {
        Assert.Empty(Check(path, TestArt.Icon(width, height)));
        AssertOnly("canvas", Check(path, TestArt.Icon(48, 48)));
    }

    [Theory]
    [InlineData("item/icon/001.png")]
    [InlineData("001__sword@1x.png")]
    [InlineData("item/icon/Sword@1x.png")]
    public void BadFileName_IsReported(string path) => AssertOnly("name", Check(path, TestArt.Icon()));

    [Fact]
    public void UnknownClass_IsReported() => AssertOnly("class", Check("music/loop/a@1x.png", TestArt.Icon()));

    [Fact]
    public void UnknownItem_IsReported() => AssertOnly("item", Check("item/icon/109__ghost@1x.png", TestArt.Icon()));

    [Fact]
    public void GoodIcon_HasNoProblems() => Assert.Empty(Check(Dagger, TestArt.Icon()));

    [Fact]
    public void IconCanvas_MustMatchTheItemsSackSquares()
    {
        AssertOnly("canvas", Check(Dagger, TestArt.Icon(96, 48)));
        Assert.Empty(Check("item/icon/001__rusted-squires-shortsword@1x.png", TestArt.Icon(48, 96)));
    }

    [Fact]
    public void OverlayCanvas_MustMatchTheSizeInItsName() =>
        AssertOnly("canvas", Check("fx/item/royal__2x2@1x.png", TestArt.Icon()));

    [Fact]
    public void OnlyOneTimesScale_IsAccepted() =>
        AssertOnly("scale", Check("item/icon/002__notch-blade-rogue-dagger@2x.png", TestArt.Icon(96, 96)));

    [Theory]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    public void PureBlackAndWhite_AreErrorsEvenInDev(string hex)
    {
        var icon = TestArt.Icon();
        icon[20, 20] = Rgba.FromHex(hex);

        var problem = Assert.Single(Check(Dagger, icon, ArtGate.Dev));
        Assert.Equal("banned-colour", problem.Rule);
        Assert.True(problem.IsError);
    }

    [Fact]
    public void OffPaletteArt_WarnsInDevAndFailsAtTheFinalGate()
    {
        var icon = TestArt.Icon();
        for (var x = 10; x < 38; x++)
        {
            for (var y = 10; y < 38; y++)
            {
                icon[x, y] = Rgba.FromHex("#00FFFF");
            }
        }

        var dev = Check(Dagger, icon, ArtGate.Dev);
        var final = Check(Dagger, icon);

        AssertOnly("palette", dev);
        Assert.False(dev[0].IsError);
        Assert.True(Assert.Single(final).IsError);
    }

    [Fact]
    public void AFewStrayPixels_AreWithinTolerance()
    {
        var icon = TestArt.Icon();
        icon[20, 20] = Rgba.FromHex("#00FFFF");

        Assert.Empty(Check(Dagger, icon));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void OutlineOutsideOneToThreePixels_IsReported(int outline) =>
        AssertOnly("outline", Check(Dagger, TestArt.Icon(outline: outline)));

    [Fact]
    public void IconTouchingItsMargin_IsReported()
    {
        var icon = TestArt.Icon();
        for (var x = 0; x < 6; x++)
        {
            icon[x, 24] = TestArt.Palette.Ink;
        }

        AssertOnly("margin", Check(Dagger, icon));
    }

    [Fact]
    public void SeeThroughInterior_IsReported_ButASoftEdgeIsNot()
    {
        var icon = TestArt.Icon();
        icon[4, 20] = TestArt.Palette.Ink with { A = 120 };
        Assert.Empty(Check(Dagger, icon));

        icon[20, 20] = icon[20, 20] with { A = 120 };
        AssertOnly("alpha", Check(Dagger, icon));
    }

    [Theory]
    [InlineData(52, "slice")]
    [InlineData(56, null)]
    public void Frame_NeedsAMiddleThatCanRepeat(int size, string? rule)
    {
        // The burlap panel keeps 26 px on every side.
        var problems = Check("ui/sack/panel@1x.png", TestArt.Icon(size, size));

        Assert.Equal(rule, problems.SingleOrDefault()?.Rule);
    }

    [Fact]
    public void EmptyPicture_IsReported() => AssertOnly("empty", Check(Dagger, new ArtImage(48, 48)));
}
