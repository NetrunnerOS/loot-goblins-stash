using Godot;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;
using LGS.StashRaid;

namespace LGS.Game;

/// <summary>What a practice raid is like, so that it can be repeated.</summary>
/// <param name="LoanSeed">Decides the loot a poor goblin borrows.</param>
/// <param name="Plan">Null before the first time.</param>
public sealed record Practice(int RaidLevel, int BurrowLevel, long LoanSeed, RaidPreparation? Plan);

/// <summary>Everything to decide before the raiders come in: who defends, traps, bait, the lockbox and the sack.</summary>
public partial class RaidSetupScreen : MarginContainer
{
    private const float LeftWidth = 520;
    private const float WorthWidth = 44;

    private readonly GameData _data = null!;
    private readonly Campaign _own = null!;
    private readonly TipBook _book = null!;
    private readonly TrapText _traps = null!;
    private readonly PerkText _perkText = null!;
    private readonly int _goldStep;
    private readonly HBoxContainer _title = new();
    private readonly Label _told = Look.Text("", 16, Look.Gold);
    private readonly VBoxContainer _left = new() { CustomMinimumSize = new Vector2(LeftWidth, 0) };
    private readonly VBoxContainer _stash = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private Practice? _practice;
    private Campaign _campaign = null!;
    private RaidPreparation _plan = null!;

    public RaidSetupScreen()
    {
    }

    /// <param name="practice">Null for a real raid.</param>
    public RaidSetupScreen(GameData data, Campaign campaign, GoblinVariantId goblin, Practice? practice)
    {
        _data = data;
        _own = campaign;
        _book = new TipBook(data);
        _traps = new TrapText(data);
        _perkText = new PerkText(data.Catalog, data.Tuning);
        _goldStep = (int)data.Tuning.Value("raid.lockbox.goldPerSquare");
        Plan(practice, practice?.Plan?.Goblin ?? goblin);
    }

    /// <summary>The raid has started, in this game or in a copy to practise on.</summary>
    public event Action<Campaign, Practice?>? Started;

