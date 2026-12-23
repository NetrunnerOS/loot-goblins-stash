using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Art;

public sealed record ArtBuild(ArtManifest Manifest, IReadOnlyDictionary<string, byte[]> Files);

/// <summary>The art folders of a repository. All paths given and returned use / and are relative.</summary>
public sealed partial class ArtProject
{
    private const string SourceFolder = "game/assets/source";
    private const string RuntimeFolder = "game/assets/runtime";
    private const string AtlasBatch = "atlas";
    private const string OriginsFile = "origins.json";
    private const string ManifestPath = "manifests/art/art_manifest.json";

    private readonly string _root;
    private readonly Palette _palette;
    private readonly ArtClasses _classes;
    private readonly IReadOnlyDictionary<string, ItemDef> _items;
    private readonly ArtValidator _validator;

    private ArtProject(string root)
    {
        _root = root;
        _palette = Palette.Parse(File.ReadAllText(Full("manifests/art/palette.json")));
        _classes = ArtClasses.Parse(File.ReadAllText(Full("manifests/art/art-classes.json")));
        _items = CatalogLoader.LoadFromDirectory(Full("data")).Items;
        _validator = new ArtValidator(_palette, _classes, _items);
    }

    public static ArtProject Open(string root) => new(root);

    /// <summary>Opens the repository that contains the current folder.</summary>
    public static ArtProject OpenCurrent()
    {
        var folder = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "LootGoblinsStash.sln")))
        {
            folder = folder.Parent;
        }

        return Open(folder?.FullName ?? throw new ArtException("Run this from inside the loot-goblins-stash repository."));
    }

    public static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>How many finished pictures there are, in every batch or in one.</summary>
    public int CountPictures(string? batch = null) => RuntimeArt().Count(file => batch is null || file.Batch == batch);

    /// <summary>Checks the finished art of every batch, or of one.</summary>
    public IReadOnlyList<ArtProblem> Validate(ArtGate gate, string? batch = null)
    {
        if (batch is not null)
        {
            RequireBatch(RuntimeFolder, batch);
        }

        var problems = new List<ArtProblem>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in RuntimeArt())
        {
            var report = batch is null || file.Batch == batch;
            try
            {
                if (report)
                {
                    problems.AddRange(_validator.Check(file.Name, ArtImage.Decode(Read(file.Path)), gate)
                        .Select(problem => problem with { File = $"{file.Batch}/{file.Name}" }));
                }

                var key = _classes.Resolve(file.Name).Key;
                if (!seen.TryAdd(key, file.Path) && report)
                {
                    problems.Add(new ArtProblem($"{file.Batch}/{file.Name}", "duplicate",
                        $"'{key}' already has a picture: {seen[key]}. Keep only one.", true));
                }
            }
            catch (ArtException ex) when (ex.Rule == "unreadable")
            {
                problems.Add(new ArtProblem($"{file.Batch}/{file.Name}", ex.Rule, ex.Message, true));
            }
            catch (ArtException)
            {
                // The name or class is wrong, which the validator reports.
            }
        }

        return problems;
    }

    /// <summary>
    /// Turns raw art in the source folder into finished art. Finished pictures that would change are left
    /// alone, and nothing is written, unless overwrite is set.
    /// </summary>
    public IReadOnlyList<string> FixBatch(string batch, bool overwrite = false)
    {
        RequireBatch(SourceFolder, batch);
        var results = new List<(string Path, ArtImage Image)>();
        var origins = new SortedDictionary<string, ArtOrigin>(StringComparer.Ordinal);
        var conflicts = new List<string>();
        foreach (var (_, name, path) in Pictures(SourceFolder, batch))
        {
            var asset = Resolve(name, path);
            var raw = Read(path);
            var image = ArtFixer.Fix(
                ArtImage.Decode(raw), _palette, _palette.Profiles[asset.Class.Profile], asset.Class.Outlined);
            origins[name] = new ArtOrigin(path, Sha256(raw));

            var target = $"{RuntimeFolder}/{batch}/{name}";
            if (File.Exists(Full(target)))
            {
                var current = ArtImage.Decode(Read(target));
                if (current.Width == image.Width && current.Pixels.SequenceEqual(image.Pixels))
                {
                    continue;
                }

                if (!overwrite)
                {
                    conflicts.Add($"{batch}/{name}");
                }
            }

            results.Add((target, image));
        }

        if (conflicts.Count > 0)
        {
            throw new ArtException(
                "Nothing was written, because these finished pictures would change " +
                $"(use --overwrite to allow it):\n  {string.Join("\n  ", conflicts)}");
        }

        foreach (var (target, image) in results)
        {
            image.Save(Full(target));
        }

        Directory.CreateDirectory(Full($"{RuntimeFolder}/{batch}"));
        File.WriteAllText(Full($"{RuntimeFolder}/{batch}/{OriginsFile}"), ArtJson.Write(origins));
        return results.Select(result => result.Path[(RuntimeFolder.Length + 1)..]).ToArray();
    }

    /// <summary>Makes the atlases and the manifest in memory, with placeholders for items without art.</summary>
    public ArtBuild Build()
    {
        var errors = Validate(ArtGate.Dev).Where(problem => problem.IsError).ToArray();
        if (errors.Length > 0)
        {
            throw new ArtException("Fix this art before packing:\n  " +
                string.Join("\n  ", errors.Select(error => $"{error.File}: {error.Message}")));
        }

        var sheets = new SortedDictionary<string, Dictionary<string, ArtImage>>(StringComparer.Ordinal);
        var details = new Dictionary<string, ArtEntry>(StringComparer.Ordinal);
        void Add(string sheet, string key, ArtImage image, ArtEntry entry)
        {
            if (!sheets.TryGetValue(sheet, out var sprites))
            {
                sheets[sheet] = sprites = new Dictionary<string, ArtImage>(StringComparer.Ordinal);
            }

            sprites[key] = image;
            details[key] = entry;
        }

        foreach (var batch in RuntimeArt().GroupBy(file => file.Batch))
        {
            var origins = Origins(batch.Key);
            foreach (var (_, name, path) in batch)
            {
                var asset = _classes.Resolve(name);
                var bytes = Read(path);
                var origin = origins.GetValueOrDefault(name);
                Add(asset.Key.Split('.')[0], asset.Key, ArtImage.Decode(bytes), Unplaced(asset.Class.Pivot) with
                {
                    Slice = asset.Class.Slice,
                    Source = path,
                    Sha256 = Sha256(bytes),
                    QuantizedFrom = origin?.QuantizedFrom,
                    SourceSha256 = origin?.SourceSha256,
                });
            }
        }

        var placeholder = Unplaced([0.5, 0.5]) with { Placeholder = true };
        Add("placeholder", ArtManifest.MissingKey, Placeholder.Missing(_palette), placeholder);
        foreach (var item in _items.Values.Where(item => !details.ContainsKey(item.ArtKey)))
        {
            Add("placeholder", item.ArtKey, Placeholder.ForItem(item, _palette), placeholder);
        }

        var entries = new SortedDictionary<string, ArtEntry>(StringComparer.Ordinal);
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (sheet, sprites) in sheets)
        {
            foreach (var (page, index) in AtlasPacker.Pack(sprites).Select((page, index) => (page, index)))
            {
                var path = $"{RuntimeFolder}/{AtlasBatch}/{sheet}_{index}.png";
                files[path] = page.Image.Encode();
                foreach (var (key, place) in page.Placements)
                {
                    entries[key] = details[key] with
                    {
                        Atlas = path["game/".Length..],
                        X = place.X,
                        Y = place.Y,
                        Width = place.Width,
                        Height = place.Height,
                    };
                }
            }
        }

        var manifest = new ArtManifest { Version = ArtManifest.CurrentVersion, Entries = entries };
        files[ManifestPath] = Encoding.UTF8.GetBytes(ArtJson.Write(manifest));
        return new ArtBuild(manifest, files);
    }

    public ArtBuild WriteBuild()
    {
        var build = Build();
        foreach (var (path, bytes) in build.Files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(path))!);
            File.WriteAllBytes(Full(path), bytes);
        }

        foreach (var path in UnusedPages(build))
        {
            File.Delete(Full(path));
        }

        return build;
    }

    /// <summary>Atlas and manifest files on disk that no longer match the art.</summary>
    public IReadOnlyList<string> StaleFiles()
    {
        var build = Build();
        return build.Files
            .Where(file => !File.Exists(Full(file.Key)) || !SameContent(file.Key, Read(file.Key), file.Value))
            .Select(file => file.Key)
            .Concat(UnusedPages(build))
            .ToArray();
    }

    /// <summary>Git on Windows may have changed the line endings of the manifest, which is fine.</summary>
    private static bool SameContent(string path, byte[] onDisk, byte[] built) => path == ManifestPath
        ? Encoding.UTF8.GetString(onDisk).ReplaceLineEndings("\n") == Encoding.UTF8.GetString(built)
        : onDisk.AsSpan().SequenceEqual(built);

    private static ArtEntry Unplaced(IReadOnlyList<double> pivot) =>
        new() { Atlas = string.Empty, X = 0, Y = 0, Width = 0, Height = 0, Pivot = pivot };

    private IEnumerable<string> UnusedPages(ArtBuild build) => Pictures(RuntimeFolder, AtlasBatch)
        .Select(file => file.Path)
        .Where(path => !build.Files.ContainsKey(path));

    private Dictionary<string, ArtOrigin> Origins(string batch)
    {
        var path = Full($"{RuntimeFolder}/{batch}/{OriginsFile}");
        return File.Exists(path)
            ? ArtJson.Parse<Dictionary<string, ArtOrigin>>(File.ReadAllText(path), $"{batch}/{OriginsFile}")
            : [];
    }

    private ArtAsset Resolve(string name, string path)
    {
        try
        {
            return _classes.Resolve(name);
        }
        catch (ArtException ex)
        {
            throw new ArtException($"{path}: {ex.Message}", ex.Rule, ex);
        }
    }

    private IEnumerable<(string Batch, string Name, string Path)> RuntimeArt()
    {
        var folder = Full(RuntimeFolder);
        return !Directory.Exists(folder)
            ? []
            : Directory.EnumerateDirectories(folder)
                .Select(batch => Path.GetFileName(batch))
                .Where(batch => batch != AtlasBatch)
                .Order(StringComparer.Ordinal)
                .SelectMany(batch => Pictures(RuntimeFolder, batch));
    }

    private IEnumerable<(string Batch, string Name, string Path)> Pictures(string parent, string batch)
    {
        var folder = Full($"{parent}/{batch}");
        return !Directory.Exists(folder)
            ? []
            : Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .Select(name => (batch, name, $"{parent}/{batch}/{name}"));
    }

    private void RequireBatch(string parent, string batch)
    {
        if (!BatchPattern().IsMatch(batch) || batch == AtlasBatch || !Directory.Exists(Full($"{parent}/{batch}")))
        {
            throw new ArtException($"There is no batch '{batch}' in {parent}.");
        }
    }

    private byte[] Read(string path) => File.ReadAllBytes(Full(path));

    private string Full(string path) => Path.Combine(_root, path);

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex BatchPattern();

    private sealed record ArtOrigin(string QuantizedFrom, string SourceSha256);
}
