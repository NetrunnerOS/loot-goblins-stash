using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;

namespace LGS.Game;

/// <summary>Health, stamina, sack wear, load, perks, the floor timer, messages and what the E key does.</summary>
public partial class Hud : Control
{
    private const double MessageSeconds = 6;
    private const int MostMessages = 5;
    private const float BarWidth = 220;
    private const float PlateTop = 8;
    private const float PlatePad = 24;
    private const double SoonestLieSeconds = 25;
    private const double LatestLieSeconds = 60;
    private const double FlipSoonSeconds = 15;

    /// <summary>What the Hexed Mirror makes up. Only the player is fooled, nothing in the run changes.</summary>
    private static readonly string[] Lies =
    [
        "Spotted! They are after you.",
        "You hear armour clanking right behind you.",
        "The sack tears with a crash!",
        "Something growls in the dark.",
    ];

    private static readonly (string Key, string Does)[] Keys =
    [
        ("W A S D", "move"),
        ("Shift", "sprint"),
        ("Ctrl", "sneak"),
        ("E", "use, pick up"),
        ("Q", "next thing in reach"),
        ("1 to 5", "use an item"),
        ("Tab", "sack"),
        ("B", "bribe or trade"),
        ("M", "mend the sack"),
        ("R", "turn an item, flip the hourglass"),
    ];

    private static readonly (string Key, string Does) Shiv = ("Space", "stab");
    private static readonly (string Key, string Does) Brawl = ("Space", "knock out, or parry");

    /// <summary>Only listed for a goblin that has the perk.</summary>
    private static readonly (int Perk, string Key, string Does)[] PerkKeys =
    [
        (PerkIds.VelvetFingers, "E", "steal from a hero"),
        (PerkIds.SnuffDart, "F", "put out the Mage's light"),
        (PerkIds.PlayPossum, "X", "play dead"),
        (PerkIds.VolatileRecycling, "C", "crush something shattered"),
    ];

    private static readonly (TrickId Trick, string Key, string Does)[] TrickKeys =
    [
        (TrickId.JUNK_THROWER, "T", "throw loot at a hero"),
        (TrickId.LOUD_MOUTH, "V", "throw your voice"),
    ];

    private static readonly (string Key, string Does)[] LastKeys =
    [
        ("Wheel", "zoom"),
        ("Esc", "pause"),
        ("F1", "this list"),
    ];

    /// <summary>Stays as it is for the next runs.</summary>
    private static bool _showHelp;

    private readonly GameData _data = null!;
    private readonly HeadlessStage _stage = null!;
    private readonly double _known;
    private readonly double _maxStamina;
    private readonly SeamTearRules _tears = null!;
    private readonly Label _status = Look.Text();
    private readonly Label _perks = Look.Text();
    private readonly Label _timer = Look.Text(size: 26);
    private readonly Label _prompt = Look.Text(size: 18);
    private readonly Label _messages = Look.Text(size: 16);
    private readonly List<(string Text, double Until)> _said = [];
    private readonly TrickText _trickText = null!;
    private readonly WayText _wayText = null!;
    private readonly HBoxContainer _tricks = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly GridContainer _keys = new() { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>What the pictures of tricks and the list of keys were made for.</summary>
    private (GoblinPerks Perks, Way Way)? _shown;
    private Control _help = null!;
    private Rect2 _plate;
    private double _now;
    private double _untilLie = SoonestLieSeconds;

    public Hud()
    {
    }

    public Hud(GameData data, HeadlessStage stage)
    {
        _data = data;
        _stage = stage;
        _trickText = new TrickText(data.Catalog, data.Tuning);
        _wayText = new WayText(data.Tuning);
        _known = data.Tuning.Value("floor.knownSeconds");
        _maxStamina = data.Tuning.Value("stamina.max");
        _tears = new SeamTearRules(data.Tuning);
    }

    /// <summary>Where the messages begin. Raids keep them below their own panel.</summary>
    public float MessagesTop { get; init; } = 64;

    /// <summary>Null in a raid, which has no clock, no curses and no monsters.</summary>
    private FloorPlay? Dungeon => _stage.Play as FloorPlay;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Pin(_status, LayoutPreset.TopLeft, new Vector2(20, 112), new Vector2(420, 30));
        Pin(_timer, LayoutPreset.CenterTop, new Vector2(-300, 14), new Vector2(600, 40));
        _timer.HorizontalAlignment = HorizontalAlignment.Center;
        Pin(_messages, LayoutPreset.CenterTop, new Vector2(-300, MessagesTop), new Vector2(600, 130));
        _messages.HorizontalAlignment = HorizontalAlignment.Center;
        Pin(_perks, LayoutPreset.BottomLeft, new Vector2(20, -230), new Vector2(420, 210));
        _perks.VerticalAlignment = VerticalAlignment.Bottom;
        Pin(_prompt, LayoutPreset.CenterBottom, new Vector2(-400, -168), new Vector2(800, 80));
        _prompt.VerticalAlignment = VerticalAlignment.Bottom;
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var label in new[] { _status, _perks, _timer, _messages, _prompt })
        {
            label.AddThemeConstantOverride("outline_size", 6);
            label.AddThemeColorOverride("font_outline_color", Look.Ink);
        }

