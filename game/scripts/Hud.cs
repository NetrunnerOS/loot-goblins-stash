using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>Health, stamina, load, sack wear, perks, the floor timer, messages and what the E key does.</summary>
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
        ("W A S D or arrows", "move"),
        ("Hold Shift", "sprint, which uses stamina"),
        ("Hold Ctrl", "crouch: slow, quiet and hard to see"),
        ("E", "pick up, open, call the dumbwaiter, leave"),
        ("Q", "choose something else in reach"),
        ("1 to 5", "use an item: eat, drink, or throw it at the mouse"),
        ("Tab", "sack: drag to move, R turns, drag out to drop"),
        ("R", "flip a cursed hourglass"),
        ("Space", "stab"),
        ("M", "mend the sack"),
        ("B", "bribe a monster, or trade with Barnaby"),
    ];

    /// <summary>Only listed for a goblin that has the perk.</summary>
    private static readonly (int Perk, string Key, string Does)[] PerkKeys =
    [
        (PerkIds.VelvetFingers, "E", "steal from a hero who rests or fights"),
        (PerkIds.SnuffDart, "F", "put out the Mage's light"),
        (PerkIds.PlayPossum, "X", "play dead"),
        (PerkIds.VolatileRecycling, "C", "crush something shattered into dust, also with the sack closed"),
    ];

    private static readonly (string Key, string Does)[] LastKeys =
    [
        ("Mouse wheel", "zoom"),
        ("Esc", "pause"),
        ("F1", "show or hide this list"),
    ];

    /// <summary>Stays hidden for the next runs once the player has closed it.</summary>
    private static bool _showHelp = true;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly int _maxHp;
    private readonly double _overtime;
    private readonly double _known;
    private readonly double _maxStamina;
    private readonly SeamTearRules _tears = null!;
    private readonly Label _status = Look.Text();
    private readonly Label _perks = Look.Text();
    private readonly Label _timer = Look.Text(size: 26);
    private readonly Label _prompt = Look.Text(size: 18);
    private readonly Label _messages = Look.Text(size: 16);
    private readonly List<(string Text, double Until)> _said = [];
    private Control _help = null!;
    private Rect2 _plate;
    private double _now;
    private double _untilLie = SoonestLieSeconds;

    public Hud()
    {
    }

    public Hud(GameData data, HeadlessRun run)
    {
        _data = data;
        _run = run;
        _maxHp = data.Catalog.GoblinVariants[run.Goblin].HpMax;
        _overtime = data.Tuning.Value("floor.overtimeSeconds");
        _known = data.Tuning.Value("floor.knownSeconds");
        _maxStamina = data.Tuning.Value("stamina.max");
        _tears = new SeamTearRules(data.Tuning);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Pin(_status, LayoutPreset.TopLeft, new Vector2(20, 88), new Vector2(420, 120));
        Pin(_timer, LayoutPreset.CenterTop, new Vector2(-300, 14), new Vector2(600, 40));
        _timer.HorizontalAlignment = HorizontalAlignment.Center;
        Pin(_messages, LayoutPreset.CenterTop, new Vector2(-300, 64), new Vector2(600, 130));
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

        var keys = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        keys.AddThemeConstantOverride("h_separation", 24);
        var perks = _run.Campaign.Run!.Perks;
        foreach (var (key, does) in Keys
            .Concat(PerkKeys.Where(perk => perks.Has(perk.Perk)).Select(perk => (perk.Key, perk.Does)))
            .Concat(LastKeys))
        {
            keys.AddChild(Look.Text(key, 14, Look.Amber));
            keys.AddChild(Look.Text(does, 14));
        }

        _help = Look.Box(keys, slim: true);
        _help.Visible = _showHelp;
        _help.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_help);
        _help.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterLeft, LayoutPresetMode.Minsize, 20);
        _help.GrowVertical = GrowDirection.Both;
    }

    public override void _Process(double delta)
    {
        _now += delta;
        _said.RemoveAll(message => message.Until < _now);
        _messages.Text = string.Join('\n', _said.Select(message => message.Text));
    }

    public override void _Draw()
    {
        var goblin = _run.Play.Goblin;
        var run = _run.Campaign.Run;
        if (run is null)
        {
            return;
        }

        DrawStyleBox(_data.Skin.Frame("ui.panel.slim"), _plate);

        var poisoned = run.PoisonSeconds > 0;
        Bar(
            0,
            "Health",
            (double)run.Hp / _maxHp,
            poisoned ? "ui.bar.poison" : "ui.bar.health",
            $"{run.Hp}" + (poisoned ? $"   poisoned, {Math.Ceiling(run.PoisonSeconds)} s" : ""));
        Bar(1, "Stamina", goblin.Stamina.Value / _maxStamina, goblin.Stamina.WornOut ? "ui.bar.breathless" : "ui.bar.stamina",
            !goblin.Load.CanSprint ? "too loaded to sprint" : goblin.Stamina.WornOut ? "out of breath" : "Shift: sprint");
        Bar(2, "Sack", run.SackDurability / run.Perks.NewSack, "ui.bar.sack", $"{run.SackDurability:0%}");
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
        var run = _run.Campaign.Run!;
        var goblin = _run.Play.Goblin;
        return new Snapshot(
            run.Floor, run.Hp, run.Spotted, run.PassageOpen, goblin.PassageSpotted, goblin.DumbwaiterHere, goblin.DumbwaiterCalled,
            goblin.LastTear, goblin.Task, run.Sack.Items.Count, _run.Play.Squads.Count, _run.Play.Known, _run.Play.Curses, _run.Play.Seconds,
            run.PoisonSeconds, goblin.ChargeSeconds, goblin.FrenzySeconds, _run.Play.Tricks.Stolen, _run.Play.Tricks.Dust.Count, run.Food,
            _run.Play.Supplies.Hazards.Count(hazard => hazard.Kind == HazardKind.WIRE));
    }

    public void After(Snapshot before)
    {
        var after = Before();
        if (after.Floor != before.Floor)
        {
            _said.Clear();
            Say($"Floor {after.Floor}. There is no way back up.");
            return;
        }

        Tell(before.Poison == 0 && after.Poison > 0, "Vespera's bite poisons you! Antivenom Moss cures it.");
        Tell(before.Poison > 0 && after.Poison == 0, "The poison is gone.");
        var curses = ReferenceEquals(after.Curses, before.Curses) ? [] : after.Curses;
        var hurt = before.Hp - after.Hp - curses.Where(curse => curse.What == CurseHappening.DAMAGE).Sum(curse => curse.Amount);

        // Poison hurts every second, which the health bar shows.
        hurt -= Math.Max(0, Math.Ceiling(before.Poison) - Math.Ceiling(after.Poison)) * _data.Tuning.Value("monsters.poison.damagePerSecond");

        // What a draught healed in the same moment.
        hurt += Math.Clamp(Math.Ceiling(before.Food.HealthLeft) - Math.Ceiling(after.Food.HealthLeft), 0, _maxHp - before.Hp);
        Tell(hurt > 0, $"Ouch! {hurt:0} damage.");
        TellFood(before.Food, after.Food);
        Tell(before.Food.HealthLeft == 0 && after.Food.HealthLeft == 0 && after.Hp > before.Hp, $"+{after.Hp - before.Hp} health.");
        Tell(after.Wires < before.Wires, "Someone trips over your wire!");
        foreach (var curse in curses)
        {
            var name = _data.Def(curse.Item).Name;
            Say(curse.What switch
            {
                CurseHappening.NOISE => $"The {name} makes a noise! Heard {curse.Amount:0} m away.",
                CurseHappening.DAMAGE => $"The {name} takes {curse.Amount:0} health.",
                _ => $"The {name} eats {curse.Amount:0} gold.",
            });
        }

        // Curses run slower for some goblins, the made up ones too.
        Lie((after.Seconds - before.Seconds) * _run.Campaign.Run!.Perks.CursePace);

        Tell(!before.Spotted && after.Spotted, "Spotted! They are after you.");
        Tell(!before.PassageSpotted && after.PassageSpotted, "You notice a hidden passage.");
        Tell(!before.PassageOpen && after.PassageOpen, "The passage is open.");
        Tell(!before.Called && after.Called, "The bell rings. The dumbwaiter is on its way.");
        Tell(!before.Here && after.Here, "The dumbwaiter has arrived.");
        Tell(after.Charge > before.Charge, "You run a hero over!");
        Tell(after.Frenzy > before.Frenzy, "A hero falls! You smell blood: sprint without a sound and strip bodies faster.");
        Tell(after.Dust > before.Dust, "Dust covers the floor. Heroes who cross it slow down.");
        if (after.Stolen is { } stolen && stolen != before.Stolen)
        {
            Say(_run.Campaign.Run.Sack.Items.Any(item => item.Instance.InstanceId == stolen.InstanceId)
                ? $"You steal {_data.Name(stolen)}."
                : $"You steal {_data.Name(stolen)}, but it doesn't fit. It lies at your feet.");
        }

        Tell(after.Squads > before.Squads, "Overtime! A second squad is searching every room.");
        Tell(!before.Known && after.Known, "They know where you are now. Get out!");
        if (after.Tear is { } tear && tear != before.Tear)
        {
            Say(tear.Spilled.Count == 0
                ? "The sack tears with a crash!"
                : $"The sack tears! It spills {string.Join(" and ", tear.Spilled.Select(_data.Name))}.");
        }

        if (before.Task == GoblinTask.PICK_UP && after.Task is null && after.Items == before.Items &&
            _run.Play.Goblin.LastPickUp is { } result and not SackResult.OK)
        {
            Say(SackPanel.Why(result));
        }
    }

    public void Show(Option? option, int options, string? dealer)
    {
        var run = _run.Campaign.Run!;
        var goblin = _run.Play.Goblin;
        var load = goblin.Load;
        var safe = _data.Catalog.GoblinVariants[_run.Goblin].SafeLoadKg;
        _status.Text = $"Load {run.Sack.CarriedKg:0.0} of {safe:0.#} kg safe: {load.Tier switch
        {
            LoadTier.NIMBLE => "nimble",
            LoadTier.STANDARD => "fine",
            LoadTier.HEAVY => "heavy, slower",
            LoadTier.SEAM_STRAIN => _tears.IsAtRisk(load.Ratio, run.Perks.TearThresholdL) ? "straining, the sack can tear" : "straining",
            _ => "pinned, barely moving",
        }}\n{goblin.Stance switch
        {
            _ when goblin.PlayingDead => "Playing dead",
            Stance.CROUCH => "Crouching",
            Stance.WALK => "Walking",
            Stance.SPRINT => "Sprinting",
            _ => goblin.Crouched ? "Crouched" : "Standing",
        }}, heard up to {goblin.Presence.NoiseRadiusM:0.#} m\nPurse {_run.Campaign.GoldGP} gold, Barnaby's credit {_run.Campaign.BarnabyCredit}";

        _perks.Text = string.Join('\n', FoodLines().Concat(PerkLines()));
        var seconds = _run.Play.Seconds;
        _timer.Text = $"Floor {run.Floor}   " + (seconds < _overtime
            ? Clock(_overtime - seconds)
            : seconds < _known ? $"OVERTIME\nfound in {Clock(_known - seconds)}" : "\nTHEY KNOW WHERE YOU ARE");
        _timer.AddThemeColorOverride("font_color", seconds < _overtime ? Look.Ivory : Look.Amber);
        FitPlate();

        var lines = new List<string>();
        var flip = run.Sack.Items.Select(item => CurseRules.SecondsToFlip(item.Def, item.Instance, run.Perks.CursePace)).Min();
        if (flip < FlipSoonSeconds)
        {
            lines.Add($"R: flip the hourglass, {Math.Ceiling(flip.Value):0} s left!");
        }

        if (goblin.Task is not null)
        {
            lines.Add("Stand still...");
        }
        else if (option is not null)
        {
            lines.Add($"E: {option.Text}" + (options > 1 ? $"     Q: something else ({options} in reach)" : ""));
        }

        if (goblin.DartSeconds == 0 && _run.Play.Tricks.LightTarget is { } lit)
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

    private void TellFood(FoodEffects before, FoodEffects after)
    {
        Tell(after.HealthLeft > before.HealthLeft, "Your wounds start to close.");
        Tell(after.StaminaLeft > before.StaminaLeft, "Your breath comes back.");
        Tell(after.HasteSeconds > before.HasteSeconds, "Your feet are flying!");
        Tell(after.ShroomSeconds > before.ShroomSeconds, "Your hands are itching to grab things.");
        Tell(after.ShadowSeconds > before.ShadowSeconds, "You melt into the dark. Stay out of the Mage's light.");
        Tell(before.ShadowSeconds > 0 && after.ShadowSeconds == 0, "Heroes can see you again.");
    }

    /// <summary>What the goblin ate, drank or smells.</summary>
    private IEnumerable<string> FoodLines()
    {
        var food = _run.Campaign.Run!.Food;
        foreach (var (name, left, unit) in new[]
        {
            ("Healing", food.HealthLeft, "health to come"),
            ("Tonic", food.StaminaLeft, "stamina to come"),
            ("Haste", food.HasteSeconds, "s"),
            ("Quick hands", food.ShroomSeconds, "s"),
            ("Hidden in shadow", food.ShadowSeconds, "s"),
        })
        {
            if (left > 0)
            {
                yield return $"{name}: {Math.Ceiling(left)} {unit}";
            }
        }

        if (_run.Play.Goblin.InStench)
        {
            yield return "It stinks! You can't catch your breath";
        }
    }

    /// <summary>What the goblin's perks are ready for.</summary>
    private IEnumerable<string> PerkLines()
    {
        var goblin = _run.Play.Goblin;
        var perks = _run.Campaign.Run!.Perks;
        if (goblin.FrenzySeconds > 0)
        {
            yield return $"Blood in the water: {Math.Ceiling(goblin.FrenzySeconds)} s";
        }

        foreach (var (perk, name, wait) in new[]
        {
            (PerkIds.SnuffDart, "F  Put out a light", goblin.DartSeconds),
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
        if (!CurseRules.Carried<AudioParanoiaCurseEffect>(_run.Campaign.Run!.Sack).Any())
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
        int Wires);
}
