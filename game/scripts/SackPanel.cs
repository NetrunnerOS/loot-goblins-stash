using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>The sack, the secret pocket, the Alchemist's potion slots and the Hobgoblin's hands. Items are dragged with the mouse, dropped when dragged out, eaten or drunk with a right-click, and wrapped by dragging a wrap onto them.</summary>
public partial class SackPanel : Control
{
    /// <summary>One square, as big as the item pictures are drawn.</summary>
    private const float Cell = 48;

    private const float Pad = 30;
    private const float TitleHeight = 36;

    /// <summary>Between two areas beside each other.</summary>
    private const float Gap = 24;

    /// <summary>The label with what the mouse points at, beside the sack.</summary>
    private const float WidestLabel = 250;
    private const float LabelPad = 14;
    private const int LabelFont = 14;

    private readonly GameData _data = null!;
    private readonly HeadlessStage _stage = null!;
    private readonly Func<PlayerAction, bool> _do = null!;
    private readonly Action<string> _say = null!;
    private readonly SeamTearRules _tears = null!;
    private string? _dragged;
    private int _rotation;

    /// <summary>Where in the item it was grabbed, in squares.</summary>
    private Vector2 _grab;

    public SackPanel()
    {
    }

    public SackPanel(GameData data, HeadlessStage stage, Func<PlayerAction, bool> act, Action<string> say)
    {
        _data = data;
        _stage = stage;
        _do = act;
        _say = say;
        _tears = new SeamTearRules(data.Tuning);
        SetAnchorsPreset(LayoutPreset.CenterRight);
        var size = new Vector2(
            Whole(Math.Max(Sack.MainGrid.Width * Cell, 300) + (Pad * 2)),
            Whole(Rows.Sum(HeightOf) + (Pad * 2)));
        OffsetLeft = -size.X - 20;
        OffsetRight = -20;
        OffsetTop = -size.Y / 2;
        OffsetBottom = size.Y / 2;
        VisibilityChanged += () => _dragged = null;
    }

    private Sack Sack => _stage.Trip!.Sack;

    /// <summary>What this goblin has, from top to bottom and from left to right.</summary>
    private IEnumerable<(SackArea Area, string Name)[]> Rows => new (SackArea Area, string Name)[][]
    {
        [(SackArea.MAIN, "Sack")],
        [(SackArea.SECRET_POCKET, "Secret pocket"), (SackArea.WEAPON_HAND, "Weapon"), (SackArea.SHIELD_HAND, "Shield")],
        [(SackArea.POTION_SLOTS, "Potion slots")],
    }.Select(row => row.Where(area => Sack.GridOf(area.Area).Cells > 0).ToArray()).Where(row => row.Length > 0);

    private IEnumerable<(SackArea Area, string Name)> Areas => Rows.SelectMany(row => row);

    /// <summary>Why an item could not go where the player wanted.</summary>
    public static string Why(SackResult result) => result switch
    {
        SackResult.OUT_OF_BOUNDS or SackResult.OVERLAP => "Doesn't fit.",
        SackResult.CANNOT_TURN => "Can't be turned.",
        SackResult.NOT_FOR_POCKET => "Not in the secret pocket.",
        SackResult.NOT_FOR_POTION_SLOTS => "Only potions and flasks.",
        SackResult.NOT_FOR_HAND => "Not for that hand.",
        SackResult.LOCKED => "The curse holds it in place.",
        SackResult.STACK_FULL => "Stack full.",
        _ => "They don't stack.",
    };

    /// <summary>The item under the mouse, while the sack is open and nothing is being dragged.</summary>
    public SackItem? Pointed => Visible && _dragged is null ? Under(GetLocalMousePosition()) : null;

    public bool IsDragging => Visible && _dragged is not null;

    /// <summary>True when the open sack is between the mouse and the floor.</summary>
    public bool CoversMouse => Visible && new Rect2(Vector2.Zero, Size).HasPoint(GetLocalMousePosition());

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