        AddChild(_tricks);
        _tricks.Position = new Vector2(20, 142);
        _tricks.AddThemeConstantOverride("separation", 6);
        _keys.AddThemeConstantOverride("h_separation", 24);
        ShowPerks();
        _help = Look.Box(_keys, slim: true);
        _help.Visible = _showHelp;
        _help.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_help);
        _help.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterLeft, LayoutPresetMode.Minsize, 20);
        _help.GrowVertical = GrowDirection.Both;
    }

    /// <summary>
    /// The list of keys, and pictures of the tricks and of what is odd about the floor. They change when the goblin picks a
    /// trick or a way.
    /// </summary>
    private void ShowPerks()
    {
        var (perks, way) = (_stage.Trip!.Perks, _stage.Trip.Way);
        if ((perks, way) == _shown)
        {
            return;
        }

        _shown = (perks, way);
        Look.Clear(_keys);
        foreach (var (key, does) in Keys.Where(key => key.Key != "B" || Dungeon is not null)
            .Append(_stage.Goblin == GoblinVariantId.HOBGOBLIN ? Brawl : Shiv)
            .Concat(PerkKeys.Where(perk => perks.Has(perk.Perk)).Select(perk => (perk.Key, perk.Does)))
            .Concat(TrickKeys.Where(trick => perks.Has(trick.Trick)).Select(trick => (trick.Key, trick.Does)))
            .Concat(LastKeys))
        {
            _keys.AddChild(Look.Text(key, 14, Look.Amber));
            _keys.AddChild(Look.Text(does, 14));
        }

        Look.Clear(_tricks);
        foreach (var trick in perks.Tricks)
        {
            Add(TrickText.PictureOf(trick, small: true), $"{_trickText.Name(trick)}. {_trickText.Of(trick)}");
        }

        if (Dungeon is null || way == Way.Usual)
        {
            return;
        }

        _tricks.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
        Add(WayText.HeadsOf(way.Squad).First(), $"{WayText.Name(way.Squad)}. {_wayText.Of(way.Squad)}");
        if (way.Mood != MoodId.CALM)
        {
            Add(WayText.PictureOf(way.Mood), $"{WayText.Name(way.Mood)}. {_wayText.Of(way.Mood)}");
        }

        if (way.Prize is { } prize)
        {
            Add(WayText.PictureOf(prize), $"{WayText.Name(prize)}. {_wayText.PrizeOf(way)}");
        }

        void Add(string key, string hint)
        {
            var picture = Look.Picture(_data, key, 32);
            picture.MouseFilter = MouseFilterEnum.Stop;
            Look.Hint(picture, hint);
            _tricks.AddChild(picture);
        }
    }

    public override void _Process(double delta)
    {
        _now += delta;
        _said.RemoveAll(message => message.Until < _now);
        _messages.Text = string.Join('\n', _said.Select(message => message.Text));
    }

    public override void _Draw()
    {
        var goblin = _stage.Play.Goblin;
        var run = _stage.Trip;
        if (run is null)
        {
            return;
        }

        if (Dungeon is not null)
        {
            DrawStyleBox(_data.Skin.Frame("ui.panel.slim"), _plate);
        }

        var poisoned = run.PoisonSeconds > 0;
        Bar(
            0,
            "Health",
            (double)run.Hp / run.Perks.HpMax,
            poisoned ? "ui.bar.poison" : "ui.bar.health",
            $"{run.Hp}" + (poisoned ? $"   poison {Math.Ceiling(run.PoisonSeconds)} s" : ""));
        Bar(1, "Stamina", goblin.Stamina.Value / _maxStamina, goblin.Stamina.WornOut ? "ui.bar.breathless" : "ui.bar.stamina",
            !goblin.Load.CanSprint ? "too heavy to sprint" : goblin.Stamina.WornOut ? "out of breath" : "");
        Bar(2, "Sack", run.SackDurability / run.Perks.NewSack, "ui.bar.sack", $"{run.SackDurability:0%}");

        // Full at the safe load. Its colour tells how far above that the goblin is.
        var load = goblin.LoadRatio;
        Bar(3, "Load", load, _tears.IsAtRisk(goblin.Load.Ratio, run.Perks.TearThresholdL) ? "ui.bar.load-tearing" : load > 1 ? "ui.bar.load-heavy" : "ui.bar.load",
            $"{run.Sack.CarriedKg:0.0} / {run.Perks.SafeLoadKg:0.#} kg");
    }

    public void ToggleHelp()
    {
        _showHelp = !_showHelp;
        _help.Visible = _showHelp;
    }

    public void Say(string text)
    {
        _said.RemoveAll(message => message.Text == text);
        _said.Add((text, _now + MessageSeconds));
        if (_said.Count > MostMessages)
        {
            _said.RemoveAt(0);
        }
    }

    /// <summary>What to compare with after an action, so that changes can be told.</summary>
    public Snapshot Before()
    {
        var run = _stage.Trip!;
        var goblin = _stage.Play.Goblin;
        return new Snapshot(
            run.Floor, run.Hp, run.Spotted, run.PassageOpen, goblin.PassageSpotted, goblin.DumbwaiterHere, goblin.DumbwaiterCalled,
            goblin.LastTear, goblin.Task, run.Sack.Items.Count, _stage.Play.Squads.Count, Dungeon?.Known == true, Dungeon?.Curses ?? [], _stage.Play.Seconds,
            run.PoisonSeconds, goblin.ChargeSeconds, goblin.FrenzySeconds, _stage.Play.Tricks.Stolen, _stage.Play.Tricks.Dust.Count, run.Food,
            _stage.Play.Supplies.Hazards.Count(hazard => hazard.Kind == HazardKind.WIRE),
            _stage.Play.Monsters.Count(monster => monster.Prey is not null),
            _stage.Play.Monsters.Count(monster => monster.Mood == MonsterMood.ASLEEP),
            _stage.Campaign.Cogs,
            _stage.Campaign.TunnelsCrawled,
            [.. _stage.Campaign.Unlocked],
            _stage.Play.Moves.JustParried,
            run.Slipped,
            run.FloorNow?.Forgotten == true,
            _stage.Play.Monsters.Count(monster => monster.Mood == MonsterMood.ATTACKING),
            Dungeon?.OnTrail == true,
            [.. _stage.Campaign.Earned]);
    }

    /// <summary>The goblin is on another floor now.</summary>
    public void Enter()
    {
        _said.Clear();
        ShowPerks();
        var (floor, way) = (_stage.Trip!.Floor, _stage.Trip.Way);
        Say(way == Way.Usual ? $"Floor {floor}"
            : $"Floor {floor}: {WayText.Name(way.Squad)}" + (way.Mood == MoodId.CALM ? "" : $", {WayText.Name(way.Mood)}"));
    }

    public void After(Snapshot before)
    {
        var after = Before();
        if (after.Floor != before.Floor)
        {
            // It is still at the top of the stairs.
            return;
        }

        foreach (var trick in after.Earned.Except(before.Earned))
        {
            Say(_trickText.Earned(trick));
        }

        Tell(after.Cogs > before.Cogs, $"+{after.Cogs - before.Cogs} Cogs");
        Tell(before.Poison == 0 && after.Poison > 0, "Poisoned!");
        Tell(before.Poison > 0 && after.Poison == 0, "The poison is gone.");
        var curses = ReferenceEquals(after.Curses, before.Curses) ? [] : after.Curses;
        var hurt = before.Hp - after.Hp - curses.Where(curse => curse.What == CurseHappening.DAMAGE).Sum(curse => curse.Amount);

        // Poison hurts every second, which the health bar shows.
        hurt -= Math.Max(0, Math.Ceiling(before.Poison) - Math.Ceiling(after.Poison)) * _data.Tuning.Value("monsters.poison.damagePerSecond");

        // What a draught healed in the same moment.
        hurt += Math.Clamp(Math.Ceiling(before.Food.HealthLeft) - Math.Ceiling(after.Food.HealthLeft), 0, _stage.Trip!.Perks.HpMax - before.Hp);
        Tell(after.Slipped && !before.Slipped, "You slip away! Your best things fall out.");
        Tell(after.Forgotten && !before.Forgotten, "Nobody home. They forget you!");
        Tell(after.Attacking > before.Attacking + 1, "The dump rises! Every monster goes after the heroes.");
        Tell(hurt > 0, $"-{hurt:0} health");
        TellFood(before.Food, after.Food);
        Tell(before.Food.HealthLeft == 0 && after.Food.HealthLeft == 0 && after.Hp > before.Hp, $"+{after.Hp - before.Hp} health");
        Tell(after.Wires < before.Wires, "Someone trips over your wire.");
        Tell(after.Framed > before.Framed, "The Tax-Custodian is coming for them!");
        Tell(after.Asleep > before.Asleep, "The Ooze falls asleep.");
        foreach (var curse in curses)
        {
            var name = _data.Def(curse.Item).Name;
            Say(curse.What switch
            {
                CurseHappening.NOISE => $"{name}: a noise!",
                CurseHappening.DAMAGE => $"{name}: -{curse.Amount:0} health",
                _ => $"{name}: eats {curse.Amount:0} gold",
            });
        }

        // Curses run slower for some goblins, the made up ones too.
        Lie((after.Seconds - before.Seconds) * _stage.Trip!.Perks.CursePace);

        Tell(!before.Spotted && after.Spotted, "Spotted! They are after you.");
        Tell(!before.PassageSpotted && after.PassageSpotted, "You notice a hidden passage.");
        Tell(Dungeon is not null && !before.PassageOpen && after.PassageOpen, "The passage is open.");
        TellTunnels(before, after);
        Tell(!before.Called && after.Called, "The dumbwaiter is coming.");
        Tell(!before.Here && after.Here, "The dumbwaiter is here.");
        Tell(after.Charge > before.Charge, "You run a hero over!");
        Tell(after.Parried is not null && after.Parried != before.Parried, "Parried!");
        Tell(after.Frenzy > before.Frenzy, "A hero falls! You smell blood.");
        Tell(after.Dust > before.Dust, "Dust!");
        if (after.Stolen is { } stolen && stolen != before.Stolen)
        {
            Say(_stage.Trip.Sack.Items.Any(item => item.Instance.InstanceId == stolen.InstanceId)
                ? $"You steal {_data.Name(stolen)}."
                : $"You steal {_data.Name(stolen)}. No room: it lies at your feet.");
        }

        Tell(after.Squads > before.Squads, _stage.Play.Squads[^1].Searching
            ? $"Overtime! {(after.Squads > 2 ? "Another" : "A second")} squad is here."
            : "A second squad comes in behind you!");
        Tell(!before.OnTrail && after.OnTrail, "The Hound has your scent!");
        Tell(!before.Known && after.Known, "They know where you are!");
        if (after.Tear is { } tear && tear != before.Tear)
        {
            Say(tear.Spilled.Count == 0
                ? "The sack tears with a crash!"
                : $"The sack tears! You lose {string.Join(" and ", tear.Spilled.Select(_data.Name))}.");
        }

        if (before.Task == GoblinTask.PICK_UP && after.Task is null && after.Items == before.Items &&
            _stage.Play.Goblin.LastPickUp is { } result and not SackResult.OK)
        {
            Say(SackPanel.Why(result));
        }
    }

    public void Show(Option? option, int options, string? dealer)
    {
        var run = _stage.Trip!;
        var goblin = _stage.Play.Goblin;
        _status.Text = _stage.Campaign.Raid is { } raid
            ? $"{_stage.Campaign.GoldGP - raid.LockedGold} gold for traps"
            : $"{_stage.Campaign.GoldGP} gold";
        _perks.Text = string.Join('\n', FoodLines().Concat(PerkLines()));
        if (Dungeon is not null)
        {
            var (seconds, overtime) = (_stage.Play.Seconds, Dungeon.OvertimeAt);
            _timer.Text = $"Floor {run.Floor}   " + (seconds < overtime
                ? Clock(overtime - seconds)
                : seconds < _known ? $"OVERTIME\nfound in {Clock(_known - seconds)}" : "\nTHEY KNOW WHERE YOU ARE");
            _timer.AddThemeColorOverride("font_color", seconds < overtime ? Look.Ivory : Look.Amber);
            FitPlate();
        }

        var lines = new List<string>();
        var flip = Dungeon is null ? null
            : run.Sack.Items.Select(item => CurseRules.SecondsToFlip(item.Def, item.Instance, run.Perks.CursePace)).Min();
        if (flip < FlipSoonSeconds)
        {
            lines.Add($"R: flip the hourglass! {Math.Ceiling(flip.Value):0} s");
        }

        if (goblin.Task is not null)
        {
            lines.Add("Stand still...");
        }
        else if (option is not null)
        {
            lines.Add($"E: {option.Text}" + (options > 1 ? $"     Q: next of {options}" : ""));
        }

        if (_stage.Play.Moves.Check() is { Result: StrikeResult.KNOCK_OUT, Hero: { } easy })
        {
            lines.Add($"Space: knock out the {easy.Def.DisplayName}");
        }

        if (goblin.DartSeconds == 0 && _stage.Play.Tricks.LightTarget is { } lit)
        {
            lines.Add($"F: put out the {lit.Def.DisplayName}'s light");
        }

        if (dealer is not null)
        {
            lines.Add($"B: deal with {dealer}");
        }

        _prompt.Text = string.Join('\n', lines);
        QueueRedraw();
    }

    /// <summary>Makes the plate behind the timer fit its words, and keeps the messages below it.</summary>
    private void FitPlate()
    {
        // Every digit counts as a wide one, so that the plate does not tremble as the clock runs.
        var words = string.Concat(_timer.Text.Select(letter => char.IsDigit(letter) ? '0' : letter));
        var text = ThemeDB.FallbackFont.GetMultilineStringSize(words, fontSize: _timer.GetThemeFontSize("font_size"));
        var size = new Vector2(Mathf.Ceil(text.X) + (PlatePad * 2), _timer.GetMinimumSize().Y + 12);
        _plate = new Rect2(Mathf.Round((Size.X - size.X) / 2), PlateTop, size);
        _messages.OffsetTop = _plate.End.Y + 6;
    }

    /// <summary>Counts tunnels until they have unlocked someone.</summary>
    private void TellTunnels(Snapshot before, Snapshot after)
    {
        var campaign = _stage.Campaign;
        foreach (var goblin in after.Unlocked.Except(before.Unlocked))
        {
            Say(_data.Joins(goblin));
        }

        var counts = _data.Catalog.GoblinVariants.Values.Any(
            goblin => goblin.Unlock.Kind == GoblinUnlockKind.MILESTONE && !campaign.IsUnlocked(goblin.Id));
        Tell(counts && after.Tunnels > before.Tunnels, $"Tunnel {after.Tunnels} / {campaign.TunnelsToUnlock}");
    }

    private void TellFood(FoodEffects before, FoodEffects after)
    {
        Tell(after.HealthLeft > before.HealthLeft, "Your wounds start to close.");
        Tell(after.StaminaLeft > before.StaminaLeft, "Your breath comes back.");
        Tell(after.HasteSeconds > before.HasteSeconds, "Your feet are flying!");
        Tell(after.ShroomSeconds > before.ShroomSeconds, "Quick hands!");
        Tell(after.ShadowSeconds > before.ShadowSeconds, "You melt into the dark.");
        Tell(before.ShadowSeconds > 0 && after.ShadowSeconds == 0, "Heroes can see you again.");
    }

    /// <summary>What the goblin ate, drank or smells.</summary>
    private IEnumerable<string> FoodLines()
    {
        var food = _stage.Trip!.Food;
        foreach (var (name, left, unit) in new[]
        {
            ("Healing", food.HealthLeft, ""),
            ("Tonic", food.StaminaLeft, ""),
            ("Haste", food.HasteSeconds, " s"),
            ("Quick hands", food.ShroomSeconds, " s"),
            ("Unseen", food.ShadowSeconds, " s"),
        })
        {
            if (left > 0)
            {
                yield return $"{name} {Math.Ceiling(left)}{unit}";
            }
        }

        if (_stage.Play.Goblin.InStench)
        {
            yield return "Stench: no breath";
        }
    }

    /// <summary>What the goblin's perks are ready for.</summary>
    private IEnumerable<string> PerkLines()
    {
        if (_stage.Play.Supplies.Junk is { } junk)
        {
            yield return $"T  Throw {junk.Def.Name}" + (_stage.Play.Goblin.UseSeconds > 0 ? $": {Math.Ceiling(_stage.Play.Goblin.UseSeconds)} s" : "");
        }

        var goblin = _stage.Play.Goblin;
        var perks = _stage.Trip!.Perks;
        if (perks.Has(TrickId.LOUD_MOUTH))
        {
            yield return $"V  Throw your voice: {(goblin.CanThrowVoice ? "ready" : $"{Math.Ceiling(goblin.VoiceSeconds)} s")}";
        }

        if (goblin.FrenzySeconds > 0)
        {
            yield return $"Smelling blood {Math.Ceiling(goblin.FrenzySeconds)} s";
        }

        foreach (var (perk, name, wait) in new[]
        {
            (PerkIds.SnuffDart, "F  Put out light", goblin.DartSeconds),
            (PerkIds.PlayPossum, "X  Play dead", goblin.PossumSeconds),
            (PerkIds.ShoulderCharge, "Shoulder charge", goblin.ChargeSeconds),
        })
        {
            if (perks.Has(perk))
            {
                yield return $"{name}: {(wait > 0 ? $"{Math.Ceiling(wait)} s" : "ready")}";
            }
        }
    }

    private void Lie(double seconds)
    {
        if (!CurseRules.Carried<AudioParanoiaCurseEffect>(_stage.Trip!.Sack).Any())
        {
            return;
        }

        _untilLie -= seconds;
        if (_untilLie <= 0)
        {
            _untilLie = GD.RandRange(SoonestLieSeconds, LatestLieSeconds);
            Say(Lies[GD.RandRange(0, Lies.Length - 1)]);
        }
    }

    private void Tell(bool happened, string text)
    {
        if (happened)
        {
            Say(text);
        }
    }

    private static string Clock(double seconds)
    {
        var whole = (int)Math.Ceiling(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    private void Bar(int row, string name, double share, string fill, string value)
    {
        var frame = new Rect2(90, 14 + (row * 24), BarWidth, Skin.BarHeight);
        Words(new Vector2(20, frame.Position.Y + 16), name);
        _data.Skin.DrawBar(this, frame, fill, share);
        Words(new Vector2(frame.End.X + 8, frame.Position.Y + 16), value);
    }

    private void Words(Vector2 at, string words)
    {
        DrawStringOutline(ThemeDB.FallbackFont, at, words, fontSize: 15, size: 6, modulate: Look.Ink);
        DrawString(ThemeDB.FallbackFont, at, words, fontSize: 15, modulate: Look.Ivory);
    }

    private void Pin(Label label, LayoutPreset where, Vector2 offset, Vector2 size)
    {
        AddChild(label);
        label.SetAnchorsPreset(where);
        label.OffsetLeft = offset.X;
        label.OffsetTop = offset.Y;
        label.OffsetRight = offset.X + size.X;
        label.OffsetBottom = offset.Y + size.Y;
    }

    public sealed record Snapshot(
        int Floor,
        int Hp,
        bool Spotted,
        bool PassageOpen,
        bool PassageSpotted,
        bool Here,
        bool Called,
        SeamTear? Tear,
        GoblinTask? Task,
        int Items,
        int Squads,
        bool Known,
        IReadOnlyList<CurseEvent> Curses,
        double Seconds,
        double Poison,
        double Charge,
        double Frenzy,
        ItemInstance? Stolen,
        int Dust,
        FoodEffects Food,
        int Wires,
        int Framed,
        int Asleep,
        int Cogs,
        int Tunnels,
        IReadOnlyList<GoblinVariantId> Unlocked,
        Hero? Parried,
        bool Slipped,
        bool Forgotten,
        int Attacking,
        bool OnTrail,
        IReadOnlyList<TrickId> Earned);
}
