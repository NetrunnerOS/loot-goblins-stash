using System.Globalization;
using LGS.Core.Model;

namespace LGS.Art;

public enum ArtGate
{
    /// <summary>While art is still being swapped in: colour and outline drift only warns.</summary>
    Dev,

    /// <summary>Before release: every rule must pass.</summary>
    SwapFinal,
}

public sealed record ArtProblem(string File, string Rule, string Message, bool IsError);

public sealed class ArtValidator(Palette palette, ArtClasses classes, IReadOnlyDictionary<string, ItemDef> items)
{
    /// <summary>A ring of pixels counts as outline when at least this share of it is ink.</summary>
    private const double InkShare = 0.9;

    private readonly Dictionary<string, ItemDef> _itemsByKey = items.Values.ToDictionary(item => item.ArtKey);

    public IReadOnlyList<ArtProblem> Check(string path, ArtImage image, ArtGate gate)
    {
        var problems = new List<ArtProblem>();
        void Error(string rule, string message) => problems.Add(new ArtProblem(path, rule, message, true));
        void Drift(string rule, string message) => problems.Add(new ArtProblem(path, rule, message, gate == ArtGate.SwapFinal));

        ArtAsset asset;
        try
        {
            asset = classes.Resolve(path);
        }
        catch (ArtException ex)
        {
            Error(ex.Rule, ex.Message);
            return problems;
        }

        if (asset.Scale != 1)
        {
            Error("scale", "Only @1x art is used in the game.");
            return problems;
        }

        if (asset.Class.SizedBy == CanvasRule.Footprint && !_itemsByKey.ContainsKey(asset.Key))
        {
            Error("item", $"No item uses '{asset.Key}'.");
            return problems;
        }

        if (CanvasMismatch(asset, image) is { } wanted)
        {
            Error("canvas", $"The canvas is {image.Width}x{image.Height}, but should be {wanted}.");
            return problems;
        }

        if (asset.Class.Slice is { } slice && (slice.Count != 4 || slice.Any(side => side < 0) ||
            slice[0] + slice[2] >= image.Width || slice[1] + slice[3] >= image.Height))
        {
            Error("slice", $"The fixed edges ({string.Join(", ", slice)}) leave nothing in the middle to repeat.");
            return problems;
        }

        var visible = image.Pixels.Where(pixel => pixel.A > 0).ToArray();
        if (visible.Length == 0)
        {
            Error("empty", "The picture is fully transparent.");
            return problems;
        }

        var banned = visible.Count(pixel => palette.Banned.Contains(pixel with { A = 255 }));
        if (banned > 0)
        {
            Error("banned-colour", $"{banned} pixels are pure black or pure white.");
        }

        var profile = palette.Profiles[asset.Class.Profile];
        if (PaletteDrift(visible, profile) is { } drift)
        {
            Drift("palette", drift);
        }

        var depth = image.DepthMap();
        if (!asset.Class.Translucent)
        {
            var inside = image.Pixels.Where((pixel, index) => pixel.A is > 0 and < 255 && depth[index] > 1).Count();
            if (inside > 0)
            {
                Drift("alpha", $"{inside} see-through pixels are more than 1 px inside the edge.");
            }
        }

        if (asset.Class.Outlined)
        {
            var outline = OutlineWidth(image, palette, depth);
            if (outline < profile.OutlinePx[0] || outline > profile.OutlinePx[1])
            {
                Drift("outline",
                    $"The ink outline is {outline} px, but should be {profile.OutlinePx[0]} to {profile.OutlinePx[1]} px.");
            }
        }

        var margin = asset.Class.Margin;
        var outside = image.Pixels.Where((pixel, index) => pixel.A > 0 &&
            Math.Min(Math.Min(index % image.Width, image.Width - 1 - index % image.Width),
                Math.Min(index / image.Width, image.Height - 1 - index / image.Width)) < margin).Count();
        if (outside > 0)
        {
            Drift("margin", $"{outside} pixels are inside the {margin} px margin at the canvas edge.");
        }

        return problems;
    }

    /// <summary>How many whole rings of ink run around the silhouette.</summary>
    internal static int OutlineWidth(ArtImage image, Palette palette, int[] depth)
    {
        for (var ring = 1; ; ring++)
        {
            var pixels = image.Pixels.Where((_, index) => depth[index] == ring).ToArray();
            var ink = pixels.Count(pixel => palette.Nearest(pixel).Color == palette.Ink);
            if (pixels.Length == 0 || ink < InkShare * pixels.Length)
            {
                return ring - 1;
            }
        }
    }

    private string? PaletteDrift(Rgba[] visible, ToleranceProfile profile)
    {
        var distances = visible.Select(pixel => palette.Nearest(pixel).DeltaE).Order().ToArray();
        var p95 = distances[(int)Math.Ceiling(0.95 * distances.Length) - 1];
        var outliers = distances.Count(distance => distance > profile.HardMaxDeltaE) / (double)distances.Length;
        return p95 <= profile.P95MaxDeltaE && outliers <= profile.MaxOutlierPct
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"The colours are too far from the palette: 95% are within {p95:0.0} (limit {profile.P95MaxDeltaE:0.0}) " +
                $"and {100 * outliers:0.0}% are far off (limit {100 * profile.MaxOutlierPct:0.0}%).");
    }

    /// <summary>The size the canvas should have, or null when it is right.</summary>
    private string? CanvasMismatch(ArtAsset asset, ArtImage image)
    {
        var size = $"{image.Width}x{image.Height}";
        switch (asset.Class.SizedBy)
        {
            case CanvasRule.MultipleOfFour:
                return image.Width % 4 == 0 && image.Height % 4 == 0 ? null : "a multiple of 4 px on each side";
            case CanvasRule.Listed:
                return asset.Class.Sizes.Contains(size) ? null : string.Join(" or ", asset.Class.Sizes);
            case CanvasRule.Footprint:
                var footprint = _itemsByKey[asset.Key].Footprint;
                return Squares(footprint.Width, footprint.Height);
            default:
                var parts = asset.Variant.Split('x');
                return parts.Length == 2 && int.TryParse(parts[0], out var width) && int.TryParse(parts[1], out var height)
                    ? Squares(width, height)
                    : "given in the name, such as __2x3";
        }

        string? Squares(int width, int height)
        {
            var wanted = $"{width * ArtClasses.SquarePx}x{height * ArtClasses.SquarePx}";
            return wanted == size ? null : wanted;
        }
    }
}
