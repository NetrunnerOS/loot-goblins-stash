using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Game;

/// <summary>The sack and the secret pocket. Items are dragged with the mouse, dropped when dragged out, and eaten or drunk with a right-click.</summary>
public partial class SackPanel : Control
{
    /// <summary>One square, as big as the item pictures are drawn.</summary>
    private const float Cell = 48;

    private const float Pad = 18;
    private const float TextHeight = 130;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Func<PlayerAction, bool> _do = null!;
    private readonly Action<string> _say = null!;
    private string? _dragged;
    private int _rotation;

    /// <summary>Where in the item it was grabbed, in squares.</summary>
    private Vector2 _grab;

    public SackPanel()
    {
    }

    public SackPanel(GameData data, HeadlessRun run, Func<PlayerAction, bool> act, Action<string> say)
    {
        _data = data;
        _run = run;
        _do = act;
        _say = say;
        SetAnchorsPreset(LayoutPreset.CenterRight);
        var size = new Vector2(
            Math.Max(Sack.MainGrid.Width * Cell, 300) + (Pad * 2),
            ((Sack.MainGrid.Height + Sack.PocketGrid.Height) * Cell) + 70 + TextHeight + (Pad * 2));
        OffsetLeft = -size.X - 20;
        OffsetRight = -20;
        OffsetTop = -size.Y / 2;
        OffsetBottom = size.Y / 2;
        VisibilityChanged += () => _dragged = null;
    }

    private Sack Sack => _run.Campaign.Run!.Sack;

    /// <summary>Why an item could not go where the player wanted.</summary>
    public static string Why(SackResult result) => result switch
    {
        SackResult.OUT_OF_BOUNDS or SackResult.OVERLAP => "It does not fit there.",
        SackResult.CANNOT_TURN => "That can't be turned.",
        SackResult.NOT_FOR_POCKET => "That can't go in the secret pocket.",
        SackResult.LOCKED => "A curse holds it in place.",
        SackResult.STACK_FULL => "That stack is full.",
        _ => "Those don't stack.",
    };

    /// <summary>Turns the item being dragged, or else the one under the mouse.</summary>
    public void Turn()
    {
        if (Visible && Dragged() is { } dragged)
        {
            if (dragged.Def.Rotatable)
            {
                _rotation = _rotation % 180 == 0 ? 90 : 0;
                _grab = new Vector2(_grab.Y, _grab.X);
                QueueRedraw();
            }

            return;
        }

        var under = Visible ? Under(GetLocalMousePosition()) : null;

        // Flipping an hourglass is urgent, so it also works without pointing at it.
        if ((under ?? Sack.Items.FirstOrDefault(NeedsFlips)) is { } glass && NeedsFlips(glass))
        {
            _do(new Flip(glass.Instance.InstanceId));
            _say($"You flip the {glass.Def.Name}.");
            return;
        }

        if (under is { } item)
        {
            var place = item.Placement;
            TryPut(item, item.Area, place.Origin, place.Rotation % 180 == 0 ? 90 : 0);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion)
        {
            QueueRedraw();
            return;
        }

        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right)
        {
            AcceptEvent();
            if (_dragged is null && Under(right.Position) is { } used && !_do(new Consume(used.Instance.InstanceId)))
            {
                _say($"You can't use {_data.Name(used.Instance)} now.");
            }

            return;
        }

        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
        {
            return;
        }

        AcceptEvent();
        if (mouse.Pressed && Under(mouse.Position) is { } item)
        {
            if (item.Placement.Locked)
            {
                _say(Why(SackResult.LOCKED));
                return;
            }

            _dragged = item.Instance.InstanceId;
            _rotation = item.Placement.Rotation;
            _grab = (mouse.Position - Place(item).Position) / Cell;
        }
        else if (!mouse.Pressed && Dragged() is { } dragged)
        {
            _dragged = null;
            LetGo(dragged, mouse.Position);
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_run.Campaign.Run is null)
        {
            return;
        }

        var frame = new Rect2(Vector2.Zero, Size);
        DrawRect(frame, new Color(Look.Panel, 0.95f));
        DrawRect(frame, Look.Burlap, false, 2);
        DrawGrid(SackArea.MAIN, "Sack");
        DrawGrid(SackArea.SECRET_POCKET, "Secret pocket (safe if you are caught)");

        var dragged = Dragged();
        foreach (var item in Sack.Items.Where(item => item != dragged))
        {
            DrawItem(item, Place(item).Position, item.Placement.Rotation, Colors.White);
        }

        var mouse = GetLocalMousePosition();
        if (dragged is not null)
        {
            var at = mouse - (_grab * Cell);
            DrawTarget(dragged, at);
            DrawItem(dragged, at, _rotation, new Color(1, 1, 1, 0.8f));
        }

