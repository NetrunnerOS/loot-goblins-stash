namespace LGS.Art.Tests;

public sealed class AtlasTests
{
    private const string Dagger = "batch-09/item/icon/002__notch-blade-rogue-dagger@1x.png";

    private static Dictionary<string, ArtImage> Sprites(int count, int size) => Enumerable.Range(0, count)
        .ToDictionary(index => $"s{index:000}", index => TestArt.Icon(size, size + index % 3 * 4));

    [Fact]
    public void Pages_ArePowersOfTwoWithinTheLimit()
    {
        var pages = AtlasPacker.Pack(Sprites(400, 140));

        Assert.True(pages.Count > 1);
        Assert.All(pages, page =>
        {
            Assert.True(int.IsPow2(page.Image.Width) && int.IsPow2(page.Image.Height));
            Assert.InRange(page.Image.Width, 1, 2048);
            Assert.InRange(page.Image.Height, 1, 2048);
        });
        Assert.Equal(400, pages.Sum(page => page.Placements.Count));
    }

    [Fact]
    public void Sprites_StayFourPixelsApartAndInsideThePage()
    {
        var page = Assert.Single(AtlasPacker.Pack(Sprites(40, 60)));
        var places = page.Placements.Values.ToArray();

        foreach (var a in places)
        {
            Assert.True(a.X >= 2 && a.Y >= 2 && a.X + a.Width + 2 <= page.Image.Width && a.Y + a.Height + 2 <= page.Image.Height);
            Assert.All(places.Where(b => b != a), b => Assert.True(
                a.X + a.Width + 4 <= b.X || b.X + b.Width + 4 <= a.X ||
                a.Y + a.Height + 4 <= b.Y || b.Y + b.Height + 4 <= a.Y));
        }
    }

    [Fact]
    public void EdgePixels_BleedTwoPixelsOutward()
    {
        var red = TestArt.Palette.Swatches["royal_crimson"];
        var image = new ArtImage(8, 8);
        Array.Fill(image.Pixels, red);

        var page = Assert.Single(AtlasPacker.Pack(new Dictionary<string, ArtImage> { ["a"] = image }));
        var place = page.Placements["a"];

        Assert.Equal(red, page.Image[place.X - 2, place.Y - 2]);
        Assert.Equal(red, page.Image[place.X + 9, place.Y + 9]);
        Assert.Equal(0, page.Image[place.X + 10, place.Y].A);
    }

    [Fact]
    public void OversizedSprite_IsRejected() => Assert.Throws<ArtException>(() =>
        AtlasPacker.Pack(new Dictionary<string, ArtImage> { ["big"] = new(2048, 10) }));

    [Fact]
    public void Build_IsTheSameEveryTime()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));

        var first = repo.Project.Build().Files;
        var second = repo.Project.Build().Files;

        Assert.Equal(first.Keys, second.Keys);
        Assert.All(first, file => Assert.Equal(file.Value, second[file.Key]));
    }

    [Fact]
    public void Build_GivesEveryItemAPicture_AndMarksPlaceholders()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));

        var manifest = repo.Project.Build().Manifest;

        Assert.All(TestArt.Items.Values, item =>
        {
            var entry = manifest.Entries[item.ArtKey];
            Assert.Equal((item.Footprint.Width * 48, item.Footprint.Height * 48), (entry.Width, entry.Height));
            Assert.Equal(item.Id != "002", entry.Placeholder);
        });
    }

    [Fact]
    public void Manifest_TellsWhichEdgesOfAFrameNeverRepeat()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));
        TestArt.Icon(64, 32).Save(repo.Runtime("batch-09/ui/button/normal@1x.png"));

        var manifest = repo.Project.Build().Manifest;

        Assert.Equal([8, 8, 8, 8], manifest.Entries["ui.button.normal"].Slice);
        Assert.Null(manifest.Entries["item.icon.002"].Slice);
    }

    [Fact]
    public void Atlas_HoldsTheExactPixelsOfTheArt()
    {
        using var repo = new TempRepo();
        var icon = TestArt.Icon();
        icon.Save(repo.Runtime(Dagger));

        var build = repo.Project.Build();
        var entry = build.Manifest.Entries["item.icon.002"];
        var atlas = ArtImage.Decode(build.Files[$"game/{entry.Atlas}"]);

        for (var y = 0; y < 48; y++)
        {
            for (var x = 0; x < 48; x++)
            {
                Assert.Equal(icon[x, y], atlas[entry.X + x, entry.Y + y]);
            }
        }
    }

    [Fact]
    public void SameKeyInTwoBatches_IsReported()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));
        TestArt.Icon().Save(repo.Runtime("batch-10/item/icon/002__other-slug@1x.png"));

        Assert.Contains(repo.Project.Validate(ArtGate.Dev), problem => problem.Rule == "duplicate" && problem.IsError);
        Assert.Throws<ArtException>(() => repo.Project.Build());
    }

    [Fact]
    public void StaleFiles_AreFoundUntilTheBuildIsWritten()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));
        Assert.NotEmpty(repo.Project.StaleFiles());

        repo.Project.WriteBuild();
        Assert.Empty(repo.Project.StaleFiles());
        Assert.Equal(1, repo.Project.CountPictures());

        TestArt.Icon(outline: 1).Save(repo.Runtime(Dagger));
        Assert.NotEmpty(repo.Project.StaleFiles());
    }

    [Fact]
    public void WriteBuild_RemovesPagesThatAreNoLongerUsed()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime("atlas/old_7.png"));
        Assert.Contains("game/assets/runtime/atlas/old_7.png", repo.Project.StaleFiles());

        repo.Project.WriteBuild();

        Assert.False(File.Exists(repo.Runtime("atlas/old_7.png")));
    }

    [Fact]
    public void Registry_ReadsTheManifest_AndFallsBackForUnknownKeys()
    {
        using var repo = new TempRepo();
        TestArt.Icon().Save(repo.Runtime(Dagger));
        repo.Project.WriteBuild();

        var registry = ArtRegistry.Parse(File.ReadAllText(Path.Combine(repo.Root, "manifests", "art", "art_manifest.json")));

        Assert.False(registry.Get("item.icon.002").Placeholder);
        Assert.Equal([0.5, 0.5], registry.Get("item.icon.002").Pivot);
        Assert.True(registry.Get("char.goblin.not-drawn-yet").Placeholder);
        Assert.False(registry.Contains("char.goblin.not-drawn-yet"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"version\":2,\"entries\":{}}")]
    public void Registry_RejectsABrokenManifest(string json) =>
        Assert.Throws<ArtException>(() => ArtRegistry.Parse(json));
}
