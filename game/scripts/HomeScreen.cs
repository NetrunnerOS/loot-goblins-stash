using Godot;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>Between runs: pick a goblin and a theme, pack for the trip, and sell from the stash.</summary>
public partial class HomeScreen : MarginContainer
{
    private static readonly TaxStatus Tax = new();

    private readonly GameData _data = null!;
    private readonly Campaign _campaign = null!;
    private readonly string? _news;
    private readonly TipBook _book = null!;
    private readonly PerkText _perkText = null!;
    private readonly TrickText _trickText = null!;
    private readonly HashSet<string> _packed = [];
    private GoblinVariantId _goblin = GoblinVariantId.SNEAK;
    private int _theme;
    private string? _message;
    private bool _showsPerks;
    private bool _showsBurrow;
    private bool _showsBook;
    private bool _asksToStartOver;

    public HomeScreen()
    {
    }

    public HomeScreen(GameData data, Campaign campaign, string? news)
    {
        _data = data;
        _campaign = campaign;
        _news = news;
        _book = new TipBook(data);
        _perkText = new PerkText(data.Catalog, data.Tuning);
        _trickText = new TrickText(data.Catalog, data.Tuning);
        _theme = campaign.DeepestTheme;
    }

    /// <summary>A run is ready to be played, or a raid goes on.</summary>
    public event Action? Entered;

    /// <summary>The player wants to prepare for a raid, for practice or, with null, for a real one.</summary>
    public event Action<GoblinVariantId, Practice?>? Preparing;

    /// <summary>The player wants a new game, and has confirmed it.</summary>
    public event Action? StartedOver;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = _data.Skin.Theme;
        foreach (var (side, margin) in new[] { ("left", 40), ("right", 40), ("top", 24), ("bottom", 24) })
        {
            AddThemeConstantOverride($"margin_{side}", margin);
        }

