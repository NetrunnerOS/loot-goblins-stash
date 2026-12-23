using System.Text.Json.Serialization;

namespace LGS.Core.Model;

/// <summary>A spot on a floor, in metres. A tile is 2 m wide.</summary>
public readonly record struct WorldPoint(double X, double Y)
{
    public const double TileM = 2;

    private const double SightStepM = 0.25;

    [JsonIgnore]
    public GridPoint Tile => new((int)Math.Floor(X / TileM), (int)Math.Floor(Y / TileM));

    public static WorldPoint MiddleOf(GridPoint tile) => new((tile.X + 0.5) * TileM, (tile.Y + 0.5) * TileM);

    public double DistanceTo(WorldPoint other) => Math.Sqrt(Square(other.X - X) + Square(other.Y - Y));

    /// <summary>True when every tile on the straight line between two spots is open.</summary>
    public bool CanSee(WorldPoint to, Predicate<GridPoint> isOpen)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(DistanceTo(to) / SightStepM));
        for (var i = 0; i <= steps; i++)
        {
            var share = (double)i / steps;
            if (!isOpen(new WorldPoint(X + ((to.X - X) * share), Y + ((to.Y - Y) * share)).Tile))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>In degrees.</summary>
    public double DirectionTo(WorldPoint other) => Math.Atan2(other.Y - Y, other.X - X) * 180 / Math.PI;

    /// <summary>The spot up to <paramref name="metres"/> closer to another, which it never passes.</summary>
    public WorldPoint Toward(WorldPoint other, double metres)
    {
        var distance = DistanceTo(other);
        return distance <= metres
            ? other
            : new WorldPoint(X + ((other.X - X) * metres / distance), Y + ((other.Y - Y) * metres / distance));
    }

    private static double Square(double value) => value * value;
}
