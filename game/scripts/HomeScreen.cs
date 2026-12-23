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
    private readonly HashSet<string> _packed = [];
    private GoblinVariantId _goblin = GoblinVariantId.SNEAK;
    private int _theme;
    private string? _message;
    private bool _showsPerks;

    public HomeScreen()
    {
    }

    public HomeScreen(GameData data, Campaign campaign, string? news)
    {
        _data = data;
        _campaign = campaign;
        _news = news;
        _theme = campaign.DeepestTheme;
    }

    /// <summary>A run is ready to be played.</summary>
    public event Action? Entered;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = _data.Skin.Theme;
        foreach (var side in new[] { "left", "right", "top", "bottom" })
        {
            AddThemeConstantOverride($"margin_{side}", 40);
        }

        Rebuild();
    }

    private void Rebuild()
    {
        Look.Clear(this);
        if (_showsPerks)
        {
            AddChild(new PerkScreen(_data, _campaign, _goblin, ClosePerks));
            return;
        }

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 8);
        AddChild(page);
        page.AddChild(Look.Text("Loot Goblin's Stash", 34, Look.Amber));
        page.AddChild(Look.Text(
            $"Purse {_campaign.GoldGP} gold     {_campaign.Xp:N0} XP     Heat {_campaign.Heat:0} of 100     Barnaby's credit {_campaign.BarnabyCredit}"));

        // Always as high as two lines, so that buttons do not jump away from the mouse.
        var told = Look.Text(_message ?? _news ?? "", 16, Look.Gold);
        told.CustomMinimumSize = new Vector2(0, 46);
        page.AddChild(told);

        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 24);
        page.AddChild(columns);
        columns.AddChild(Look.Box(_campaign.Run is null ? NewRun() : CarryOn()));
        columns.AddChild(Stash());
    }

    private VBoxContainer CarryOn()
    {
        var run = _campaign.Run!;
        var box = Column(420);
        box.AddChild(Look.Text($"{_data.Catalog.GoblinVariants[run.Goblin].DisplayName} is out on Floor {run.Floor}", 20));
        box.AddChild(Look.Text($"{run.Hp} health, {run.Sack.Items.Count} items in the sack"));
        box.AddChild(Look.Button("Carry on", () => Entered?.Invoke()));
        return box;
    }

    private VBoxContainer NewRun()
    {
        var box = Column(420);
        box.AddChild(Look.Text("Goblin", 20));
        foreach (var goblin in _data.Catalog.GoblinVariants.Values.OrderBy(goblin => goblin.Id))
        {
            box.AddChild(Choice(
                $"{goblin.DisplayName}: {goblin.HpMax} health, {goblin.SafeLoadKg:0.#} kg safe load",
                goblin.Id == _goblin,
                () =>
                {
                    _goblin = goblin.Id;
                    _packed.Clear();
                }));
        }

        var perks = _campaign.EquippedOn(_goblin);
        box.AddChild(Look.Button($"Perks: {perks.Count} of {PerkLoadoutValidator.MaxEquippedSlots} equipped...", () =>
        {
            _message = null;
            _showsPerks = true;
            Rebuild();
        }));
        box.AddChild(Look.Text("Where to", 20));
        foreach (var floor in _data.Catalog.Floors.Values.OrderBy(floor => floor.Index))
        {
            var open = floor.Index <= _campaign.DeepestTheme;
            box.AddChild(Choice(
                $"{floor.Name}, Floors {floor.FirstFloor} to {floor.LastFloor}{(open ? "" : " (locked)")}",
                floor.Index == _theme,
                () => _theme = floor.Index,
                open));
        }

        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        box.AddChild(Look.Button("Start the run", Start));
        return box;
    }

    private Control Stash()
    {
        var box = Column(620);
        box.AddChild(Look.Text($"Stash: {_campaign.Stash.Count} items", 20));
        if (_campaign.Run is not null)
        {
            return Look.Box(box);
        }

        if (_campaign.Stash.Count > 0)
        {
            var unpacked = _campaign.Stash.Where(item => !_packed.Contains(item.InstanceId)).ToArray();
            box.AddChild(Look.Button(
                $"Sell everything that is not packed ({unpacked.Length})",
                () => Sell(unpacked.Select(item => item.InstanceId)),
                unpacked.Length > 0));
        }

        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(list);
        box.AddChild(scroll);
        foreach (var item in _campaign.Stash.OrderByDescending(_data.Worth))
        {
            var row = new HBoxContainer();
            var name = Look.Text($"{_data.Name(item)}, {_data.Worth(item)} gold");
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            row.AddChild(Look.Button(_packed.Contains(item.InstanceId) ? "Packed" : "Pack", () => TogglePack(item)));
            row.AddChild(Look.Button("Sell", () => Sell([item.InstanceId])));
            list.AddChild(row);
        }

        var panel = Look.Box(box);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return panel;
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
            _message = "The sack changed, so pack again.";
        }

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
                _message = $"{_data.Name(item)} does not fit in this goblin's sack.";
            }
        }

        Rebuild();
    }

    private void Sell(IEnumerable<string> ids)
    {
        string[] sold = [.. ids];
        _packed.ExceptWith(sold);
        var value = _campaign.Sell(sold, Tax);
        _message = $"Sold for {value.NetGP} gold after {value.TaxRate:0%} tax.";
        Rebuild();
    }

    /// <returns>Where everything packed goes, or null when it does not all fit.</returns>
    private List<PackedLoot>? Pack()
    {
        var sack = new Sack(_data.Catalog.GoblinVariants[_goblin], _data.Catalog.Items, _campaign.PerksOf(_goblin));
        var pack = new List<PackedLoot>();
        foreach (var item in _campaign.Stash.Where(item => _packed.Contains(item.InstanceId)))
        {
            if (sack.FindPlace(item) is not { } place)
            {
                return null;
            }

            sack.Place(item, place.Area, place.Origin, place.Rotation);
            pack.Add(new PackedLoot(item.InstanceId, place.Area, place.Origin, place.Rotation));
        }

        return pack;
    }

    private void Start()
    {
        _campaign.StartRun(_goblin, _theme, RandomStream.FreshSeed(), Pack());
        Entered?.Invoke();
    }

    private static VBoxContainer Column(float width) => new() { CustomMinimumSize = new Vector2(width, 0) };
}