        Rebuild();
    }

    private bool IsHome => _campaign.Run is null && _campaign.Raid is null;

    /// <summary>Cogs mean nothing to a player who has never seen any.</summary>
    private bool KnowsCogs => _campaign.Cogs > 0 || _campaign.BurrowLevel > 0 || _campaign.Stash.Any(item => _campaign.CogsIn(item) > 0);

    private void Rebuild()
    {
        Look.Clear(this);
        if (_showsPerks)
        {
            AddChild(new PerkScreen(_data, _campaign, _goblin, ClosePerks));
            ShowTip();
            return;
        }

        if (_showsBurrow)
        {
            AddChild(new BurrowScreen(_data, _campaign, CloseBurrow));
            return;
        }

        if (_showsBook)
        {
            AddChild(new TrickBook(_data, _campaign, () =>
            {
                _showsBook = false;
                Rebuild();
            }));
            ShowTip();
            return;
        }

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 8);
        AddChild(page);
        page.AddChild(Title());
        page.AddChild(Look.Text(
            $"{_campaign.GoldGP:N0} gold     {_campaign.Xp:N0} XP     Heat {_campaign.Heat:0} / {_data.Tuning.Value("heat.max"):0}" +
            (KnowsCogs ? $"     {_campaign.Cogs:N0} Cogs" : "") +
            (_campaign.BarnabyCredit > 0 ? $"     {_campaign.BarnabyCredit:N0} credit with Barnaby" : "") + LedgerNote()));

        // Always as high as the news and at least two lines, so that buttons do not jump away from the mouse.
        var told = Look.Text(_message ?? _news ?? "", 16, Look.Gold);
        told.CustomMinimumSize = new Vector2(0, 23 * Math.Max(2, _news?.Split('\n').Length ?? 0));
        page.AddChild(told);

        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 24);
        page.AddChild(columns);
        columns.AddChild(Look.Box(IsHome ? NewRun() : CarryOn()));
        columns.AddChild(Stash());
        ShowTip();
    }

    private HBoxContainer Title()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var title = Look.Text("Loot Goblin's Stash", 34, Look.Amber);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(title);
        if (_asksToStartOver)
        {
            row.AddChild(Look.Text("Start from nothing? This game is kept in a file."));
            row.AddChild(Look.Button("Start over", () => StartedOver?.Invoke()));
        }

        var ask = Look.Button(_asksToStartOver ? "Cancel" : "New game", () =>
        {
            _asksToStartOver = !_asksToStartOver;
            Rebuild();
        });
        row.AddChild(ask);
        foreach (var button in row.GetChildren().OfType<Button>())
        {
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        }

        return row;
    }

    /// <summary>The next thing to explain here, if any.</summary>
    private void ShowTip()
    {
        if ((_showsPerks ? _book.AtPerks() : _showsBook ? _book.AtBook() : _book.AtHome(_campaign)) is { } tip)
        {
            AddChild(new TipWindow(_data, tip, low: false, ShowTip));
        }
    }

    private VBoxContainer CarryOn()
    {
        var box = Column(420);
        if (_campaign.Run is { } run)
        {
            box.AddChild(Look.Text($"{_data.Catalog.GoblinVariants[run.Goblin].DisplayName} is out on Floor {run.Floor}", 20));
            box.AddChild(Look.Text($"{run.Hp} health, {run.Sack.Items.Count} items"));
        }
        else
        {
            box.AddChild(Look.Text("Heroes are in your burrow!", 20, Look.Amber));
        }

        box.AddChild(Look.Button("Carry on", () => Entered?.Invoke()));
        return box;
    }

    private VBoxContainer NewRun()
    {
        var box = Column(420);
        box.AddChild(Look.Text("Goblin", 20));
        foreach (var goblin in _data.Catalog.GoblinVariants.Values.OrderBy(goblin => goblin.Id))
        {
            var open = _campaign.IsUnlocked(goblin.Id);
            var choice = Choice(
                $"{goblin.DisplayName}:  " + (open ? $"{goblin.HpMax} health,  carries {goblin.SafeLoadKg:0.#} kg" : ToEarn(goblin)),
                goblin.Id == _goblin,
                () =>
                {
                    _goblin = goblin.Id;
                    _packed.Clear();
                },
                open);
            Look.Hint(choice, open ? _perkText.Of(_data.Catalog.Perks[goblin.InnatePerkId]) : HowToEarn(goblin));
            box.AddChild(choice);
        }

        var perks = _campaign.EquippedOn(_goblin);
        var more = new HBoxContainer();
        more.AddThemeConstantOverride("separation", 8);
        box.AddChild(more);
        more.AddChild(Look.Button($"Perks: {perks.Count} / {PerkLoadoutValidator.MaxEquippedSlots}", () =>
        {
            _message = null;
            _showsPerks = true;
            Rebuild();
        }));
        more.AddChild(Look.Button($"Burrow: {_campaign.BurrowLevel} / {RaidRules.TopBurrowLevel}", () =>
        {
            _message = null;
            _showsBurrow = true;
            Rebuild();
        }));
        more.AddChild(Look.Button($"Trick Book: {TrickRules.All.Count(trick => _campaign.IsOpen(trick.Id))} / {TrickRules.All.Count}", () =>
        {
            _message = null;
            _showsBook = true;
            Rebuild();
        }));
        if (_campaign.RaidIsDue)
        {
            box.AddChild(Look.Text("Heroes at your door!", 20, Look.Amber));
            box.AddChild(Look.Text($"Level {_campaign.RaidLevel} raiders want their loot back."));
            box.AddChild(Look.Button("Defend", () => Preparing?.Invoke(_goblin, null)));
            box.AddChild(PracticeButton());
            return box;
        }

        box.AddChild(Look.Text("Where to", 20));
        foreach (var floor in _data.Catalog.Floors.Values.OrderBy(floor => floor.Index))
        {
            var open = floor.Index <= _campaign.DeepestTheme;
            var choice = Choice($"{floor.Name}:  Floors {floor.FirstFloor}-{floor.LastFloor}", floor.Index == _theme, () => _theme = floor.Index, open);
            if (!open)
            {
                Look.Hint(choice, "Locked. Finish the last floor of the place above it first.");
            }

            box.AddChild(choice);
        }

        box.AddChild(_campaign.Streak.Count > 0 ? StreakRow() : new Control { CustomMinimumSize = new Vector2(0, 8) });
        var go = new HBoxContainer();
        go.AddThemeConstantOverride("separation", 8);
        go.AddChild(Look.Button("Start the run", Start));
        go.AddChild(PracticeButton());
        box.AddChild(go);
        return box;
    }

    /// <summary>The tricks of the last trip, to choose the one that comes along.</summary>
    private HBoxContainer StreakRow()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var title = Look.Text("Hot streak", 20, Look.Gold);
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(title);
        foreach (var trick in _campaign.Streak)
        {
            var fits = _campaign.CanUse(_goblin, trick);
            var choice = Choice("", trick == _campaign.KeptTrick, () => _campaign.KeepTrick(trick));
            choice.CustomMinimumSize = new Vector2(40, 40);
            var picture = Look.Picture(_data, TrickText.PictureOf(trick, small: true), 32);
            picture.Modulate = fits ? Colors.White : new Color(1, 1, 1, 0.35f);
            choice.AddChild(picture);
            picture.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 4);
            Look.Hint(choice, $"{_trickText.Name(trick)}. {_trickText.Of(trick)}" +
                (fits ? "" : $" The {_data.Catalog.GoblinVariants[_goblin].DisplayName} can't use it now. It waits for a later trip."));
            row.AddChild(choice);
        }

        return row;
    }

    private Button PracticeButton()
    {
        var practice = Look.Button("Practice raid", () => Preparing?.Invoke(
            _goblin, new Practice(_campaign.RaidLevel, _campaign.BurrowLevel, RandomStream.FreshSeed(), null)));
        Look.Hint(practice, "Try to defend your stash. Nothing is lost or won.");
        return practice;
    }

    private string ToEarn(GoblinVariantDef goblin) => goblin.Unlock.Kind == GoblinUnlockKind.MILESTONE
        ? $"{_campaign.TunnelsCrawled} / {_campaign.TunnelsToUnlock} tunnels"
        : "survive a raid";

    private string HowToEarn(GoblinVariantDef goblin) => goblin.Unlock.Kind == GoblinUnlockKind.MILESTONE
        ? $"Locked. Crawl through {_campaign.TunnelsToUnlock} different tunnels from one end to the other, with any goblin. Getting caught does not undo it."
        : "Locked. Joins you after your first raid, won or lost.";

    private Control Stash()
    {
        var box = Column(620);
        box.AddChild(Look.Text($"Stash ({_campaign.Stash.Count})", 20));
        if (!IsHome)
        {
            return Look.Box(box);
        }

        var help = _campaign.ShelfHelp(_packed);
        if (_campaign.Stash.Count > 0)
        {
            var keepsCogs = _campaign.NextUpgrade is not null && _campaign.Stash.Any(item => _campaign.CogsIn(item) > 0);
            var unpacked = _campaign.Stash.Where(item => !_packed.Contains(item.InstanceId) && !help.ContainsKey(item.InstanceId) &&
                !(keepsCogs && _campaign.CogsIn(item) > 0)).ToArray();
            var sellAll = Look.Button(
                $"Sell all unpacked ({unpacked.Length})",
                () => Sell(unpacked.Select(item => item.InstanceId)),
                unpacked.Length > 0);
            if (help.Count > 0 || keepsCogs)
            {
                Look.Hint(sellAll, $"Keeps {string.Join(" and ", new[]
                {
                    help.Count > 0 ? "everything that helps you while it stays here" : "",
                    keepsCogs ? "clockwork" : "",
                }.Where(part => part != ""))}.");
            }

            box.AddChild(sellAll);
        }

        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(list);
        box.AddChild(scroll);
        foreach (var item in _campaign.Stash.OrderByDescending(_data.Worth))
        {
            var row = new HBoxContainer();
            var name = Look.Text($"{_data.Name(item)},  {_data.Worth(item)} gold");
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            if (help.TryGetValue(item.InstanceId, out var share))
            {
                row.AddChild(Look.Text($"+{share:0%} {(item.DefId == TreasureIds.DogTags ? "XP" : "gold")}", color: Look.Green));
            }

            if (_campaign.CogsIn(item) is > 0 and var cogs)
            {
                var breakDown = Look.Button($"Break down: {cogs} Cogs", () => BreakDown(item));
                Look.Hint(breakDown, "For good. Cogs build up your burrow.");
                row.AddChild(breakDown);
            }

            // There is another screen to pack for a raid.
            if (!_campaign.RaidIsDue)
            {
                row.AddChild(Look.Button(_packed.Contains(item.InstanceId) ? "Packed" : "Pack", () => TogglePack(item)));
            }

            var sell = Look.Button("Sell", () => Sell([item.InstanceId]));
            if ((help.ContainsKey(item.InstanceId) || item.DefId == TreasureIds.DebtLedger) && _data.Items.Use(item.DefId) is { Details: { } details })
            {
                Look.Hint(sell, details);
            }

            row.AddChild(sell);
            list.AddChild(row);
        }

        var panel = Look.Box(box);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return panel;
    }

    private string LedgerNote()
    {
        var less = $"{_data.Tuning.Value("valuation.tax.debtLedgerReduction"):0%} less tax";
        return _campaign.LedgerSold ? $"     {less} next trip" : _campaign.LedgerCounts ? $"     {less}" : "";
    }

    private Button Choice(string text, bool chosen, Action choose, bool enabled = true) =>
        Look.Button(
            text,
            () =>
            {
                choose();
                _message = null;
                Rebuild();
            },
            enabled,
            chosen);

    private void ClosePerks()
    {
        _showsPerks = false;

        // Another secret pocket can leave no room for what was packed.
        if (Pack() is null)
        {
            _packed.Clear();
            _message = "The sack changed. Pack again.";
        }

        Rebuild();
    }

    private void CloseBurrow()
    {
        _showsBurrow = false;
        Rebuild();
    }

    private void BreakDown(ItemInstance item)
    {
        _packed.Remove(item.InstanceId);
        _message = $"+{_campaign.BreakDown([item.InstanceId])} Cogs";
        Rebuild();
    }

    private void TogglePack(ItemInstance item)
    {
        _message = null;
        if (!_packed.Remove(item.InstanceId))
        {
            _packed.Add(item.InstanceId);
            if (Pack() is null)
            {
                _packed.Remove(item.InstanceId);
                _message = $"No room for {_data.Name(item)}.";
            }
        }

        Rebuild();
    }

    private void Sell(IEnumerable<string> ids)
    {
        string[] sold = [.. ids];
        _packed.ExceptWith(sold);
        var value = _campaign.Sell(sold, Tax);
        _message = $"+{value.NetGP} gold, after {value.TaxRate:0%} tax";
        Rebuild();
    }

    /// <returns>Where everything packed goes, or null when it does not all fit.</returns>
    private IReadOnlyList<PackedLoot>? Pack() => _campaign.FindRoom(_goblin, _packed);

    private void Start()
    {
        _campaign.StartRun(_goblin, _theme, RandomStream.FreshSeed(), Pack());
        Entered?.Invoke();
    }

    private static VBoxContainer Column(float width) => new() { CustomMinimumSize = new Vector2(width, 0) };
}
