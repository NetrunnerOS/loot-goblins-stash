using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>
/// One run being played. It turns keys into actions for <see cref="HeadlessRun"/>, which holds all the
/// rules, and shows the result. Every action is recorded, so any run can be played again.
/// </summary>
public partial class RunScreen : Node
{
    private const double RecordEverySeconds = 30;

    // After a hitch the game slows down for a moment instead of jumping ahead.
    private const double LongestFrame = 0.25;

    /// <summary>Share of the way to the goblin that the camera covers, per second. Higher sticks closer.</summary>
    private const double CameraPull = 10;

    /// <summary>Time to play between two tips, unless the second one can't wait.</summary>
    private const double TipGapSeconds = 8;

    private const float MinZoom = 0.6f;
    private const float MaxZoom = 2.5f;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Reach _reach = null!;
    private readonly string _recording = "";
    private readonly Camera2D _camera = new() { Zoom = new Vector2(1.4f, 1.4f) };
    private FloorDrawing _floor = null!;
    private Hud _hud = null!;
    private SackPanel _sack = null!;
    private DealPanel _deals = null!;
    private HexPanel _hex = null!;
    private Belt _belt = null!;
    private Control _pause = null!;
    private TipBook _book = null!;
    private Control _screen = null!;

    /// <summary>The tip on the screen. The run stands still while there is one.</summary>
    private TipWindow? _tip;
    private double _sinceTip = TipGapSeconds;
    private IReadOnlyList<Option> _options = [];
    private string? _picked;
    private FloorExit? _confirming;
    private double _waiting;
    private double _sinceRecorded;
    private bool _over;

    /// <summary>Keys pressed since the last step, so that a quick tap between two steps still counts.</summary>
    private readonly HashSet<Key> _tapped = [];

    public RunScreen()
    {
    }

