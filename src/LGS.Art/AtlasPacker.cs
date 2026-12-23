namespace LGS.Art;

public sealed record AtlasPlacement(int X, int Y, int Width, int Height);

public sealed record AtlasPage(ArtImage Image, IReadOnlyDictionary<string, AtlasPlacement> Placements);

/// <summary>Packs pictures onto shared sheets. The same input always gives the same sheets.</summary>
public static class AtlasPacker
{
    private const int MaxSide = 2048;
    private const int MinSide = 64;

    /// <summary>Edge pixels copied outward, so neighbours never show through. Two of these make the 4 px gutter.</summary>
    private const int Bleed = 2;

    public static IReadOnlyList<AtlasPage> Pack(IReadOnlyDictionary<string, ArtImage> sprites)
    {
        var tooBig = sprites.FirstOrDefault(sprite => Math.Max(sprite.Value.Width, sprite.Value.Height) + 2 * Bleed > MaxSide);
        if (tooBig.Key is not null)
        {
            throw new ArtException($"'{tooBig.Key}' is too big for a {MaxSide} px sheet.");
        }

        var waiting = sprites
            .OrderByDescending(sprite => sprite.Value.Height)
            .ThenByDescending(sprite => sprite.Value.Width)
            .ThenBy(sprite => sprite.Key, StringComparer.Ordinal)
            .ToArray();
        var pages = new List<AtlasPage>();
        while (waiting.Length > 0)
        {
            var (width, height) = PageSizes().FirstOrDefault(
                size => Place(waiting, size.Width, size.Height).Count == waiting.Length, (Width: MaxSide, Height: MaxSide));
            var placements = Place(waiting, width, height);
            pages.Add(Draw(sprites, placements, width, height));
            waiting = waiting[placements.Count..];
        }

        return pages;
    }

    private static IEnumerable<(int Width, int Height)> PageSizes()
    {
        for (var side = MinSide; side <= MaxSide; side *= 2)
        {
            if (side > MinSide)
            {
                yield return (side, side / 2);
            }

            yield return (side, side);
        }
    }

    /// <summary>Fills rows from the top and stops at the first picture that does not fit.</summary>
    private static Dictionary<string, AtlasPlacement> Place(
        KeyValuePair<string, ArtImage>[] sprites, int pageWidth, int pageHeight)
    {
        var placements = new Dictionary<string, AtlasPlacement>(StringComparer.Ordinal);
        int x = 0, y = 0, rowHeight = 0;
        foreach (var (key, image) in sprites)
        {
            int width = image.Width + 2 * Bleed, height = image.Height + 2 * Bleed;
            if (x + width > pageWidth)
            {
                y += rowHeight;
                x = rowHeight = 0;
            }

            if (width > pageWidth || y + height > pageHeight)
            {
                break;
            }

            placements[key] = new AtlasPlacement(x + Bleed, y + Bleed, image.Width, image.Height);
            x += width;
            rowHeight = Math.Max(rowHeight, height);
        }

        return placements;
    }

    private static AtlasPage Draw(
        IReadOnlyDictionary<string, ArtImage> sprites, Dictionary<string, AtlasPlacement> placements, int width, int height)
    {
        var page = new ArtImage(width, height);
        foreach (var (key, place) in placements)
        {
            var sprite = sprites[key];
            for (var y = -Bleed; y < place.Height + Bleed; y++)
            {
                for (var x = -Bleed; x < place.Width + Bleed; x++)
                {
                    page[place.X + x, place.Y + y] =
                        sprite[Math.Clamp(x, 0, place.Width - 1), Math.Clamp(y, 0, place.Height - 1)];
                }
            }
        }

        return new AtlasPage(page, placements);
    }
}
