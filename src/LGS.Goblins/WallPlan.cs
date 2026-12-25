using LGS.Core.Model;

namespace LGS.Goblins;

/// <summary>The two sides of a tile that lie away from the viewer, where a wall shows its face.</summary>
public enum WallSide
{
    /// <summary>Between the tile and the one at X - 1.</summary>
    LEFT,

    /// <summary>Between the tile and the one at Y - 1.</summary>
    RIGHT,
}

public enum WallHeight
{
    NONE,
    LOW,

    /// <summary>A step between a low and a tall piece.</summary>
    MID,
    TALL,
}

/// <param name="Starts">The wall gets lower or stops at its far end.</param>
/// <param name="Ends">The wall gets lower or stops at the end near the viewer, so that end is seen.</param>
public sealed record WallPiece(WallHeight Height, bool Starts, bool Ends);

/// <summary>
/// How high to draw the walls around explored floor. Walls are tall, except where a tall one would hide
/// floor that the player knows. Only for showing the floor: it changes nothing.
/// </summary>
public sealed class WallPlan(GoblinMap map, IReadOnlySet<GridPoint> explored)
{
    /// <summary>A block that stands alone in a room, with floor all around it.</summary>
    public bool IsPillar(GridPoint tile)
    {
        if (map.IsOpen(tile))
        {
            return false;
        }

        for (var y = -1; y <= 1; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                if ((x != 0 || y != 0) && !map.IsOpen(Beside(tile, x, y)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>True for everything that is not floor, except a pillar, which floor runs around.</summary>
    public bool IsWall(GridPoint tile) => !map.IsOpen(tile) && !IsPillar(tile);

    /// <summary>The wall at the back of an explored tile, or null when there is none.</summary>
    public WallPiece? At(GridPoint tile, WallSide side)
    {
        var height = HeightOf(tile, side);
        if (height == WallHeight.NONE)
        {
            return null;
        }

        // A wall either runs on along the next tile or turns a corner.
        var (far, near) = side == WallSide.LEFT
            ? (map.IsOpen(Beside(tile, 0, -1)) ? HeightOf(Beside(tile, 0, -1), side) : HeightOf(tile, WallSide.RIGHT),
                Higher(HeightOf(Beside(tile, 0, 1), side), HeightOf(Beside(tile, -1, 1), WallSide.RIGHT)))
            : (map.IsOpen(Beside(tile, -1, 0)) ? HeightOf(Beside(tile, -1, 0), side) : HeightOf(tile, WallSide.LEFT),
                Higher(HeightOf(Beside(tile, 1, 0), side), HeightOf(Beside(tile, 1, -1), WallSide.LEFT)));
        return new WallPiece(height, far < height, near < height);
    }

    private WallHeight HeightOf(GridPoint tile, WallSide side)
    {
        var height = WithoutSteps(tile, side);
        if (height != WallHeight.TALL)
        {
            return height;
        }

        var stepsDown = side == WallSide.LEFT
            ? IsLow(0, -1, WallSide.LEFT) || IsLow(0, 1, WallSide.LEFT) || IsLow(-1, 1, WallSide.RIGHT)
            : IsLow(-1, 0, WallSide.RIGHT) || IsLow(1, 0, WallSide.RIGHT) || IsLow(1, -1, WallSide.LEFT);
        return stepsDown ? WallHeight.MID : WallHeight.TALL;

        bool IsLow(int x, int y, WallSide other) => WithoutSteps(Beside(tile, x, y), other) == WallHeight.LOW;
    }

    private WallHeight WithoutSteps(GridPoint tile, WallSide side)
    {
        if (!explored.Contains(tile) || !IsWall(side == WallSide.LEFT ? Beside(tile, -1, 0) : Beside(tile, 0, -1)))
        {
            return WallHeight.NONE;
        }

        // Tunnels are too low for tall walls. A tall one covers these three tiles behind it.
        GridPoint[] behind = side == WallSide.LEFT
            ? [Beside(tile, -1, -1), Beside(tile, -2, -1), Beside(tile, -2, -2)]
            : [Beside(tile, -1, -1), Beside(tile, -1, -2), Beside(tile, -2, -2)];
        return map.GroundAt(WorldPoint.MiddleOf(tile)) is not (Ground.FLOOR or Ground.FLOODED) || behind.Any(explored.Contains)
            ? WallHeight.LOW
            : WallHeight.TALL;
    }

    private static WallHeight Higher(WallHeight one, WallHeight other) => one > other ? one : other;

    private static GridPoint Beside(GridPoint tile, int x, int y) => new(tile.X + x, tile.Y + y);
}
