using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>Builds the four upgrades of the burrow, one after the other, with Cogs.</summary>
public partial class BurrowScreen : VBoxContainer
{
    private const float NameWidth = 190;
    private const float TextWidth = 520;

    private readonly GameData _data = null!;
    private readonly Campaign _campaign = null!;
    private readonly Action _close = null!;
    private string _message = "";

    public BurrowScreen()
    {
    }

    public BurrowScreen(GameData data, Campaign campaign, Action close)
    {
        _data = data;
        _campaign = campaign;
        _close = close;
    }

    public static string NameOf(BurrowUpgrade upgrade) => upgrade switch
    {
        BurrowUpgrade.OILED_ROPES => "Oiled ropes",
        BurrowUpgrade.BIGGER_LOCKBOX => "Bigger lockbox",
        BurrowUpgrade.SECOND_CHUTE_TRAP => "Second chute trap",
        _ => "Meaner traps",
    };

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 12);
        Rebuild();
    }

    private string Does(BurrowUpgrade upgrade)
    {
        var tuning = _data.Tuning;
        return upgrade switch
        {
            BurrowUpgrade.OILED_ROPES =>
                $"Setting a trap during a raid takes {tuning.Value("burrow.ropes.setSeconds"):0.#} seconds instead of {tuning.Value("raid.trap.setSeconds"):0.#}.",
            BurrowUpgrade.BIGGER_LOCKBOX =>
                $"The lockbox holds {tuning.Value("burrow.lockbox.squares"):0} squares instead of {tuning.Value("raid.lockbox.squares"):0}.",
            BurrowUpgrade.SECOND_CHUTE_TRAP => "One more trap, right where the raiders come in.",
            _ => $"Every trap scares them {tuning.Value("burrow.meaner.moraleMult") - 1:0%} more.",
        };
    }

    private void Rebuild()
    {
        Look.Clear(this);
        var title = new HBoxContainer();
        title.AddThemeConstantOverride("separation", 24);
        title.AddChild(Look.Button("< Back", _close));
        title.AddChild(Look.Text("Burrow", 30, Look.Amber));
        title.AddChild(Look.Text($"{_campaign.Cogs:N0} Cogs", 20, Look.Gold));
        AddChild(title);
        AddChild(Look.Text(_message, 16, Look.Gold));

        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 14);
        foreach (var upgrade in Enum.GetValues<BurrowUpgrade>())
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            var isBuilt = (int)upgrade <= _campaign.BurrowLevel;
            var isNext = upgrade == _campaign.NextUpgrade;
            var name = Look.Text(NameOf(upgrade), 18, isBuilt ? Look.Green : isNext ? Look.Amber : Look.Steel);
            name.CustomMinimumSize = new Vector2(NameWidth, 0);
            row.AddChild(name);
            var text = Look.Text(Does(upgrade), color: isBuilt || isNext ? Look.Ivory : Look.Steel);
            text.CustomMinimumSize = new Vector2(TextWidth, 0);
            row.AddChild(text);
            var price = _campaign.PriceOf(upgrade);
            var buy = Look.Button(isBuilt ? "Built" : $"{price} Cogs", Buy, isNext && price <= _campaign.Cogs);
            buy.CustomMinimumSize = new Vector2(110, 0);
            row.AddChild(buy);
            list.AddChild(row);
        }

        var box = Look.Box(list);
        box.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddChild(box);
        AddChild(Look.Text("Break clockwork down at home, or find loose Cogs on your trips. Raiders can't break any of this.", 14, Look.Bone));
    }

    private void Buy()
    {
        if (_campaign.NextUpgrade is { } next && _campaign.BuyUpgrade() == UpgradePurchase.OK)
        {
            _message = $"{NameOf(next)}: built.";
            Rebuild();
        }
    }
}