    /// <summary>
    /// Crushes what the mouse points at. In a hurry, with the sack closed or pointing at nothing, it takes the
    /// least valuable thing that is shattered.
    /// </summary>
    public void Crush()
    {
        if (!CanCrush)
        {
            _say("This goblin can't do that.");
            return;
        }

        var tricks = _stage.Play.Tricks;
        var under = Visible && _dragged is null ? Under(GetLocalMousePosition()) : null;
        var item = under ?? Sack.Items.Where(item => tricks.CanCrush(item.Instance.InstanceId)).MinBy(item => _data.Worth(item.Instance));
        if (item is null || !_do(new Crush(item.Instance.InstanceId)))
        {
            _say(item is null ? "Nothing is shattered." : "Only shattered things.");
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
                _say(Supplies.IsThrown(used.Def.Id) ? "Throw it with a number key."
                    : Supplies.IsPutOn(used.Def.Id) ? "Drag it onto an item."
                    : FoodRules.IsFood(used.Def.Id) ? "You don't need that now."
                    : Belt.Fits(used.Def.Id) ? "Use it with a number key."
                    : "You can't use that.");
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
        if (_stage.Trip is null)
        {
            return;
        }

        var frame = new Rect2(Vector2.Zero, Size);
        DrawStyleBox(_data.Skin.Frame("ui.sack.panel"), frame);
        if (_tears.IsAtRisk(_stage.Play.Goblin.Load.Ratio, _stage.Trip.Perks.TearThresholdL))
        {
            DrawStyleBox(_data.Skin.Frame("ui.sack.strain"), frame);
        }

        foreach (var (area, name) in Areas)
        {
            DrawGrid(area, name);
        }

        var dragged = Dragged();
        foreach (var item in Sack.Items.Where(item => item != dragged))
        {
            DrawRect(Place(item), new Color(Look.BurlapDark, 0.6f));
            DrawItem(item, Place(item).Position, item.Placement.Rotation, Colors.White);
        }

        var mouse = GetLocalMousePosition();
        if (dragged is not null)
        {
            var at = mouse - (_grab * Cell);
            DrawTarget(dragged, at);
            DrawItem(dragged, at, _rotation, new Color(1, 1, 1, 0.8f));
        }

        else if (Under(mouse) is { } about)
        {
            DrawLabel(about);
        }
    }

    private bool CanCrush => _stage.Trip!.Perks.Has(PerkIds.VolatileRecycling);

    private static bool NeedsFlips(SackItem item) => CurseRules.SecondsToFlip(item.Def, item.Instance) is not null;

    private SackItem? Dragged() => Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == _dragged);

    /// <summary>A size at which the burlap border repeats without a cut stitch.</summary>
    private static float Whole(float size) => (Mathf.Ceil((size - (Skin.SackRim * 2)) / Cell) * Cell) + (Skin.SackRim * 2);

    private Rect2 Bounds(SackArea area)
    {
        var grid = Sack.GridOf(area);
        var above = Rows.TakeWhile(row => row.All(other => other.Area != area)).Sum(HeightOf);
        var before = Rows.First(row => row.Any(other => other.Area == area))
            .TakeWhile(other => other.Area != area).Sum(other => (Sack.GridOf(other.Area).Width * Cell) + Gap);
        var left = Mathf.Round((Size.X - (Sack.MainGrid.Width * Cell)) / 2);
        return new Rect2(left + before, Pad + above + TitleHeight - 6, grid.Width * Cell, grid.Height * Cell);
    }

    private float HeightOf((SackArea Area, string Name)[] row) =>
        TitleHeight + (row.Max(area => Sack.GridOf(area.Area).Height) * Cell);

    private static bool IsHand(SackArea area) => area is SackArea.WEAPON_HAND or SackArea.SHIELD_HAND;

    private Rect2 Place(SackItem item)
    {
        var packed = PackedItem.From(item.Def, item.Instance);
        return new Rect2(
            Bounds(item.Area).Position + (new Vector2(packed.Origin.X, packed.Origin.Y) * Cell),
            new Vector2(packed.Footprint.Width, packed.Footprint.Height) * Cell);
    }

    private SackItem? Under(Vector2 mouse) => Sack.Items.FirstOrDefault(item => Place(item).HasPoint(mouse));

    /// <summary>What the mouse points at while dragging a wrap or Holy Water, when it would do something there.</summary>
    private SackItem? UseTarget(SackItem dragged) =>
        Under(GetLocalMousePosition()) is { } target &&
        _stage.Play.Supplies.CanUseOn(dragged.Instance.InstanceId, target.Instance.InstanceId) ? target : null;

