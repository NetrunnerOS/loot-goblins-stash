using Godot;

namespace LGS.Game;

/// <summary>Shows one tip on top of everything, until the player has read it.</summary>
public partial class TipWindow : Control
{
    private const float TextWidth = 400;
    private const float PictureSize = 64;

    /// <summary>Keys count only after this long, because the player may just be pressing one for something else.</summary>
    private const ulong DeafMilliseconds = 500;

    private readonly GameData _data = null!;
    private readonly Tip _tip = null!;
    private readonly bool _low;
    private readonly Action _closed = null!;
    private ulong _since;

    public TipWindow()
    {
    }

    /// <param name="low">In the lower half of the screen, so that the goblin stays in view.</param>
    /// <param name="closed">Called after the player has read it. It is gone by then.</param>
    public TipWindow(GameData data, Tip tip, bool low, Action closed)
    {
        _data = data;
        _tip = tip;
        _low = low;
        _closed = closed;
    }

    public override void _Ready()
    {
        _since = Time.GetTicksMsec();

        // Fills the screen, also inside a container.
        TopLevel = true;
        Theme = _data.Skin.Theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new ColorRect { Color = new Color(Look.Ink, 0.45f), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var window = Look.Box(Content());
        AddChild(window);
        window.SetAnchorsAndOffsetsPreset(_low ? LayoutPreset.CenterBottom : LayoutPreset.Center);
        (window.GrowHorizontal, window.GrowVertical) = (GrowDirection.Both, _low ? GrowDirection.Begin : GrowDirection.Both);
        if (_low)
        {
            (window.OffsetTop, window.OffsetBottom) = (-88, -88);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false } key &&
            key.PhysicalKeycode is Key.E or Key.Enter or Key.KpEnter or Key.Space or Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            if (Time.GetTicksMsec() - _since >= DeafMilliseconds)
            {
                Close();
            }
        }
    }

    private VBoxContainer Content()
    {
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 10);
        list.AddChild(Look.Text(_tip.Title, 22, Look.Amber));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        if (_tip.Picture is { } picture)
        {
            var (atlas, region) = _data.Picture(picture);
            row.AddChild(new TextureRect
            {
                Texture = new AtlasTexture { Atlas = atlas, Region = region },
                CustomMinimumSize = new Vector2(PictureSize, PictureSize),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
            });
        }

        row.AddChild(Look.Rich(_tip.Text, TextWidth));
        list.AddChild(row);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        var never = Look.Button("No more tips", () =>
        {
            _data.Tips.TurnOff();
            Close();
        });
        Look.Hint(never, "The pause menu brings them back.");
        buttons.AddChild(never);
        buttons.AddChild(Look.Button("E: got it", Close));
        list.AddChild(buttons);
        return list;
    }

    private void Close()
    {
        _data.Tips.Read(_tip.Id);
        GetParent().RemoveChild(this);
        QueueFree();
        _closed();
    }
}