        var about = dragged ?? Under(mouse);
        var text = about is null
            ? "Drag to move. R turns.\nDrag out of the sack to drop.\nRight-click to eat or drink."
            : _data.Describe(about.Instance);
        DrawMultilineString(
            ThemeDB.FallbackFont, new Vector2(Pad, Size.Y - TextHeight + 8), text, HorizontalAlignment.Left, Size.X - (Pad * 2), 14, modulate: Look.Ivory);
    }

    private static bool NeedsFlips(SackItem item) => CurseRules.SecondsToFlip(item.Def, item.Instance) is not null;

    private SackItem? Dragged() => Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == _dragged);

    private GridFootprint GridOf(SackArea area) => area == SackArea.MAIN ? Sack.MainGrid : Sack.PocketGrid;

    private Rect2 Bounds(SackArea area)
    {
        var grid = GridOf(area);
        var top = area == SackArea.MAIN ? Pad + 24 : Pad + 24 + (Sack.MainGrid.Height * Cell) + 34;
        return new Rect2(Pad, top, grid.Width * Cell, grid.Height * Cell);
    }

    private Rect2 Place(SackItem item)
    {
        var packed = PackedItem.From(item.Def, item.Instance);
        return new Rect2(
            Bounds(item.Area).Position + (new Vector2(packed.Origin.X, packed.Origin.Y) * Cell),
            new Vector2(packed.Footprint.Width, packed.Footprint.Height) * Cell);
    }

    private SackItem? Under(Vector2 mouse) => Sack.Items.FirstOrDefault(item => Place(item).HasPoint(mouse));

    /// <summary>The area and square an item held here would go to, or null when it is not over a grid.</summary>
    private (SackArea Area, GridPoint Origin)? Target(Vector2 topLeft)
    {
        // The square under the item's first square counts, so a small slip is forgiven.
        var middle = topLeft + new Vector2(Cell / 2, Cell / 2);
        foreach (var area in new[] { SackArea.MAIN, SackArea.SECRET_POCKET })
        {
            var bounds = Bounds(area);
            if (bounds.HasPoint(middle))
            {
                var square = ((middle - bounds.Position) / Cell).Floor();
                return (area, new GridPoint((int)square.X, (int)square.Y));
            }
        }

        return null;
    }

    private void LetGo(SackItem item, Vector2 mouse)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(mouse))
        {
            _do(new Drop(item.Instance.InstanceId));
            return;
        }

        if (Under(mouse) is { } other && other.Instance.InstanceId != item.Instance.InstanceId &&
            item.Def.Stack is not null && other.Def.Id == item.Def.Id)
        {
            if (!_do(new Merge(item.Instance.InstanceId, other.Instance.InstanceId)))
            {
                _say("Those two don't stack.");
            }

            return;
        }

        if (Target(mouse - (_grab * Cell)) is { } target)
        {
            TryPut(item, target.Area, target.Origin, _rotation);
        }
    }

    private void TryPut(SackItem item, SackArea area, GridPoint origin, int rotation)
    {
        var reason = Fits(item, area, origin, rotation);
        if (reason == SackResult.OK)
        {
            _do(new Rearrange(item.Instance.InstanceId, area, origin.X, origin.Y, rotation));
        }
        else
        {
            _say(Why(reason));
        }
    }

    /// <summary>Tries it in a copy of the sack.</summary>
    private SackResult Fits(SackItem item, SackArea area, GridPoint origin, int rotation)
    {
        var copy = new Sack(Sack.MainGrid, Sack.PocketGrid, _data.Catalog.Items);
        foreach (var other in Sack.Items)
        {
            copy.Place(other.Instance, other.Area, other.Placement.Origin, other.Placement.Rotation);
        }

        return copy.Move(item.Instance.InstanceId, area, origin, rotation);
    }

    private void DrawGrid(SackArea area, string name)
    {
        var bounds = Bounds(area);
        DrawString(ThemeDB.FallbackFont, bounds.Position - new Vector2(0, 7), name, fontSize: 15, modulate: Look.Ivory);
        var grid = GridOf(area);
        for (var y = 0; y < grid.Height; y++)
        {
            for (var x = 0; x < grid.Width; x++)
            {
                var square = new Rect2(bounds.Position + (new Vector2(x, y) * Cell), new Vector2(Cell, Cell));
                DrawRect(square, area == SackArea.MAIN ? Look.BurlapDark : Look.Teal);
                DrawRect(square, Look.Burlap, false, 1);
            }
        }
    }

    private void DrawTarget(SackItem item, Vector2 topLeft)
    {
        if (Target(topLeft) is not { } target)
        {
            return;
        }

        var size = _rotation % 180 == 0 ? item.Def.Footprint : new GridFootprint(item.Def.Footprint.Height, item.Def.Footprint.Width);
        var fits = Fits(item, target.Area, target.Origin, _rotation) == SackResult.OK;
        DrawRect(
            new Rect2(
                Bounds(target.Area).Position + (new Vector2(target.Origin.X, target.Origin.Y) * Cell),
                new Vector2(size.Width, size.Height) * Cell),
            new Color(fits ? Look.Green : Look.Red, 0.35f));
    }

    private void DrawItem(SackItem item, Vector2 topLeft, int rotation, Color tint)
    {
        var (atlas, region) = _data.Picture($"item.icon.{item.Def.Id}");
        var flat = new Vector2(item.Def.Footprint.Width, item.Def.Footprint.Height) * Cell;
        var size = rotation is 90 or 270 ? new Vector2(flat.Y, flat.X) : flat;
        DrawSetTransform(topLeft + (size / 2), Mathf.DegToRad(rotation));
        DrawTextureRectRegion(atlas, new Rect2(-flat / 2, flat), region, tint);
        DrawSetTransform(Vector2.Zero);
        DrawRect(new Rect2(topLeft, size), item.Placement.Locked ? Look.Violet : Look.Bone, false, item.Placement.Locked ? 3 : 1);
        if (_data.IsCursed(item.Instance))
        {
            var (marks, mark) = _data.Picture("fx.marker.cursed");
            DrawTextureRectRegion(marks, new Rect2(topLeft + new Vector2(size.X - 20, 2), new Vector2(18, 18)), mark);
        }

        if (item.Instance.StackUnits > 1)
        {
            var at = topLeft + new Vector2(4, size.Y - 5);
            DrawStringOutline(ThemeDB.FallbackFont, at, $"{item.Instance.StackUnits}", fontSize: 14, size: 5, modulate: Look.Ink);
            DrawString(ThemeDB.FallbackFont, at, $"{item.Instance.StackUnits}", fontSize: 14, modulate: Look.Ivory);
        }
    }
}