    /// <summary>Where an item held here would go, or null when it is not over a grid. In a hand there is only one way to hold it.</summary>
    private PackedPlace? Target(Vector2 topLeft)
    {
        // The square under the item's first square counts, so a small slip is forgiven.
        var middle = topLeft + new Vector2(Cell / 2, Cell / 2);
        foreach (var (area, _) in Areas)
        {
            var bounds = Bounds(area);
            if (bounds.HasPoint(middle))
            {
                var square = ((middle - bounds.Position) / Cell).Floor();
                return IsHand(area)
                    ? new PackedPlace(area, default, 0)
                    : new PackedPlace(area, new GridPoint((int)square.X, (int)square.Y), _rotation);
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

        if (UseTarget(item) is { } target)
        {
            var name = _data.Def(target.Instance).Name;
            _say(!_do(new UseOn(item.Instance.InstanceId, target.Instance.InstanceId)) ? "Not yet."
                : item.Def.Id == SupplyIds.HolyWater ? $"{name}: the curse sleeps."
                : $"{name}: silent.");
            return;
        }

        if (Under(mouse) is { } other && other.Instance.InstanceId != item.Instance.InstanceId &&
            item.Def.Stack is not null && other.Def.Id == item.Def.Id)
        {
            if (!_do(new Merge(item.Instance.InstanceId, other.Instance.InstanceId)))
            {
                _say("They don't stack.");
            }

            return;
        }

        if (Target(mouse - (_grab * Cell)) is { } spot)
        {
            TryPut(item, spot.Area, spot.Origin, spot.Rotation);
        }
    }

    private void TryPut(SackItem item, SackArea area, GridPoint origin, int rotation)
    {
        var reason = Sack.CheckMove(item.Instance.InstanceId, area, origin, rotation);
        if (reason == SackResult.OK)
        {
            _do(new Rearrange(item.Instance.InstanceId, area, origin.X, origin.Y, rotation));
        }
        else
        {
            _say(reason == SackResult.OVERLAP && IsHand(area) ? "That hand is full." : Why(reason));
        }
    }

    private void DrawGrid(SackArea area, string name)
    {
        var bounds = Bounds(area);
        var (cloth, rim) = area switch
        {
            SackArea.MAIN => ("ui.sack.squares", Skin.SquaresRim),
            SackArea.SECRET_POCKET => ("ui.sack.pocket", Skin.PatchRim),
            _ => ("ui.sack.potions", Skin.PatchRim),
        };
        var title = bounds.Position - new Vector2(0, rim + 5);
        DrawStringOutline(ThemeDB.FallbackFont, title, name, fontSize: 15, size: 5, modulate: Look.Ink);
        DrawString(ThemeDB.FallbackFont, title, name, fontSize: 15, modulate: Look.Ivory);
        DrawStyleBox(_data.Skin.Frame(cloth), bounds.Grow(rim));
    }

    /// <summary>Left of the sack, next to the item, and as big as its words.</summary>
    private void DrawLabel(SackItem item)
    {
        var words = _data.Items.Label(item.Instance, _stage.Trip!.Perks, Sack.CanHoldGear);
        var width = Math.Min(WidestLabel, Mathf.Ceil(ThemeDB.FallbackFont.GetMultilineStringSize(words, fontSize: LabelFont).X) + 1);
        var height = Mathf.Ceil(ThemeDB.FallbackFont.GetMultilineStringSize(words, width: width, fontSize: LabelFont).Y);
        var size = new Vector2(width, height) + new Vector2(LabelPad * 2, LabelPad * 2);
        var top = Math.Clamp(Place(item).Position.Y, 0, Math.Max(0, Size.Y - size.Y));
        var label = new Rect2(new Vector2(-size.X - 4, Mathf.Round(top)), size);
        DrawStyleBox(_data.Skin.Frame("ui.panel.slim"), label);
        DrawMultilineString(
            ThemeDB.FallbackFont,
            label.Position + new Vector2(LabelPad, LabelPad + ThemeDB.FallbackFont.GetAscent(LabelFont)),
            words,
            HorizontalAlignment.Left,
            width,
            LabelFont,
            modulate: Look.Ivory);
    }

    private void DrawTarget(SackItem item, Vector2 topLeft)
    {
        if (UseTarget(item) is { } used)
        {
            DrawRect(Place(used), new Color(Look.Amber, 0.5f));
            return;
        }

        if (Target(topLeft) is not { } target)
        {
            return;
        }

        var size = target.Rotation % 180 == 0 ? item.Def.Footprint : new GridFootprint(item.Def.Footprint.Height, item.Def.Footprint.Width);
        var fits = Sack.CheckMove(item.Instance.InstanceId, target.Area, target.Origin, target.Rotation) == SackResult.OK;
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
        var wrap = item.Instance.Wrap switch
        {
            ItemWrap.MUFFLE_WAX => "fx.item.wrap-wax.cover",
            ItemWrap.GOSSAMER_SILK => item.Def.Footprint.Cells == 1 ? "fx.item.wrap-silk.1x1" : "fx.item.wrap-silk.2x2",
            _ => null,
        };
        if (wrap is not null)
        {
            var (wraps, cover) = _data.Picture(wrap);
            DrawTextureRectRegion(wraps, new Rect2(topLeft, size), cover, tint);
        }

        DrawRect(new Rect2(topLeft, size), item.Placement.Locked ? Look.Violet : Look.Panel, false, item.Placement.Locked ? 3 : 1);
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
