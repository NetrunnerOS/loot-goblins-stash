using LGS.Core.Model;

namespace LGS.Art;

/// <summary>Draws a plain block with the item number, for items that have no picture yet.</summary>
public static class Placeholder
{
    private const int DigitScale = 3;

    // 3x5 digits, one row per three bits, top row first.
    private static readonly int[] Digits =
        [0b111101101101111, 0b010110010010111, 0b111001111100111, 0b111001111001111, 0b101101111001001,
         0b111100111001111, 0b111100111101111, 0b111001001001001, 0b111101111101111, 0b111101111001111];

    private const int QuestionMark = 0b111001011000010;

    private static readonly Dictionary<ItemCategory, string> CategoryColors = new()
    {
        [ItemCategory.A] = "steel_highlight",
        [ItemCategory.B] = "burlap_highlight",
        [ItemCategory.C] = "hoard_gold",
        [ItemCategory.D] = "curse_violet_glow",
        [ItemCategory.E] = "alchemy_acid_green",
        [ItemCategory.F] = "f3_ossuary_bone",
    };

    public static ArtImage ForItem(ItemDef item, Palette palette) => Draw(
        item.Footprint.Width * ArtClasses.SquarePx,
        item.Footprint.Height * ArtClasses.SquarePx,
        item.Id,
        palette.Swatches[CategoryColors[item.Category]],
        palette.Ink);

    public static ArtImage Missing(Palette palette) =>
        Draw(ArtClasses.SquarePx, ArtClasses.SquarePx, "?", palette.Swatches["royal_crimson"], palette.Ink);

    private static ArtImage Draw(int width, int height, string label, Rgba fill, Rgba ink)
    {
        var image = new ArtImage(width, height);
        for (var y = 2; y < height - 2; y++)
        {
            for (var x = 2; x < width - 2; x++)
            {
                var edge = x < 4 || y < 4 || x >= width - 4 || y >= height - 4;
                image[x, y] = edge ? ink : fill;
            }
        }

        var left = (width - (label.Length * 4 - 1) * DigitScale) / 2;
        var top = (height - 5 * DigitScale) / 2;
        for (var i = 0; i < label.Length; i++)
        {
            var glyph = char.IsAsciiDigit(label[i]) ? Digits[label[i] - '0'] : QuestionMark;
            for (var pixel = 0; pixel < 15 * DigitScale * DigitScale; pixel++)
            {
                var (y, x) = Math.DivRem(pixel, 3 * DigitScale);
                if ((glyph >> (14 - (y / DigitScale * 3 + x / DigitScale)) & 1) == 1)
                {
                    image[left + i * 4 * DigitScale + x, top + y] = ink;
                }
            }
        }

        return image;
    }
}