    public RunScreen(GameData data, Campaign campaign)
    {
        _data = data;
        _run = new HeadlessRun(data.Catalog, data.Tuning, campaign);
        _reach = new Reach(data, _run);
        var folder = Directory.CreateDirectory(Path.Combine(GameData.UserFolder, "replays"));
        _recording = Path.Combine(folder.FullName, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json");
    }

    /// <summary>The run is over, or the player went to the menu. Tells what happened.</summary>
    public event Action<string?>? Left;

    public override void _Ready()
    {
        _floor = new FloorDrawing(_data, _run);
        AddChild(_floor);
        AddChild(_camera);
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Hud(_data, _run);
        _sack = new SackPanel(_data, _run, Do, _hud.Say) { Visible = false };
        _deals = new DealPanel(_data, _run, Do, _hud.Say) { Visible = false };
        _hex = new HexPanel(_data, _run, Cast) { Visible = false };
        _belt = new Belt(_data, _run);
        _book = new TipBook(_data);
        _pause = PauseMenu();
        _pause.Visible = false;
        _screen = new Control { Theme = _data.Skin.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_screen);
        foreach (var part in new Control[] { new EdgeArrows(_data, _run, _floor), _hud, _belt, _sack, _deals, _hex, _pause })
        {
            _screen.AddChild(part);
        }

        Refresh();
        _camera.Position = _floor.GoblinAt;
    }

    public override void _Process(double delta)
    {
        if (_over)
        {
            return;
        }

        if (!_pause.Visible && _tip is null)
        {
            _waiting += Math.Min(delta, LongestFrame);
            _sinceRecorded += delta;
            _sinceTip += delta;
            while (_waiting >= HeadlessRun.TickSeconds && !_over)
            {
                _waiting -= HeadlessRun.TickSeconds;
                Do(Held());
                _tapped.Clear();
            }

            ShowTip();
        }

        if (_over)
        {
            return;
        }

        if (_sinceRecorded >= RecordEverySeconds)
        {
            SaveRecording();
        }

        _floor.Aim = _belt.CanThrow && !_sack.CoversMouse ? Aim() : null;
        _floor.Show((float)(_waiting / HeadlessRun.TickSeconds), delta);
        _camera.Position = _camera.Position.Lerp(_floor.GoblinAt, 1 - (float)Math.Exp(-CameraPull * delta));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_over || _tip is not null)
        {
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true } wheel &&
            wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var zoom = Math.Clamp(_camera.Zoom.X * (wheel.ButtonIndex == MouseButton.WheelUp ? 1.1f : 1 / 1.1f), MinZoom, MaxZoom);
            _camera.Zoom = new Vector2(zoom, zoom);
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.PhysicalKeycode == Key.Escape)
        {
            Escape();
        }
        else if (!_pause.Visible)
        {
            _tapped.Add(key.PhysicalKeycode);
            Press(key.PhysicalKeycode);
        }
    }

    /// <summary>Writes down everything done so far. The game goes on when that fails.</summary>
    public void SaveRecording()
    {
        _sinceRecorded = 0;
        try
        {
            File.WriteAllText(_recording, _run.ToReplay().ToJson());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The recording was not saved: {ex.Message}");
        }
    }

    /// <summary>What the movement keys ask for right now. Up on the screen is away from the viewer.</summary>
    private Go Held()
    {
        var right = Down(Key.D, Key.Right) - Down(Key.A, Key.Left);
        var down = Down(Key.S, Key.Down) - Down(Key.W, Key.Up);
        var stance = Input.IsPhysicalKeyPressed(Key.Ctrl) ? Stance.CROUCH
            : Input.IsPhysicalKeyPressed(Key.Shift) ? Stance.SPRINT
            : Stance.WALK;
        return new Go(right + down, down - right, stance, 1);
    }

    private int Down(Key key, Key other) => IsDown(key) || IsDown(other) ? 1 : 0;

    private bool IsDown(Key key) => Input.IsPhysicalKeyPressed(key) || _tapped.Contains(key);

    private void Press(Key key)
    {
        switch (key)
        {
            case Key.E:
                DoOption();
                break;
            case Key.Q when _options.Count > 1:
                var next = (IndexOfPicked() + 1) % _options.Count;
                _picked = _options[next].Key;
                _confirming = null;
                Refresh();
                break;
            case >= Key.Key1 and < Key.Key1 + Belt.Keys when _hex.Visible:
                _hex.Choose((int)(key - Key.Key1));
                break;
            case >= Key.Key1 and < Key.Key1 + Belt.Keys:
                UseKey((int)(key - Key.Key1));
                break;
            case Key.Tab:
                _sack.Visible = !_sack.Visible;
                break;
            case Key.R:
                _sack.Turn();
                break;
            case Key.B:
                ToggleDeals();
                break;
            case Key.Space:
                Stab();
                break;
            case Key.F:
                SnuffLight();
                break;
            case Key.X:
                PlayDead();
                break;
            case Key.C:
                _sack.Crush();
                break;
            case Key.M:
                if (!Do(new MendSack()))
                {
                    _hud.Say(_run.Campaign.Run!.SackDurability >= _run.Campaign.Run.Perks.NewSack
                        ? "The sack is whole."
                        : "You need a Sinew-and-Needle Kit.");
                }

                break;
            case Key.F1:
                _hud.ToggleHelp();
                break;
        }
    }

    private void DoOption()
    {
        if (_options.Count == 0)
        {
            return;
        }

        var option = _options[IndexOfPicked()];
        if (option.Loot is { } loot)
        {
            if (_reach.PickUp(loot) is { } pickUp)
            {
                Do(pickUp);
            }
            else
            {
                _hud.Say("No room.");
            }
        }
        else if (option.Action is null)
        {
            _deals.Visible = true;
        }
        else if (option.Action is Leave leave && _confirming != leave.Exit)
        {
            _confirming = leave.Exit;
            _hud.Say(leave.Exit == FloorExit.DOWN
                ? "E again: go down for good."
                : _run.Campaign.Run!.OnLastFloor
                    ? "E again: go home, all done here."
                    : "E again: go home early.");
        }
        else
        {
            Do(option.Action);
        }
    }

    /// <summary>Uses what is on a number key. With the sack open, it puts the item under the mouse on that key instead.</summary>
    private void UseKey(int key)
    {
        if (_sack.Pointed is { } pointed)
        {
            var fits = Belt.Fits(pointed.Def.Id);
            if (fits)
            {
                _belt.Put(key, pointed.Def.Id);
            }

            _hud.Say(fits ? $"{pointed.Def.Name} is on key {key + 1}." : $"You can't use {pointed.Def.Name}.");
            return;
        }

        if (_belt.KindOn(key) is not { } kind)
        {
            _hud.Say($"Key {key + 1} is empty.");
        }
        else if (_belt.ItemOn(key) is not { } item)
        {
            _hud.Say($"No {_data.Catalog.Items[kind].Name} left.");
        }
        else if (FoodRules.IsFood(kind))
        {
            Consume(item);
        }
        else if (Supplies.IsThrown(kind))
        {
            Throw(item);
        }
        else if (Supplies.IsUsedInPlace(kind))
        {
            UseHere(item);
        }
        else if (kind == SupplyIds.EffigyHex)
        {
            _hex.Open(item.Instance.InstanceId);
        }
        else if (kind == TreasureIds.RoyalWrit)
        {
            if (!_run.Play.CanFrame(item.Instance.InstanceId))
            {
                _hud.Say("Nobody to frame here.");
                return;
            }

            Do(new Drop(item.Instance.InstanceId));
        }
        else
        {
            _sack.Visible = true;
            _hud.Say($"Drag the {item.Def.Name} onto an item.");
        }
    }

    private void Consume(SackItem item)
    {
        if (!Do(new Consume(item.Instance.InstanceId)))
        {
            _hud.Say("You don't need that now.");
        }
        else if (Held() is not { X: 0, Y: 0 })
        {
            _hud.Say("Stand still for that.");
        }
    }

    private void Throw(SackItem item)
    {
        if (_sack.CoversMouse)
        {
            _hud.Say("Point at the floor to throw.");
            return;
        }

        var (from, aim) = (_run.Play.Goblin.Position, Aim());
        var lands = _run.Play.Supplies.LandingSpot(aim);
        if (item.Def.Id == SupplyIds.LockAcid && _run.Play.Supplies.OozeAt(aim) is null)
        {
            _hud.Say("No Ooze there.");
        }
        else if (Do(new Use(item.Instance.InstanceId, aim.X, aim.Y)))
        {
            _floor.Burst(item.Def.Id, from, aim, lands);
        }
    }

    /// <summary>Marks the floor with chalk, or slams the hammer.</summary>
    private void UseHere(SackItem item)
    {
        var goblin = _run.Play.Goblin;
        if (Do(new Use(item.Instance.InstanceId, goblin.Position.X, goblin.Position.Y)))
        {
            _floor.Burst(item.Def.Id, goblin.Position, goblin.Position, goblin.Position);
        }
        else if (item.Def.Id == TreasureIds.Runehammer && goblin.SlamSeconds > 0)
        {
            _hud.Say($"Not yet. {Math.Ceiling(goblin.SlamSeconds)} s.");
        }
    }

    private void Cast(string item, HexKind kind)
    {
        var from = _run.Play.Goblin.Position;
        if (Do(new CastHex(item, kind)))
        {
            _floor.Burst(SupplyIds.EffigyHex, from, from, from);
            _hud.Say(kind switch
            {
                HexKind.CORPSE_TWITCH => "Somewhere, a body twitches.",
                HexKind.LEAD_MARROW => "Their legs turn to lead.",
                _ => "They see red!",
            });
        }
        else
        {
            _hud.Say(_run.Play.Supplies.CanHex(kind) ? "Not yet." : "Nobody to hex.");
        }
    }

    /// <summary>The spot on the floor under the mouse, to the centimetre.</summary>
    private WorldPoint Aim()
    {
        var spot = Look.FromScreen(_floor.GetGlobalMousePosition());
        return new WorldPoint(Math.Round(spot.X, 2), Math.Round(spot.Y, 2));
    }

    private void Stab()
    {
        if (_run.Goblin == GoblinVariantId.HOBGOBLIN)
        {
            _hud.Say("The Hobgoblin has no shiv.");
        }
        else if (Do(new Stab()))
        {
            _hud.Say("You stab a hero.");
        }
    }

    private void SnuffLight()
    {
        var play = _run.Play;
        if (!_run.Campaign.Run!.Perks.Has(PerkIds.SnuffDart))
        {
            _hud.Say("This goblin can't put out lights.");
        }
        else if (play.Tricks.LightTarget is not { } hero)
        {
            _hud.Say("No light near enough.");
        }
        else if (Do(new SnuffLight()))
        {
            _hud.Say($"The {hero.Def.DisplayName}'s light goes out.");
        }
        else
        {
            _hud.Say($"Not yet. {Math.Ceiling(play.Goblin.DartSeconds)} s.");
        }
    }

    private void PlayDead()
    {
        var goblin = _run.Play.Goblin;
        if (!_run.Campaign.Run!.Perks.Has(PerkIds.PlayPossum))
        {
            _hud.Say("This goblin can't play dead.");
        }
        else if (goblin.PlayingDead)
        {
            _hud.Say("Move to get up.");
        }
        else if (Do(new PlayDead()))
        {
            _hud.Say("Playing dead. Don't move.");
        }
        else
        {
            _hud.Say($"Not yet. {Math.Ceiling(goblin.PossumSeconds)} s.");
        }
    }

    private void ToggleDeals()
    {
        if (_deals.Visible)
        {
            _deals.Visible = false;
        }
        else if (_deals.HasSomeone)
        {
            _deals.Visible = true;
        }
        else
        {
            _hud.Say("Nobody is near enough.");
        }
    }

    private void Escape()
    {
        if (!_pause.Visible && _hex.Visible)
        {
            _hex.Visible = false;
            return;
        }

        if (!_pause.Visible && (_sack.Visible || _deals.Visible))
        {
            _sack.Visible = false;
            _deals.Visible = false;
            return;
        }

        _pause.Visible = !_pause.Visible;
    }

    /// <summary>The only way anything changes in the run.</summary>
    private bool Do(PlayerAction action)
    {
        if (_over)
        {
            return false;
        }

        try
        {
            var floor = _run.Floor;
            var before = _hud.Before();
            var done = _run.Do(action);
            if (_run.Result is { } result)
            {
                Finish(Tell(result));
                return done;
            }

            var entered = floor != _run.Floor;
            if (entered)
            {
                _picked = null;
                _deals.Visible = false;
                _hex.Visible = false;
            }

            _hud.After(before);
            _floor.AfterStep();
            if (entered)
            {
                _camera.Position = _floor.GoblinAt;
            }

            if (action is Go)
            {
                _floor.Moved();
            }

            Refresh();
            return done;
        }
        catch (Exception ex)
        {
            // The recording shows how it came to this.
            GD.PushError(ex.ToString());
            Finish($"Something broke, sorry. The recording is {_recording}\n{ex.Message}");
            return false;
        }
    }

    /// <summary>Explains what comes up for the first time.</summary>
    private void ShowTip()
    {
        // A window in the middle of a drag would leave the item hanging at the mouse.
        if (_over || _sack.IsDragging)
        {
            return;
        }

        var calm = _sinceTip >= TipGapSeconds && _run.Play.Goblin.Task is null && !_run.Play.Squads.Any(squad => squad.IsHunting);
        if (_book.InRun(new Moment(_run, _floor.Sight, _sack.Visible, calm, _belt.KeyOf)) is not { } tip)
        {
            return;
        }

        _tip = new TipWindow(_data, tip, low: true, () =>
        {
            _tip = null;
            _sinceTip = 0;
        });
        _screen.AddChild(_tip);
    }

    private void Refresh()
    {
        _options = _reach.Options();
        var index = IndexOfPicked();
        var option = _options.Count == 0 ? null : _options[index];
        _picked = option is not null && option.Key == _picked ? _picked : null;
        if ((option?.Action as Leave)?.Exit != _confirming)
        {
            _confirming = null;
        }

        _floor.Chosen = option?.Loot?.InstanceId;
        _hud.Show(option, _options.Count, _deals.Monster);
        _deals.Refresh();
        _hex.Refresh();
        _sack.QueueRedraw();
        _belt.Refresh();
    }

    private int IndexOfPicked()
    {
        for (var i = 0; i < _options.Count; i++)
        {
            if (_options[i].Key == _picked)
            {
                return i;
            }
        }

        return 0;
    }

    private void Finish(string? news)
    {
        _over = true;
        SaveRecording();
        var told = _run.Campaign.Unlocked.Where(goblin => !_run.Start.Unlocked.Contains(goblin)).Select(_data.Joins).ToList();
        if (news is not null)
        {
            told.Add(news);
        }

        Left?.Invoke(told.Count > 0 ? string.Join('\n', told) : null);
    }

    private static string Tell(RunResult result)
    {
        var loot = $"{Count(result.Kept.Count)}, +{result.CoinsGP} gold, +{result.HeatGained:0.#} Heat";
        var end = result.End switch
        {
            RunEnd.CAUGHT => $"Caught! Lost {Count(result.Lost.Count)}. Kept {loot}",
            RunEnd.FINISHED => $"All floors done! {loot}",
            _ => $"Home early. {loot}",
        };
        return $"{end}\n{Tell(result.Xp)}";
    }

    private static string Tell(EarnedXp xp)
    {
        var parts = new List<string> { $"{xp.Loot:N0} loot" };
        if (xp.Overload > 0)
        {
            parts.Add($"{xp.Overload:N0} overloaded");
        }

        if (xp.Unseen > 0)
        {
            parts.Add($"{xp.Unseen:N0} never hunted");
        }

        if (xp.DogTags > 0)
        {
            parts.Add($"{xp.DogTags:N0} dog-tags");
        }

        return $"+{xp.Total:N0} XP" + (parts.Count > 1 ? $" ({string.Join(", ", parts)})" : "");
    }

    private static string Count(int items) => items == 1 ? "1 item" : $"{items} items";

    private CenterContainer PauseMenu()
    {
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 10);
        list.AddChild(Look.Text("Paused", 24, Look.Amber));
        list.AddChild(Look.Button("Carry on", () => _pause.Visible = false));
        list.AddChild(Look.Button("Keys", () => _hud.ToggleHelp()));
        list.AddChild(Look.Button("Show all tips again", () =>
        {
            _data.Tips.StartOver();
            _pause.Visible = false;
        }));
        var leave = Look.Button("Save and leave", () => Finish(null));
        Look.Hint(leave, "Later you start at the entrance of this floor, or right here if someone is chasing you.");
        list.AddChild(leave);
        var middle = new CenterContainer();
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        middle.AddChild(Look.Box(list));
        return middle;
    }
}