    public event Action? Back;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = _data.Skin.Theme;
        foreach (var side in new[] { "left", "right", "top", "bottom" })
        {
            AddThemeConstantOverride($"margin_{side}", 32);
        }

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 6);
        AddChild(page);
        _title.AddThemeConstantOverride("separation", 24);
        page.AddChild(_title);
        page.AddChild(_told);
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 20);
        page.AddChild(columns);
        columns.AddChild(Look.Box(_left));
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(_stash);
        var panel = Look.Box(scroll);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columns.AddChild(panel);
        Rebuild();
        ShowTip();
    }

    private void ShowTip()
    {
        if (_book.BeforeRaid() is { } tip)
        {
            AddChild(new TipWindow(_data, tip, low: false, ShowTip));
        }
    }

    /// <summary>Starts planning, with everything that was chosen before and is still possible.</summary>
    private void Plan(Practice? practice, GoblinVariantId goblin)
    {
        _practice = practice;
        _campaign = practice is null
            ? _own
            : new SampleHome(_data.Catalog, _data.Tuning).Practice(_own, practice.RaidLevel, practice.BurrowLevel, practice.LoanSeed);
        _plan = new RaidPreparation(_campaign, _data.Catalog, _data.Tuning, goblin, practice?.Plan);
    }

    private void Rebuild()
    {
        Look.Clear(_title);
        _title.AddChild(Look.Button("< Back", () => Back?.Invoke()));
        _title.AddChild(Look.Text(_practice is null ? "Heroes at your door!" : "Practice raid", 30, Look.Amber));
        _title.AddChild(Look.Text(
            _practice is null ? $"Level {_campaign.RaidLevel} raiders" : "Nothing here is lost or won.", 18, Look.Bone));
        ShowPlan();
        ShowStash();
    }

    private void ShowPlan()
    {
        Look.Clear(_left);
        var goblins = Row(_left);
        foreach (var goblin in _data.Catalog.GoblinVariants.Values.Where(goblin => _campaign.IsUnlocked(goblin.Id)).OrderBy(goblin => goblin.Id))
        {
            var choice = Look.Button(goblin.DisplayName, () => Choose(goblin.Id), chosen: goblin.Id == _plan.Goblin);
            Look.Hint(choice, $"{goblin.HpMax} health. {_perkText.Of(_data.Catalog.Perks[goblin.InnatePerkId])}");
            goblins.AddChild(choice);
        }

        if (_practice is { } practice)
        {
            Numbers("Raiders, level", 1, _data.Tuning.Value("raid.maxLevel"), practice.RaidLevel, level => practice with { RaidLevel = level });
            Numbers("Upgrades", 0, RaidRules.TopBurrowLevel, practice.BurrowLevel, level => practice with { BurrowLevel = level });
        }

        foreach (var place in Burrow.PlacesAt(_campaign.BurrowLevel))
        {
            ShowPlace(place);
        }

        _left.AddChild(new HSeparator());
        var forecast = _plan.Forecast;
        var (least, most) = forecast.WantsGP;
        _left.AddChild(Look.Text(
            $"Bait: {forecast.BaitGP:N0} gold.  They want {least:N0} to {most:N0}.",
            color: forecast.BaitGP >= most ? Look.Green : forecast.BaitGP >= least ? Look.Amber : Look.Ivory));
        var lockbox = Row(_left, $"Lockbox: {_plan.SquaresUsed} / {_plan.LockboxSquares} squares.  Gold in it: {_plan.LockedGold:N0}");
        lockbox.AddChild(Look.Button(" - ", () => Lock(((_plan.LockedGold - 1) / _goldStep) * _goldStep), _plan.LockedGold > 0));
        lockbox.AddChild(Look.Button(" + ", () => Lock(_plan.LockedGold + _goldStep), _plan.LockedGold < _campaign.GoldGP));
        _left.AddChild(Look.Text($"Gold for more traps: {forecast.GoldGP:N0}"));
        _left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        _left.AddChild(Look.Button("Let them in", Start));
    }

    private void ShowPlace(TrapPlace place)
    {
        var set = _plan.TrapAt(place.Index);
        var paid = set is null ? "no trap" : _traps.Cost(set.Kind, set.WithGold ? _campaign.TrapGold : null);
        var heading = new HBoxContainer();
        heading.AddThemeConstantOverride("separation", 12);
        heading.AddChild(Look.Text(TrapText.Place(place.Index), 16, Look.Amber));
        heading.AddChild(Look.Text(paid, 14, set is null ? Look.Steel : Look.Gold));
        _left.AddChild(heading);
        var row = Row(_left);
        foreach (var kind in Enum.GetValues<RaidTrapKind>().Where(kind => RaidRules.ZoneOf(kind) == place.Zone))
        {
            var button = Look.Button(TrapText.Name(kind), () => Switch(place.Index, kind), chosen: set?.Kind == kind);
            Look.Hint(button, $"{_traps.Does(kind)} Costs {_traps.Cost(kind, null)} or {_campaign.TrapGold} gold.");
            row.AddChild(button);
        }
    }

    private void ShowStash()
    {
        Look.Clear(_stash);
        foreach (var item in _campaign.Stash.OrderByDescending(_data.Worth))
        {
            var row = new HBoxContainer();
            var worth = Look.Text($"{_data.Worth(item):N0}", color: Look.Gold);
            worth.CustomMinimumSize = new Vector2(WorthWidth, 0);
            row.AddChild(worth);
            var name = Look.Text(_data.Name(item));
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(name);
            foreach (var (use, word) in new[] { (StashUse.BAIT, "Bait"), (StashUse.LOCKBOX, "Lock"), (StashUse.SACK, "Pack") })
            {
                var isIt = _plan.UseOf(item.InstanceId) == use;
                row.AddChild(Look.Button(word, () => Put(item, isIt ? StashUse.SHELF : use), chosen: isIt));
            }

            _stash.AddChild(row);
        }

        if (_campaign.Stash.Count == 0)
        {
            _stash.AddChild(Look.Text("Your shelves are empty.", color: Look.Bone));
        }
    }

    private void Numbers(string what, int from, double to, int now, Func<int, Practice> choose)
    {
        var row = Row(_left, what);
        for (var i = from; i <= to; i++)
        {
            var number = i;
            row.AddChild(Look.Button($" {i} ", () =>
            {
                Plan(choose(number) with { Plan = _plan }, _plan.Goblin);
                Told();
            }, chosen: i == now));
        }
    }

    private void Choose(GoblinVariantId goblin) =>
        Told(_plan.Choose(goblin) ? "" : "The pack doesn't fit in this sack. It is back on the shelves.");

    private void Put(ItemInstance item, StashUse use) =>
        Told(_plan.Put(item.InstanceId, use) ? "" : $"No room for {_data.Name(item)} in the {(use == StashUse.LOCKBOX ? "lockbox" : "sack")}.");

    private void Lock(int gold) => Told(_plan.LockGold(gold) ? "" : "The lockbox is full.");

    private void Switch(int place, RaidTrapKind kind) => Told(_plan.Switch(place, kind) switch
    {
        TrapResult.OK => "",
        TrapResult.NO_BAIT => "It needs bait first.",
        TrapResult.BARNABY_PLAYED => "There is only one Barnaby.",
        _ => $"It takes {_traps.Cost(kind, null)} or {_campaign.TrapGold} gold.",
    });

    private void Told(string words = "")
    {
        _told.Text = _plan.JustDropped is [var dropped, ..] ? $"Nothing left for {TrapText.Name(dropped)}." : words;
        Rebuild();
    }

    private void Start()
    {
        _campaign.StartRaid(_plan.Setup, RandomStream.FreshSeed());
        Started?.Invoke(_campaign, _practice is null ? null : _practice with { Plan = _plan });
    }

    private static HBoxContainer Row(Node parent, string? label = null)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        if (label is not null)
        {
            row.AddChild(Look.Text(label));
        }

        parent.AddChild(row);
        return row;
    }
}
