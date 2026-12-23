using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// Cuts a room's outline out of its rectangle. The two middle rows and two middle columns always
/// stay floor, so a corridor aimed at the middle always arrives and a two-tile body can cross.
/// </summary>
internal static class RoomShapes
{
    public static IReadOnlySet<GridPoint> Carve(
        RoomShape shape, GridPoint origin, GridFootprint size, RandomStream random)
    {
        var (width, height) = (size.Width, size.Height);
        var (middleX, middleY) = ((width - 1) / 2, (height - 1) / 2);
        var isCut = shape switch
        {
            RoomShape.L_SHAPE => LShape(),
            RoomShape.ROUND => Round,
            RoomShape.COLLAPSED => Collapsed(),
            RoomShape.PILLARS => Pillar,
            _ => (_, _) => false,
        };

        var floor = new HashSet<GridPoint>();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var middle = x == middleX || x == middleX + 1 || y == middleY || y == middleY + 1;
                if (middle || !isCut(x, y))
                {
                    floor.Add(new GridPoint(origin.X + x, origin.Y + y));
                }
            }
        }

        return floor;

        Func<int, int, bool> LShape()
        {
            var (cutLeft, cutTop) = (random.Next(0, 1) == 0, random.Next(0, 1) == 0);
            return (x, y) => x < middleX == cutLeft && y < middleY == cutTop;
        }

        bool Round(int x, int y)
        {
            var fromCenterX = ((2 * x) + 1 - width) / (double)width;
            var fromCenterY = ((2 * y) + 1 - height) / (double)height;
            return (fromCenterX * fromCenterX) + (fromCenterY * fromCenterY) > 1;
        }

        // Two corners fall in, the other two only crumble.
        Func<int, int, bool> Collapsed()
        {
            int[] fallen = [random.Next(3, 4), random.Next(3, 4), random.Next(0, 1), random.Next(0, 1)];
            random.Shuffle(fallen);
            return (x, y) =>
            {
                var (fromRight, fromBottom) = (width - 1 - x, height - 1 - y);
                return x + y < fallen[0] || fromRight + y < fallen[1] ||
                    x + fromBottom < fallen[2] || fromRight + fromBottom < fallen[3];
            };
        }

        // One in the middle of each quarter.
        bool Pillar(int x, int y) =>
            (x == middleX / 2 || x == width - 1 - (middleX / 2)) &&
            (y == middleY / 2 || y == height - 1 - (middleY / 2));
    }
}
