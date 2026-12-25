using Godot;
using LGS.Headless;

namespace LGS.Game;

/// <summary>The way in, before the first floor. Between floors, <see cref="RunScreen"/> shows the same cards.</summary>
public partial class StairsScreen : Control
{
    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private StairsPanel _stairs = null!;

    public StairsScreen()
    {
    }

    public StairsScreen(GameData data, HeadlessRun run)
    {
        _data = data;
        _run = run;
    }

    /// <summary>Everything is chosen, and the floor is ready.</summary>
    public event Action? Chosen;

    /// <summary>The player goes back to the menu. The same choice waits there.</summary>
    public event Action? Left;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = _data.Skin.Theme;
        AddChild(_stairs = new StairsPanel(_data, _run, Do));
        var leave = Look.Button("Save and leave", () => Left?.Invoke());
        AddChild(leave);
        leave.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 24);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.PhysicalKeycode == Key.Escape)
        {
            Left?.Invoke();
        }
        else
        {
            _stairs.Press(key.PhysicalKeycode);
        }
    }

    private void Do(PlayerAction action)
    {
        _run.Do(action);
        if (_run.Choosing)
        {
            _stairs.Refresh();
        }
        else
        {
            Chosen?.Invoke();
        }
    }
}
