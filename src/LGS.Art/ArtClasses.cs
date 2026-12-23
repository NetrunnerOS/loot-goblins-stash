using System.Text.RegularExpressions;

namespace LGS.Art;

public enum CanvasRule
{
    /// <summary>One of the listed sizes.</summary>
    Listed,

    /// <summary>The item's sack squares, 48 px each.</summary>
    Footprint,

    /// <summary>The sack squares in the file name, such as __2x3, 48 px each.</summary>
    Variant,

    MultipleOfFour,
}

/// <summary>What one kind of art must look like. Kept in manifests/art/art-classes.json.</summary>
public sealed record ArtClass
{
    /// <summary>How the keys start. A * stands for one whole part, so env.*.wall. covers env.f1.wall.tall.</summary>
    public required string Prefix { get; init; }
    public required string Profile { get; init; }
    public required IReadOnlyList<double> Pivot { get; init; }
    public CanvasRule SizedBy { get; init; }
    public IReadOnlyList<string> Sizes { get; init; } = [];

    /// <summary>The part after __ names a different picture, not just a readable label.</summary>
    public bool KeyIncludesVariant { get; init; }
    public bool Outlined { get; init; }
    public bool Translucent { get; init; }
    public int Margin { get; init; }

    /// <summary>For frames of any size: how many pixels at the left, top, right and bottom never repeat.</summary>
    public IReadOnlyList<int>? Slice { get; init; }
}

public sealed record ArtAsset(string Key, string Variant, int Scale, ArtClass Class);

public sealed partial class ArtClasses
{
    public const int SquarePx = 48;

    private readonly IReadOnlyList<ArtClass> _classes;

    private ArtClasses(ClassesFile file) =>
        _classes = file.Classes.OrderByDescending(entry => entry.Prefix.Length).ToArray();

    public static ArtClasses Parse(string json) => new(ArtJson.Parse<ClassesFile>(json, "art class list"));

    /// <summary>Reads what a picture is from its path inside a batch, such as item/icon/001__sword@1x.png.</summary>
    public ArtAsset Resolve(string path)
    {
        var match = NamePattern().Match(path);
        if (!match.Success)
        {
            throw new ArtException("The name must look like item/icon/001__short-name@1x.png, in lower case.", "name");
        }

        var key = match.Groups["key"].Value.Replace('/', '.');
        var variant = match.Groups["variant"].Value;
        var full = $"{key}.{variant}";
        var found = _classes.FirstOrDefault(entry =>
                Covers(entry.Prefix, entry.KeyIncludesVariant ? full : key))
            ?? throw new ArtException($"No entry in art-classes.json covers '{key}'.", "class");

        return new ArtAsset(
            found.KeyIncludesVariant && variant.Length > 0 ? full : key,
            variant,
            int.Parse(match.Groups["scale"].Value),
            found);
    }

    private static bool Covers(string prefix, string key) =>
        Regex.IsMatch(key, $"^{Regex.Escape(prefix).Replace(@"\*", "[^.]+", StringComparison.Ordinal)}");

    [GeneratedRegex(@"^(?<key>[a-z0-9-]+/[a-z0-9-]+/[a-z0-9.-]+)(__(?<variant>[a-z0-9-]+))?@(?<scale>[1-9])x\.png$")]
    private static partial Regex NamePattern();

    private sealed record ClassesFile
    {
        public required int Version { get; init; }
        public required ArtClass[] Classes { get; init; }
    }
}
