using System.Globalization;

namespace LGS.Art;

public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static Rgba FromHex(string hex) =>
        hex.Length == 7 && hex[0] == '#' &&
        int.TryParse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? new Rgba((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : throw new ArtException($"'{hex}' is not a colour like #16141A.");
}

/// <summary>A colour in CIE L*a*b* (D65), where distances roughly match what the eye sees.</summary>
public readonly record struct Lab(double L, double A, double B)
{
    public static Lab From(Rgba color)
    {
        double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
        var x = Curve((0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047);
        var y = Curve(0.2126729 * r + 0.7151522 * g + 0.0721750 * b);
        var z = Curve((0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883);
        return new Lab(116 * y - 16, 500 * (x - y), 200 * (y - z));
    }

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Curve(double t) => t > 216.0 / 24389 ? Math.Cbrt(t) : (24389.0 / 27 * t + 16) / 116;
}

public static class ColorDifference
{
    /// <summary>CIEDE2000 colour difference: about 1 is just visible, 10 is clearly another shade.</summary>
    public static double Ciede2000(Lab first, Lab second)
    {
        var meanChroma7 = Math.Pow((Math.Sqrt(first.A * first.A + first.B * first.B) +
                                    Math.Sqrt(second.A * second.A + second.B * second.B)) / 2, 7);
        var stretch = 1.5 - 0.5 * Math.Sqrt(meanChroma7 / (meanChroma7 + Math.Pow(25, 7)));
        double a1 = first.A * stretch, a2 = second.A * stretch;
        double c1 = Math.Sqrt(a1 * a1 + first.B * first.B), c2 = Math.Sqrt(a2 * a2 + second.B * second.B);
        double h1 = Hue(a1, first.B), h2 = Hue(a2, second.B);
        var grey = c1 * c2 == 0;

        var hueGap = grey ? 0 : h2 - h1;
        hueGap += hueGap > 180 ? -360 : hueGap < -180 ? 360 : 0;
        var hueSum = h1 + h2;
        var meanHue = grey ? hueSum
            : Math.Abs(h1 - h2) <= 180 ? hueSum / 2
            : hueSum < 360 ? (hueSum + 360) / 2
            : (hueSum - 360) / 2;

        var dL = second.L - first.L;
        var dC = c2 - c1;
        var dH = 2 * Math.Sqrt(c1 * c2) * Sin(hueGap / 2);
        var meanL = (first.L + second.L) / 2;
        var meanC = (c1 + c2) / 2;

        var t = 1 - 0.17 * Cos(meanHue - 30) + 0.24 * Cos(2 * meanHue) +
                0.32 * Cos(3 * meanHue + 6) - 0.20 * Cos(4 * meanHue - 63);
        var offset = (meanL - 50) * (meanL - 50);
        var sL = 1 + 0.015 * offset / Math.Sqrt(20 + offset);
        var sC = 1 + 0.045 * meanC;
        var sH = 1 + 0.015 * meanC * t;
        var meanC7 = Math.Pow(meanC, 7);
        var turn = Math.Exp(-Math.Pow((meanHue - 275) / 25, 2));
        var rT = -2 * Math.Sqrt(meanC7 / (meanC7 + Math.Pow(25, 7))) * Sin(60 * turn);

        double l = dL / sL, c = dC / sC, h = dH / sH;
        return Math.Sqrt(l * l + c * c + h * h + rT * c * h);
    }

    private static double Hue(double a, double b)
    {
        var degrees = Math.Atan2(b, a) * 180 / Math.PI;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    private static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);

    private static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);
}
