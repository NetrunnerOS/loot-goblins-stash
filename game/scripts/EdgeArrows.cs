using Godot;
using LGS.Core.Model;
using LGS.Headless;
using LGS.HeroAI;

namespace LGS.Game;

/// <summary>
/// Arrows to places the goblin can find without seeing them: the dumbwaiter by compass, its newest chalk mark, the best
/// loot left with a Gold Nose, and the treasure that a dangerous way pays.
/// </summary>
public partial class EdgeArrows : Control
{
    /// <summary>How far inside the screen the arrows stay, which keeps them clear of the bars and the number keys.</summary>
    private const float Side = 60;
    private const float Top = 130;
    private const float Bottom = 120;
    private const float IconSize = 30;

    private readonly GameData _data = null!;
    private readonly HeadlessStage _stage = null!;
    private readonly FloorDrawing _floor = null!;

    public EdgeArrows()
    {
    }

    public EdgeArrows(GameData data, HeadlessStage stage, FloorDrawing floor)
    {
        _data = data;
        _stage = stage;
        _floor = floor;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (_stage.Trip is null)
        {
            return;
        }

        if (_floor.Sight.CompassPoint is { } home)
        {
            Point($"item.icon.{TreasureIds.StarCompass}", WorldPoint.MiddleOf(home), Look.Gold, known: _floor.Sight.Explored.Contains(home));
        }

        if (_stage.Play.Supplies.Marks is [.., var mark])
        {
            Point($"item.icon.{SupplyIds.ChalkStub}", mark, Look.Ivory, known: true);
        }

        PointAtTreasure();
        if (_stage.Play.Tricks.BestLeft is { } best)
        {
            Point(TrickText.PictureOf(TrickId.GOLD_NOSE, small: true), WorldPoint.MiddleOf(best.Tile), Look.Gold, known: _floor.Sight.Loot.Any(loot => loot.Item.InstanceId == best.Item.InstanceId));
        }
    }

    /// <summary>Not where it lies once someone has moved it.</summary>
    private void PointAtTreasure()
    {
        var contents = _stage.Floor.Contents;
        if (contents.Chests.Count == 0)
        {
            return;
        }

        foreach (var chest in contents.Loot.Where(loot => contents.Chests.Contains(loot.Item.InstanceId) && !_stage.Trip!.Taken.Contains(loot.Item.InstanceId)))
        {
            Point(WayText.PictureOf(PrizeId.TREASURE), WorldPoint.MiddleOf(chest.Tile), Look.Gold, known: _floor.Sight.Loot.Any(loot => loot.Item.InstanceId == chest.Item.InstanceId));
        }
    }

    /// <summary>An arrow at the edge of the screen. A place on the screen only needs one when the player can't see what is there.</summary>
    private void Point(string picture, WorldPoint place, Color color, bool known)
    {
        var target = GetGlobalTransformWithCanvas().AffineInverse() * (_floor.GetGlobalTransformWithCanvas() * Look.ToScreen(place));
        var inside = new Rect2(Side, Top, Size.X - (2 * Side), Size.Y - Top - Bottom);
        var onScreen = new Rect2(Vector2.Zero, Size).HasPoint(target);
        if (onScreen && known)
        {
            return;
        }

        var middle = inside.GetCenter();
        var away = target - middle;
        if (away.LengthSquared() < 1)
        {
            return;
        }

        var direction = away.Normalized();
        var tip = target;
        if (!inside.HasPoint(target))
        {
            var share = Math.Min(
                away.X == 0 ? float.MaxValue : inside.Size.X / 2 / Math.Abs(away.X),
                away.Y == 0 ? float.MaxValue : inside.Size.Y / 2 / Math.Abs(away.Y));
            tip = middle + (away * share);
        }

        var side = direction.Orthogonal();
        Vector2[] arrow = [tip, tip - (direction * 20) + (side * 11), tip - (direction * 14), tip - (direction * 20) - (side * 11)];
        DrawColoredPolygon(arrow, color);
        DrawPolyline([.. arrow, tip], Look.Ink, 2, antialiased: true);

        var (atlas, region) = _data.Picture(picture);
        var size = region.Size * Math.Min(1, IconSize / Math.Max(region.Size.X, region.Size.Y));
        DrawTextureRectRegion(atlas, new Rect2(tip - (direction * 42) - (size / 2), size), region);
    }
}
