using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Save;

namespace LGS.Game;

/// <summary>Opens the saved game and switches between home, runs and raids.</summary>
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
            (_screen as StageScreen)?.SaveRecording();
            GetTree().Quit();
        }
    }

    private void GoHome(string? news)
    {
        var home = new HomeScreen(_data, _campaign!, news);
        home.Entered += () =>
        {
            if (_campaign!.Raid is not null)
            {
                Raid(_campaign, null);
                return;
            }

            var run = new RunScreen(_data, _campaign);
            run.Left += GoHome;
            Show(run);
        };
        home.Preparing += PrepareRaid;
        Show(home);
    }

    /// <param name="practice">Null for a real raid.</param>
    private void PrepareRaid(GoblinVariantId goblin, Practice? practice)
    {
        var setup = new RaidSetupScreen(_data, _campaign!, goblin, practice);
        setup.Back += () => GoHome(null);
        setup.Started += Raid;
        Show(setup);
    }

    private void Raid(Campaign campaign, Practice? practice)
    {
        var raid = new RaidScreen(_data, campaign, practice is not null);
        raid.Left += GoHome;
        raid.Again += () => PrepareRaid(practice!.Plan!.Goblin, practice);
        Show(raid);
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
