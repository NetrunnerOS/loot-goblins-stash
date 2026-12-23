using LGS.Core.Model;

namespace LGS.HeroAI;

/// <summary>A spot on a floor, in metres. A tile is 2 m wide.</summary>
public readonly record struct WorldPoint(double X, double Y)
{
    public const double TileM = 2;

    public GridPoint Tile => new((int)Math.Floor(X / TileM), (int)Math.Floor(Y / TileM));

    public static WorldPoint MiddleOf(GridPoint tile) => new((tile.X + 0.5) * TileM, (tile.Y + 0.5) * TileM);

    public double DistanceTo(WorldPoint other) => Math.Sqrt(Square(other.X - X) + Square(other.Y - Y));

    /// <summary>In degrees.</summary>
    internal double DirectionTo(WorldPoint other) => Math.Atan2(other.Y - Y, other.X - X) * 180 / Math.PI;

    internal WorldPoint Toward(WorldPoint other, double metres)
    {
        var distance = DistanceTo(other);
        return distance <= metres
            ? other
            : new WorldPoint(X + ((other.X - X) * metres / distance), Y + ((other.Y - Y) * metres / distance));
    }

    private static double Square(double value) => value * value;
}
