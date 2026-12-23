using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>Buys perks from the shared pot of XP, and picks which ones a goblin takes on its next trip.</summary>
public partial class PerkScreen : VBoxContainer
{
    private const float SlotsWidth = 250;
    private const float SlotHeight = 31;
    private const float NameWidth = 210;
    private const float TextWidth = 440;

    private readonly GameData _data = null!;
    private readonly Campaign _campaign = null!;
    private readonly GoblinVariantId _goblin;
    private readonly Action _close = null!;
    private readonly PerkText _text = null!;
    private readonly VBoxContainer _top = new();
    private readonly VBoxContainer _slots = new() { CustomMinimumSize = new Vector2(SlotsWidth, 0) };
    private readonly VBoxContainer _list = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private string _message = "";

    public PerkScreen()
    {
    }

    public PerkScreen(GameData data, Campaign campaign, GoblinVariantId goblin, Action close)
    {
        _data = data;
        _campaign = campaign;
        _goblin = goblin;
        _close = close;
        _text = new PerkText(data.Catalog, data.Tuning);
    }

    private IReadOnlyList<int> Equipped => _campaign.EquippedOn(_goblin);

    private GoblinVariantDef Goblin => _data.Catalog.GoblinVariants[_goblin];

    private PerkTree OwnTree => _data.Catalog.Perks[Goblin.InnatePerkId].Tree;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 12);
        _list.AddThemeConstantOverride("separation", 10);
        AddChild(_top);
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 24);
        AddChild(columns);
        columns.AddChild(Look.Box(_slots));
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.AddChild(_list);
        var panel = Look.Box(scroll);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        columns.AddChild(panel);
        Rebuild();
    }

    private void Rebuild()
    {
        Look.Clear(_top);
        var title = new HBoxContainer();
        title.AddThemeConstantOverride("separation", 24);
        title.AddChild(Look.Button("< Back", _close));
        title.AddChild(Look.Text("Perks", 30, Look.Amber));
        title.AddChild(Look.Text($"{_campaign.Xp:N0} XP", 20, Look.Gold));
        _top.AddChild(title);
        // Always there, so that the list does not jump away from the mouse.
        _top.AddChild(Look.Text(_message, 16, Look.Gold));
        ShowSlots();
        ShowPerks();
    }

    private void ShowSlots()
    {
        Look.Clear(_slots);
        _slots.AddChild(Look.Text(Goblin.DisplayName, 20));
        var own = _data.Catalog.Perks[Goblin.InnatePerkId];
        _slots.AddChild(Wrapped(own.Name, SlotsWidth));
        _slots.AddChild(Wrapped(_text.Short(own), SlotsWidth, 14));
        _slots.AddChild(new HSeparator());
        _slots.AddChild(Look.Text($"Wears {Equipped.Count} / {PerkLoadoutValidator.MaxEquippedSlots}", 13, Look.Bone));
        foreach (var id in Equipped)
        {
            var perk = _data.Catalog.Perks[id];
            var worn = Look.Button($"{perk.Name}   x", () => TakeOff(id));
            Look.Hint(worn, _text.Of(perk));
            _slots.AddChild(worn);
        }

        for (var i = Equipped.Count; i < PerkLoadoutValidator.MaxEquippedSlots; i++)
        {
            var free = Look.Button("", () => { }, enabled: false);
            free.CustomMinimumSize = new Vector2(0, SlotHeight);
            _slots.AddChild(free);
        }
    }

    private void ShowPerks()
    {
        Look.Clear(_list);
        var perks = _data.Catalog.Perks.Values.OrderBy(perk => perk.Tier).ThenBy(perk => perk.Id).ToArray();
        Section($"Only for the {Goblin.DisplayName}", perks.Where(perk => perk.Tree == OwnTree && Sold(perk)));
        Section("For any goblin", perks.Where(perk => perk.Tree == PerkTree.UNIVERSAL && Sold(perk)));
        var later = perks.Where(perk => perk.Tree == OwnTree && perk.Tier != PerkTier.CORE && !Sold(perk)).ToArray();
        if (later.Length > 0)
        {
            _list.AddChild(Wrapped($"Coming later: {string.Join(", ", later.Select(perk => perk.Name))}", TextWidth, 13));
        }

        static bool Sold(PerkDef perk) => PerkIds.IsForSale(perk);
    }

    private void Section(string title, IEnumerable<PerkDef> perks)
    {
        PerkDef[] shown = [.. perks];
        if (shown.Length == 0)
        {
            return;
        }

        _list.AddChild(Look.Text(title, 18, Look.Amber));
        foreach (var perk in shown)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
            Look.Hint(row, _text.Of(perk));
            row.AddThemeConstantOverride("separation", 14);
            var name = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            name.AddChild(Wrapped(perk.Name, NameWidth));
            name.AddChild(Look.Text($"Tier {(int)perk.Tier}", 13, Look.Bone));
            row.AddChild(name);
            var text = Wrapped(_text.Short(perk), TextWidth, 14);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(text);
            var button = Choice(perk);
            button.CustomMinimumSize = new Vector2(130, 0);
            button.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(button);
            _list.AddChild(row);
        }
    }

    private Button Choice(PerkDef perk)
    {
        if (Equipped.Contains(perk.Id))
        {
            return Look.Button("Take off", () => TakeOff(perk.Id));
        }

        if (_campaign.Perks.Contains(perk.Id))
        {
            return Look.Button("Equip", () => Equip([.. Equipped, perk.Id]), Equipped.Count < PerkLoadoutValidator.MaxEquippedSlots);
        }

        var price = _campaign.PriceOf(perk);
        return Look.Button($"{price:N0} XP", () => Buy(perk), price <= _campaign.Xp);
    }

    private void Buy(PerkDef perk)
    {
        if (_campaign.BuyPerk(perk.Id) != PerkPurchase.OK)
        {
            return;
        }

        // Most players want to use what they just bought.
        var free = Equipped.Count < PerkLoadoutValidator.MaxEquippedSlots;
        if (free)
        {
            _campaign.Equip(_goblin, [.. Equipped, perk.Id]);
        }

        _message = free
            ? $"{perk.Name}: bought and worn."
            : $"{perk.Name}: bought. No free slot.";
        Rebuild();
    }

    private void TakeOff(int id) => Equip([.. Equipped.Where(other => other != id)]);

    private void Equip(IReadOnlyList<int> perks)
    {
        _campaign.Equip(_goblin, perks);
        _message = "";
        Rebuild();
    }

    private static Label Wrapped(string words, float width, int size = 16)
    {
        var label = Look.Text(words, size);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }
}
