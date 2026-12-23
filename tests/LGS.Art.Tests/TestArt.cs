using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Art.Tests;

internal static class TestArt
{
    public static string PalettePath => Path.Combine(RepoPaths.Root(), "manifests", "art", "palette.json");

    public static Palette Palette { get; } = Palette.Parse(File.ReadAllText(PalettePath));

    public static ArtClasses Classes { get; } =
        ArtClasses.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root(), "manifests", "art", "art-classes.json")));

    public static IReadOnlyDictionary<string, ItemDef> Items { get; } =
        CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data")).Items;

    public static ArtValidator Validator { get; } = new(Palette, Classes, Items);

    /// <summary>A gold block with a correct 2 px ink outline, 4 px in from the canvas edge.</summary>
    public static ArtImage Icon(int width = 48, int height = 48, int outline = 2)
    {
        var image = new ArtImage(width, height);
        for (var y = 4; y < height - 4; y++)
        {
            for (var x = 4; x < width - 4; x++)
            {
                var depth = Math.Min(Math.Min(x - 4, width - 5 - x), Math.Min(y - 4, height - 5 - y));
                image[x, y] = depth < outline ? Palette.Ink : Palette.Swatches["hoard_gold"];
            }
        }

        return image;
    }
}

/// <summary>A throwaway copy of the repository's art folders.</summary>
internal sealed class TempRepo : IDisposable
{
    public TempRepo()
    {
        foreach (var file in new[] { "data", "manifests/art" }.SelectMany(folder => Directory.EnumerateFiles(
                     Path.Combine(RepoPaths.Root(), folder), "*.json", SearchOption.AllDirectories)))
        {
            var copy = Path.Combine(Root, Path.GetRelativePath(RepoPaths.Root(), file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        File.Delete(Path.Combine(Root, "manifests", "art", "art_manifest.json"));
    }

    public string Root { get; } = Directory.CreateTempSubdirectory("lgs-art-").FullName;

    public ArtProject Project => ArtProject.Open(Root);

    public string Runtime(string path) => Path.Combine(Root, "game", "assets", "runtime", path);

    public string Source(string path) => Path.Combine(Root, "game", "assets", "source", path);

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
