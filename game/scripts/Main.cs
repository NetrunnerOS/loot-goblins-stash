using Godot;
using LGS.Core.Rules;
using LGS.Save;

namespace LGS.Game;

/// <summary>Opens the saved game and switches between home and a run.</summary>
public partial class Main : Node
{
    private GameData _data = null!;
    private SaveFile _save = null!;
    private Campaign? _campaign;
    private Node? _screen;

    public override void _Ready()
    {
        try
        {
            _data = new GameData();
            _save = new SaveFile(Path.Combine(GameData.UserFolder, "game.save"), _data.Catalog, _data.Tuning);
            _campaign = _save.Open();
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
        home.Entered += () =>
        {
            var run = new RunScreen(_data, _campaign!);
            run.Left += GoHome;
            Show(run);
        };
        home.StartedOver += StartOver;
        Show(home);
    }

    private void StartOver()
    {
        string news;
        try
        {
            (_campaign, var old) = _save.StartOver();
            news = "A new game." + (old is null ? "" : $" The old one is kept as {old}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            news = $"No new game, because the old one could not be put aside.\n{ex.Message}";
        }

        GoHome(news);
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
