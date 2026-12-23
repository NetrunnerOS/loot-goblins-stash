using Godot;
using LGS.Core.Model;
using LGS.Headless;

namespace LGS.Game;

/// <summary>The three things an Effigy Hex can do, picked with the keys 1 to 3 or a click. The game goes on meanwhile.</summary>
public partial class HexPanel : PanelContainer
{
    /// <summary>The key that opened the panel does not pick something by being pressed twice.</summary>
    private const ulong TooSoonMilliseconds = 300;

    private static readonly HexKind[] Kinds = [HexKind.CORPSE_TWITCH, HexKind.LEAD_MARROW, HexKind.RED_MIST];

    private readonly HeadlessStage _stage = null!;
    private readonly Button[] _buttons = [];
    private string _item = "";
    private ulong _opened;

    public HexPanel()
    {
    }

    /// <param name="cast">Gets the hex and what it should do.</param>
    public HexPanel(GameData data, HeadlessStage stage, Action<string, HexKind> cast)
    {
        _stage = stage;
        var list = new VBoxContainer { CustomMinimumSize = new Vector2(330, 0) };
        list.AddChild(Look.Text("Hex the nearest heroes", 18, Look.Amber));
        string[] effects =
        [
            "A body twitches: they go and look",
            $"Lead legs: slow for {data.Tuning.Value("use.hex.slowSeconds"):0} s",
            $"Red mist: they hit each other for {data.Tuning.Value("use.hex.rageSeconds"):0} s",
        ];
        _buttons = [.. Kinds.Select((kind, index) => Look.Button($"{index + 1}   {effects[index]}", () =>
        {
            Visible = false;
            cast(_item, kind);
        }))];
        foreach (var button in _buttons)
        {
            list.AddChild(button);
        }

        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        AddChild(Look.Box(list));
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetTop = OffsetBottom = -100;
    }

    public void Open(string item)
    {
        (_item, _opened, Visible) = (item, Time.GetTicksMsec(), true);
        Refresh();
    }

    /// <param name="index">0 to 2. Anything else closes the panel.</param>
    public void Choose(int index)
    {
        if (Time.GetTicksMsec() - _opened < TooSoonMilliseconds)
        {
            return;
        }

        if (index >= Kinds.Length)
        {
            Visible = false;
        }
        else if (!_buttons[index].Disabled)
        {
            _buttons[index].EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    /// <summary>Call this after every step.</summary>
    public void Refresh()
    {
        if (!Visible)
        {
            return;
        }

        if (_stage.Trip?.Sack.Items.Any(item => item.Instance.InstanceId == _item) != true)
        {
            Visible = false;
            return;
        }

        foreach (var (button, kind) in _buttons.Zip(Kinds))
        {
            button.Disabled = !_stage.Play.Supplies.CanHex(kind);
        }
    }
}
