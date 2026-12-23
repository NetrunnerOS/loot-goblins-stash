using Godot;
using LGS.Core.Rules;
using LGS.Save;

namespace LGS.Game;

/// <summary>Opens the saved game and switches between home and a run.</summary>
public partial class Main : Node
{
    private GameData _data = null!;
    private Campaign? _campaign;
    private Node? _screen;

    public override void _Ready()
    {
        try
        {
            _data = new GameData();
            _campaign = new SaveFile(Path.Combine(GameData.UserFolder, "game.save"), _data.Catalog, _data.Tuning).Open();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Show(new MessageScreen($"The game cannot start.\n\n{ex.Message}\n\nSaves are in {GameData.UserFolder}"));
            return;
        }

        GoHome(null);
    }

    public override void _Notification(int what)
    {
        // Everything that matters is saved as it happens. This only finishes the recording.
        if (what == NotificationWMCloseRequest)
        {
            (_screen as RunScreen)?.SaveRecording();
            GetTree().Quit();
        }
    }

    private void GoHome(string? news)
    {
        var home = new HomeScreen(_data, _campaign!, news);
        home.Entered += Play;
        Show(home);
    }

    private void Play()
    {
        var run = new RunScreen(_data, _campaign!);
        run.Left += GoHome;
        run.SpeedChanged += () =>
        {
            _data.NextTrialSpeed();
            Play();
        };
        Show(run);
    }

    private void Show(Node screen)
    {
        _screen?.QueueFree();
        _screen = screen;
        AddChild(screen);
    }
}

public partial class MessageScreen(string message) : CenterContainer
{
    public MessageScreen()
        : this("")
    {
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(Look.Text(message));
    }
}
