using System.Runtime.InteropServices;
using StbImageSharp;
using StbImageWriteSharp;
using ReadColors = StbImageSharp.ColorComponents;
using WriteColors = StbImageWriteSharp.ColorComponents;

namespace LGS.Art;

public sealed class ArtImage(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public Rgba[] Pixels { get; } = new Rgba[width * height];

    public Rgba this[int x, int y]
    {
        get => Pixels[y * Width + x];
        set => Pixels[y * Width + x] = value;
    }

    public static ArtImage Decode(byte[] png)
    {
        ImageResult result;
        try
        {
            result = ImageResult.FromMemory(png, ReadColors.RedGreenBlueAlpha);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new ArtException($"The picture could not be read: {ex.Message}", "unreadable", ex);
        }

        var image = new ArtImage(result.Width, result.Height);
        result.Data.CopyTo(MemoryMarshal.AsBytes(image.Pixels.AsSpan()));
        return image;
    }

    /// <summary>The same picture always gives the same bytes.</summary>
    public byte[] Encode()
    {
        using var stream = new MemoryStream();
        var bytes = MemoryMarshal.AsBytes(Pixels.AsSpan()).ToArray();
        new ImageWriter().WritePng(bytes, Width, Height, WriteColors.RedGreenBlueAlpha, stream);
        return stream.ToArray();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Encode());
    }

    /// <summary>
    /// How many steps each pixel is from the outside of the silhouette: 0 is transparent, 1 is the rim.
    /// </summary>
    public int[] DepthMap()
    {
        var depth = new int[Pixels.Length];
        var queue = new Queue<(int X, int Y)>();
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (this[x, y].A > 0 && Neighbours(x, y).Any(n => !Contains(n.X, n.Y) || this[n.X, n.Y].A == 0))
                {
                    depth[y * Width + x] = 1;
                    queue.Enqueue((x, y));
                }
            }
        }

        while (queue.TryDequeue(out var at))
        {
            foreach (var (x, y) in Neighbours(at.X, at.Y))
            {
                if (Contains(x, y) && this[x, y].A > 0 && depth[y * Width + x] == 0)
                {
                    depth[y * Width + x] = depth[at.Y * Width + at.X] + 1;
                    queue.Enqueue((x, y));
                }
            }
        }

        return depth;
    }

    private bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    private static (int X, int Y)[] Neighbours(int x, int y) => [(x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)];
}
