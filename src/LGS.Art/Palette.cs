using System.Collections.Concurrent;

namespace LGS.Art;

/// <summary>How far art may drift from the palette, and how thick its outline is.</summary>
public sealed record ToleranceProfile(
    double P95MaxDeltaE, double HardMaxDeltaE, double MaxOutlierPct, IReadOnlyList<int> OutlinePx);

public readonly record struct SwatchMatch(Rgba Color, double DeltaE);

/// <summary>The game's colours, from manifests/art/palette.json.</summary>
public sealed class Palette
{
    private readonly ConcurrentDictionary<Rgba, SwatchMatch> _nearest = new();
    private readonly (Rgba Color, Lab Lab)[] _swatches;

    private Palette(PaletteFile file)
    {
        if (file.Version != 1 || file.ColorMetric != "CIEDE2000")
        {
            throw new ArtException("The palette must be version 1 and use CIEDE2000.");
        }

        Swatches = file.Swatches.ToDictionary(pair => pair.Key, pair => Rgba.FromHex(pair.Value), StringComparer.Ordinal);
        Banned = file.BannedHex.Select(Rgba.FromHex).ToHashSet();
        Profiles = file.Profiles;
        Ink = Swatches.TryGetValue(file.InkSwatchId, out var ink)
            ? ink
            : throw new ArtException($"The ink swatch '{file.InkSwatchId}' is not in the palette.");

        var banned = Swatches.Where(pair => Banned.Contains(pair.Value)).Select(pair => pair.Key).ToArray();
        if (banned.Length > 0)
        {
            throw new ArtException($"These swatches use a banned colour: {string.Join(", ", banned)}.");
        }

        if (Profiles.Values.Any(profile => profile.OutlinePx.Count != 2))
        {
            throw new ArtException("Each palette profile needs outlinePx as [min, max].");
        }

        _swatches = Swatches.Values.Select(color => (color, Lab.From(color))).ToArray();
    }

    public IReadOnlyDictionary<string, Rgba> Swatches { get; }

    public IReadOnlyDictionary<string, ToleranceProfile> Profiles { get; }

    public IReadOnlySet<Rgba> Banned { get; }

    public Rgba Ink { get; }

    public static Palette Parse(string json) => new(ArtJson.Parse<PaletteFile>(json, "palette"));

    /// <summary>The closest swatch to a colour. Transparency is ignored.</summary>
    public SwatchMatch Nearest(Rgba color) => _nearest.GetOrAdd(color with { A = 255 }, key =>
    {
        var lab = Lab.From(key);
        return _swatches
            .Select(swatch => new SwatchMatch(swatch.Color, ColorDifference.Ciede2000(lab, swatch.Lab)))
            .MinBy(match => match.DeltaE);
    });

    private sealed record PaletteFile
    {
        public required int Version { get; init; }
        public required string ColorMetric { get; init; }
        public required string[] BannedHex { get; init; }
        public required string InkSwatchId { get; init; }
        public required Dictionary<string, ToleranceProfile> Profiles { get; init; }
        public required Dictionary<string, string> Swatches { get; init; }
    }
}
