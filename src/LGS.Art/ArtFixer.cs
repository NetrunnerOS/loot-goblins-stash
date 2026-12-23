namespace LGS.Art;

public static class ArtFixer
{
    private const int OutlinePx = 2;

    /// <summary>
    /// Snaps every colour to the palette, without dithering, and paints a 2 px ink outline just inside the
    /// silhouette when the art has no good outline yet. Size and transparency stay as they are.
    /// </summary>
    public static ArtImage Fix(ArtImage source, Palette palette, ToleranceProfile profile, bool needsOutline)
    {
        var result = new ArtImage(source.Width, source.Height);
        for (var i = 0; i < source.Pixels.Length; i++)
        {
            var pixel = source.Pixels[i];
            result.Pixels[i] = pixel.A == 0 ? default : palette.Nearest(pixel).Color with { A = pixel.A };
        }

        if (!needsOutline)
        {
            return result;
        }

        var depth = result.DepthMap();
        var width = ArtValidator.OutlineWidth(result, palette, depth);
        if (width >= profile.OutlinePx[0] && width <= profile.OutlinePx[1])
        {
            return result;
        }

        for (var i = 0; i < depth.Length; i++)
        {
            if (depth[i] is > 0 and <= OutlinePx)
            {
                result.Pixels[i] = palette.Ink with { A = result.Pixels[i].A };
            }
        }

        return result;
    }
}
