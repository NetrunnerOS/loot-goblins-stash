using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>
/// A run or a raid being played. It turns keys into actions for <see cref="HeadlessStage"/>, which holds all the
/// rules, and shows the result. Every action is recorded, so that it can be played again.
/// </summary>
public abstract partial class StageScreen : Node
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
    private readonly HeadlessStage _stage = null!;
    private readonly Reach _reach = null!;
    private readonly string _recording = "";
    private readonly Camera2D _camera = new();
    private FloorDrawing _floor = null!;
    private Hud _hud = null!;
    private SackPanel _sack = null!;
    private HexPanel _hex = null!;
    private Belt _belt = null!;
    private Control _pause = null!;
    private TipBook _book = null!;
    private Control _screen = null!;

    /// <summary>The tip on the screen. Everything stands still while there is one.</summary>
    private TipWindow? _tip;
    private double _sinceTip = TipGapSeconds;
    private IReadOnlyList<Option> _options = [];
    private string? _picked;

    /// <summary>What the player wants to throw first, or null for the least valuable thing.</summary>
    private string? _junk;
    private double _waiting;
    private double _sinceRecorded;
    private bool _over;

    /// <summary>Keys pressed since the last step, so that a quick tap between two steps still counts.</summary>
    private readonly HashSet<Key> _tapped = [];

    protected StageScreen()
    {
    }

    /// <param name="zoom">How close the camera is at first. The mouse wheel changes it.</param>
    protected StageScreen(GameData data, HeadlessStage stage, Reach reach, float zoom)
    {
        _data = data;
        _stage = stage;
        _reach = reach;
        _camera.Zoom = new Vector2(zoom, zoom);
        var folder = Directory.CreateDirectory(Path.Combine(GameData.UserFolder, "replays"));
        _recording = Path.Combine(folder.FullName, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json");
    }

    /// <summary>It is over, or the player went to the menu. Tells what happened.</summary>
    public event Action<string?>? Left;

    protected GameData Data => _data;

    protected Hud Hud => _hud;

    protected FloorDrawing Drawing => _floor;

    /// <summary>Goblins that were unlocked since this began.</summary>
    protected virtual IEnumerable<GoblinVariantId> Joined => _stage.Campaign.Unlocked.Except(_stage.Start.Unlocked);

    /// <summary>True while time stands still until the player has chosen something. Only <see cref="PressMore"/> gets keys then.</summary>
    protected virtual bool Waits => false;

    /// <summary>What the middle of the screen shows.</summary>
    protected virtual Vector2 Watched => _floor.GoblinAt;

    /// <summary>Where the messages begin.</summary>
    protected virtual float MessagesTop => 64;

    /// <summary>True while the player holds a movement key.</summary>
    protected bool IsMoving => Held() is not { X: 0, Y: 0 };

    /// <summary>How many times faster than usual time goes by.</summary>
    protected virtual int Speed => 1;

    /// <summary>What the pause menu calls leaving, and what it means.</summary>
    protected virtual (string Name, string Hint) LeaveText =>
        ("Save and leave", "Later you start at the entrance of this floor, or right here if someone is chasing you.");

    public override void _Ready()
    {
        _floor = NewDrawing();
        AddChild(_floor);
        AddChild(_camera);
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Hud(_data, _stage) { MessagesTop = MessagesTop };
        _sack = new SackPanel(_data, _stage, Do, _hud.Say) { Visible = false };
        _hex = new HexPanel(_data, _stage, Cast) { Visible = false };
        _belt = new Belt(_data, _stage);
        _book = new TipBook(_data);
        _pause = PauseMenu();
        _pause.Visible = false;
        _screen = new Control { Theme = _data.Skin.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        _screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_screen);
        foreach (var part in new Control[] { new EdgeArrows(_data, _stage, _floor), _hud, _belt, _sack }.Concat(MorePanels()).Concat([_hex, _pause]))
        {
            _screen.AddChild(part);
        }

        Refresh();
        _camera.Position = Watched;
    }

    public override void _Process(double delta)
    {
        if (_over)
        {
            return;
        }

        if (!_pause.Visible && _tip is null && !Waits)
        {
            _waiting += Math.Min(delta, LongestFrame) * Speed;
            _sinceRecorded += delta;
            _sinceTip += delta;
            while (_waiting >= HeadlessStage.TickSeconds && !_over)
            {
                _waiting -= HeadlessStage.TickSeconds;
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

        _floor.Aim = !Waits && (_belt.CanThrow || _stage.Play.Supplies.Junk is not null) && !_sack.CoversMouse ? Aim() : null;
        _floor.VoiceAim = !Waits && _stage.Play.Goblin.CanThrowVoice && !_sack.CoversMouse ? Aim() : null;
        _floor.Show((float)(_waiting / HeadlessStage.TickSeconds), delta);
        _camera.Position = _camera.Position.Lerp(Watched, 1 - (float)Math.Exp(-CameraPull * delta));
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
        else if (Waits)
        {
            if (!_pause.Visible)
            {
                PressMore(key.PhysicalKeycode);
            }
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
            File.WriteAllText(_recording, _stage.ToReplay().ToJson());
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

    /// <summary>The picture of the floor that is being played.</summary>
    protected abstract FloorDrawing NewDrawing();

    /// <summary>Panels that only this kind of play has. They are shown in front of the sack.</summary>
    protected virtual IEnumerable<Control> MorePanels() => [];

    /// <summary>What fits what goes on right now, or null.</summary>
    protected abstract Tip? NextTip(TipBook book, Moment now);

    /// <summary>Who the B key would deal with, or null.</summary>
    protected virtual string? Dealer => null;

    /// <summary>Does what the E key offers. Loot is handled already.</summary>
    protected virtual void DoOption(Option option) => Do(option.Action!);

    /// <summary>Something else in the list for the E key is picked now, or the list has changed.</summary>
    protected virtual void Picked(Option? option)
    {
    }

    /// <summary>Everything changed that can change. Panels show it now.</summary>
    protected virtual void Refreshed()
    {
    }

    /// <summary>The goblin is on another floor now.</summary>
    protected virtual void Entered()
    {
    }

    /// <summary>Called when it has just ended.</summary>
    protected abstract void Over();

    /// <returns>True when there was a panel to close.</returns>
    protected virtual bool ClosePanels()
    {
        var open = _sack.Visible;
        _sack.Visible = false;
        return open;
    }

    /// <summary>Handles a key that not every kind of play has.</summary>
    protected virtual void PressMore(Key key)
    {
    }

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
            case Key.Space:
                Fight();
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
            case Key.T:
                ThrowJunk();
                break;
            case Key.V:
                ThrowVoice();
                break;
            case Key.M:
                if (!Do(new MendSack()))
                {
                    _hud.Say(_stage.Trip!.SackDurability >= _stage.Trip.Perks.NewSack
                        ? "The sack is whole."
                        : "You need a Sinew-and-Needle Kit.");
                }

                break;
            case Key.F1:
                _hud.ToggleHelp();
                break;
            default:
                PressMore(key);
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
        else
        {
            DoOption(option);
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
            if ((_stage.Play as FloorPlay)?.CanFrame(item.Instance.InstanceId) != true)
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
        else if (IsMoving)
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

        var (from, aim) = (_stage.Play.Goblin.Position, Aim());
        var lands = _stage.Play.Supplies.LandingSpot(aim);
        if (item.Def.Id == SupplyIds.LockAcid && _stage.Play.Supplies.OozeAt(aim) is null)
        {
            _hud.Say("No Ooze there.");
        }
        else if (Do(new Use(item.Instance.InstanceId, aim.X, aim.Y)))
        {
            _floor.Burst(item.Def.Id, from, aim, lands);
        }
    }

    /// <summary>Throws something from the sack at the mouse. With the sack open, it chooses what goes first instead.</summary>
    private void ThrowJunk()
    {
        var supplies = _stage.Play.Supplies;
        if (!_stage.Trip!.Perks.Has(TrickId.JUNK_THROWER))
        {
            _hud.Say("This goblin doesn't throw its loot.");
            return;
        }

        if (_sack.Pointed is { } pointed)
        {
            var fits = supplies.IsJunk(pointed);
            _junk = fits ? pointed.Instance.InstanceId : _junk;
            _hud.Say(fits ? $"{pointed.Def.Name} goes first." : $"You can't throw {pointed.Def.Name}.");
            return;
        }

        var junk = _stage.Trip.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == _junk && supplies.IsJunk(item)) ?? supplies.Junk;
        if (junk is null)
        {
            _hud.Say("Nothing to throw.");
        }
        else if (_sack.CoversMouse)
        {
            _hud.Say("Point at the floor to throw.");
        }
        else
        {
            var (from, aim) = (_stage.Play.Goblin.Position, Aim());
            var hit = supplies.HeroInTheWay(aim);
            var lands = hit?.Position ?? supplies.LandingSpot(aim);
            if (Do(new ThrowJunk(junk.Instance.InstanceId, aim.X, aim.Y)))
            {
                _floor.Throw(junk.Def.Id, from, lands);
                _hud.Say(hit is null ? $"There goes the {junk.Def.Name}."
                    : hit.Def.CanBeKnockedOver ? $"The {hit.Def.DisplayName} goes down!"
                    : $"The {hit.Def.DisplayName} doesn't even blink.");
            }
        }
    }

    private void ThrowVoice()
    {
        var goblin = _stage.Play.Goblin;
        if (!_stage.Trip!.Perks.Has(TrickId.LOUD_MOUTH))
        {
            _hud.Say("This goblin can't throw its voice.");
        }
        else if (_sack.CoversMouse)
        {
            _hud.Say("Point at the floor.");
        }
        else if (!goblin.CanThrowVoice)
        {
            _hud.Say($"Not yet. {Math.Ceiling(goblin.VoiceSeconds)} s.");
        }
        else
        {
            var (from, aim) = (goblin.Position, Aim());
            var voice = goblin.VoiceSpot(aim);
            if (Do(new ThrowVoice(aim.X, aim.Y)))
            {
                _floor.Burst(FloorDrawing.Voice, from, aim, voice);
                _hud.Say("\"Over here, tin heads!\"");
            }
        }
    }

    /// <summary>Marks the floor with chalk, or slams the hammer.</summary>
    private void UseHere(SackItem item)
    {
        var goblin = _stage.Play.Goblin;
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
        var from = _stage.Play.Goblin.Position;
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
            _hud.Say(_stage.Play.Supplies.CanHex(kind) ? "Not yet." : "Nobody to hex.");
        }
    }

    /// <summary>The spot on the floor under the mouse, to the centimetre.</summary>
    private WorldPoint Aim()
    {
        var spot = Look.FromScreen(_floor.GetGlobalMousePosition());
        return new WorldPoint(Math.Round(spot.X, 2), Math.Round(spot.Y, 2));
    }

    /// <summary>The Hobgoblin knocks out or parries. The others have a shiv.</summary>
    private void Fight()
    {
        if (_stage.Goblin != GoblinVariantId.HOBGOBLIN)
        {
            if (Do(new Stab()))
            {
                _hud.Say("You stab a hero.");
            }

            return;
        }

        var (result, hero) = _stage.Play.Moves.Check();
        Do(new Strike());
        var name = hero?.Def.DisplayName;
        var words = result switch
        {
            StrikeResult.KNOCK_OUT => $"The {name} is out cold.",
            StrikeResult.TOO_SOON => "Not yet.",
            StrikeResult.TOO_TIRED => "Out of breath.",
            StrikeResult.NEEDS_SHIELD => "Only a shield stops bolts.",
            StrikeResult.NEEDS_CUDGEL => $"Only the Sap-Cudgel fells a {name}.",
            StrikeResult.ONLY_ONCE => $"The {name} won't fall for that twice.",
            _ => null,
        };
        if (words is not null)
        {
            _hud.Say(words);
        }
    }

    private void SnuffLight()
    {
        var play = _stage.Play;
        if (!_stage.Trip!.Perks.Has(PerkIds.SnuffDart))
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
        var goblin = _stage.Play.Goblin;
        if (!_stage.Trip!.Perks.Has(PerkIds.PlayPossum))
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

    private void Escape()
    {
        if (!_pause.Visible && _hex.Visible)
        {
            _hex.Visible = false;
            return;
        }

        if (!_pause.Visible && ClosePanels())
        {
            return;
        }

        _pause.Visible = !_pause.Visible;
    }

    /// <summary>The only way anything changes in what is played.</summary>
    protected bool Do(PlayerAction action)
    {
        if (_over)
        {
            return false;
        }

        try
        {
            var floor = _stage.Floor;
            var before = _hud.Before();
            var done = _stage.Do(action);
            if (_stage.IsOver)
            {
                Over();
                return done;
            }

            var entered = floor != _stage.Floor;
            if (entered)
            {
                _picked = null;
                _hex.Visible = false;
                _hud.Enter();
                Entered();
            }
            else
            {
                _hud.After(before);
            }

            _floor.AfterStep();
            if (entered)
            {
                _camera.Position = Watched;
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

        var now = new Moment(_stage, _floor.Sight, _sack.Visible, Calm: false, _belt.KeyOf);
        now = now with { Calm = _sinceTip >= TipGapSeconds && _stage.Play.Goblin.Task is null && !now.IsHunted };
        if (NextTip(_book, now) is not { } tip)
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

    /// <summary>Brings everything on screen up to date.</summary>
    protected void Refresh()
    {
        _options = _reach.Options();
        var index = IndexOfPicked();
        var option = _options.Count == 0 ? null : _options[index];
        _picked = option is not null && option.Key == _picked ? _picked : null;
        Picked(option);
        _floor.Chosen = option?.Loot?.InstanceId;
        _hud.Show(option, _options.Count, Dealer);
        _hex.Refresh();
        _sack.QueueRedraw();
        _belt.Refresh();
        Refreshed();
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

    /// <summary>Shows something in front of everything else.</summary>
    protected void ShowOnTop(Control panel) => _screen.AddChild(panel);

    /// <summary>Stops playing and goes home.</summary>
    protected void Finish(string? news)
    {
        Stop();
        TrickId[] earned = [.. _stage.Campaign.Earned.Except(_stage.Start.Feats.Where(feat => feat.Earned).Select(feat => feat.Trick))];
        string[] told =
        [
            .. Joined.Select(_data.Joins),
            .. earned.Length > 0 ? [new TrickText(_data.Catalog, _data.Tuning).Earned(earned)] : Array.Empty<string>(),
            .. news is null ? Array.Empty<string>() : [news],
        ];
        Left?.Invoke(told.Length > 0 ? string.Join('\n', told) : null);
    }

    /// <summary>Stops playing. The last picture stays.</summary>
    protected void Stop()
    {
        if (!_over)
        {
            _over = true;
            SaveRecording();
        }
    }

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
        var leave = Look.Button(LeaveText.Name, () => Finish(null));
        Look.Hint(leave, LeaveText.Hint);
        list.AddChild(leave);
        var middle = new CenterContainer();
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        middle.AddChild(Look.Box(list));
        return middle;
    }
}
