namespace LGS.Art;

/// <summary>Where one picture is. Atlas paths are relative to the game folder.</summary>
public sealed record ArtEntry
{
    public required string Atlas { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required IReadOnlyList<double> Pivot { get; init; }

    /// <summary>For frames of any size: how many pixels at the left, top, right and bottom never repeat.</summary>
    public IReadOnlyList<int>? Slice { get; init; }

    /// <summary>True when there is no finished art for this key yet.</summary>
    public bool Placeholder { get; init; }

    /// <summary>The finished picture this came from, and its fingerprint.</summary>
    public string? Source { get; init; }
    public string? Sha256 { get; init; }

    /// <summary>The raw picture that art-validate --fix started from, when it was used.</summary>
    public string? QuantizedFrom { get; init; }
    public string? SourceSha256 { get; init; }
}

public sealed record ArtManifest
{
    public const int CurrentVersion = 1;

    /// <summary>The key of the picture shown when a key has no entry.</summary>
    public const string MissingKey = "missing";

    public required int Version { get; init; }
    public required IReadOnlyDictionary<string, ArtEntry> Entries { get; init; }
}

/// <summary>
/// How the game finds pictures: by logical key, such as item.icon.001. New art only changes the manifest,
/// never the code that asks for it.
/// </summary>
public sealed class ArtRegistry
{
    private readonly ArtManifest _manifest;

    private ArtRegistry(ArtManifest manifest) => _manifest = manifest;

    public static ArtRegistry Parse(string manifestJson)
    {
        var manifest = ArtJson.Parse<ArtManifest>(manifestJson, "art manifest");
        if (manifest.Version != ArtManifest.CurrentVersion || !manifest.Entries.ContainsKey(ArtManifest.MissingKey))
        {
            throw new ArtException(
                $"The art manifest must be version {ArtManifest.CurrentVersion} and have a '{ArtManifest.MissingKey}' entry.");
        }

        return new ArtRegistry(manifest);
    }

    public bool Contains(string key) => _manifest.Entries.ContainsKey(key);

    /// <summary>The picture for a key, or the "missing" picture when there is none.</summary>
    public ArtEntry Get(string key) =>
        _manifest.Entries.TryGetValue(key, out var entry) ? entry : _manifest.Entries[ArtManifest.MissingKey];
}
