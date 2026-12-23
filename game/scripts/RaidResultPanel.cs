using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Game;

/// <summary>How a raid ended: what is gone, and what it brought.</summary>
public partial class RaidResultPanel : CenterContainer
{
    private const float TextWidth = 460;

    /// <summary>Longer lists end with "and 3 more".</summary>
    private const int MostNames = 5;

    /// <summary>Keys count only after this long, because the player was just pulling ropes.</summary>
    private const ulong DeafMilliseconds = 800;

    private readonly GameData _data = null!;
    private readonly HeadlessRaid _raid = null!;
    private readonly double _heatBefore;
    private readonly IReadOnlyList<GoblinVariantId>? _joined;
    private readonly Action _home = null!;
    private readonly Action _again = null!;
    private ulong _since;

    public RaidResultPanel()
    {
    }

    /// <param name="joined">Goblins that this raid has unlocked, or null after practice.</param>
    public RaidResultPanel(
        GameData data, HeadlessRaid raid, double heatBefore, IReadOnlyList<GoblinVariantId>? joined, Action home, Action again)
    {
        _data = data;
        _raid = raid;
        _heatBefore = heatBefore;
        _joined = joined;
        _home = home;
        _again = again;
    }

    public override void _Ready()
    {
        _since = Time.GetTicksMsec();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(Look.Box(Content()));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.E or Key.Enter or Key.KpEnter or Key.Escape } &&
            Time.GetTicksMsec() - _since >= DeafMilliseconds)
        {
            GetViewport().SetInputAsHandled();
            _home();
        }
    }

    private VBoxContainer Content()
    {
        var result = _raid.Result!;
        var campaign = _raid.Campaign;
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 10);
        var (title, what) = result.Outcome switch
        {
            RaidOutcome.TOTAL_REPEL => ("Total Repel!", "Nothing left your burrow."),
            RaidOutcome.SUCCESSFUL_CON => ("Successful Con", "They took the bait, and never found your hoard."),
            _ => ("Sanctum Breach", "They robbed your hoard."),
        };
        list.AddChild(Look.Text(title, 28, result.Outcome == RaidOutcome.SANCTUM_BREACH ? Look.Red.Lightened(0.25f) : Look.Amber));
        list.AddChild(Look.Rich(what, TextWidth));
        if (result.LostBait.Count > 0)
        {
            list.AddChild(Look.Rich($"*Bait lost:* {Names(result.LostBait)}", TextWidth));
        }

        if (result.Stolen.Count > 0 || result.StolenGold > 0)
        {
            var gold = result.StolenGold > 0 ? $"{result.StolenGold:N0} gold" : "";
            var loot = result.Stolen.Count > 0 ? Names(result.Stolen) : "";
            list.AddChild(Look.Rich($"*Stolen:* {string.Join(", and ", new[] { loot, gold }.Where(part => part != ""))}", TextWidth));
        }

        if (result.Gear.Count > 0)
        {
            list.AddChild(Look.Rich($"*Left behind by the fallen:* {Names(result.Gear)}", TextWidth));
        }

        list.AddChild(new HSeparator());
        list.AddChild(Look.Rich(
            $"*Heat* {_heatBefore:0} to {campaign.Heat:0}" +
            (result.Outcome == RaidOutcome.TOTAL_REPEL
                ? $"\nThe next *{campaign.TaxFreeTrips}* trips are free of tax.\nThe next raiders are *level {campaign.RaidLevel}*."
                : ""),
            TextWidth));
        foreach (var goblin in _joined ?? [])
        {
            list.AddChild(Look.Text(_data.Joins(goblin), 20, Look.Green));
        }

        if (_joined is null)
        {
            list.AddChild(Look.Text("Only practice. Nothing was lost or won.", 16, Look.Green));
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        if (_joined is null)
        {
            buttons.AddChild(Look.Button("Practise again", _again));
        }

        buttons.AddChild(Look.Button("E: home", _home));
        list.AddChild(buttons);
        return list;
    }

    private string Names(IReadOnlyList<ItemInstance> items)
    {
        var names = items.OrderByDescending(_data.Worth).Take(MostNames).Select(_data.Name);
        var more = items.Count - MostNames;
        return $"{string.Join(", ", names)}{(more > 0 ? $" and {more} more" : "")} ({items.Sum(_data.Worth):N0} gold)";
    }
}
