using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Game;

/// <summary>One run being played.</summary>
public partial class RunScreen : StageScreen
{
    private const float FirstZoom = 1.4f;

    private readonly HeadlessRun _run = null!;
    private DealPanel _deals = null!;
    private StairsPanel _stairs = null!;
    private ColorRect _shade = null!;
    private FloorExit? _confirming;

    public RunScreen()
    {
    }

    /// <param name="run">On a floor already, see <see cref="HeadlessRun.Choosing"/>.</param>
    public RunScreen(GameData data, HeadlessRun run)
        : base(data, run, new RunReach(data, run), FirstZoom)
    {
        _run = run;
    }

    protected override string? Dealer => _deals.Monster;

    protected override bool Waits => _run.Choosing;

    protected override FloorDrawing NewDrawing() => new(Data, _run);

    protected override IEnumerable<Control> MorePanels()
    {
        _deals = new DealPanel(Data, _run, Do, Hud.Say) { Visible = false };

        // The floor just left stays in the background.
        _shade = new ColorRect { Color = new Color(Look.Ink, 0.85f), Visible = false };
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _stairs = new StairsPanel(Data, _run, action => Do(action));
        return [_deals, _shade, _stairs];
    }

    protected override Tip? NextTip(TipBook book, Moment now) => book.InRun(now);

    protected override void PressMore(Key key)
    {
        if (Waits)
        {
            _stairs.Press(key);
        }
        else if (key == Key.B)
        {
            ToggleDeals();
        }
    }

    protected override void DoOption(Option option)
    {
        if (option.Action is null)
        {
            _deals.Open(option.Key == RunReach.Basket);
        }
        else if (option.Action is Leave leave && _confirming != leave.Exit)
        {
            _confirming = leave.Exit;
            Hud.Say(leave.Exit == FloorExit.DOWN
                ? "E again: go down for good."
                : _run.Trip!.OnLastFloor
                    ? "E again: go home, all done here."
                    : "E again: go home early.");
        }
        else
        {
            Do(option.Action);
        }
    }

    protected override void Picked(Option? option)
    {
        if ((option?.Action as Leave)?.Exit != _confirming)
        {
            _confirming = null;
        }
    }

    protected override void Entered() => _deals.Visible = false;

    protected override void Refreshed()
    {
        _deals.Refresh();
        if (_shade.Visible || Waits)
        {
            ClosePanels();
            _shade.Visible = Waits;
            _stairs.Refresh();
        }
    }

    protected override bool ClosePanels()
    {
        var open = _deals.Visible;
        _deals.Visible = false;
        return base.ClosePanels() || open;
    }

    protected override void Over() => Finish(Tell(_run.Result!));

    private void ToggleDeals()
    {
        if (_deals.Visible)
        {
            _deals.Visible = false;
        }
        else if (_deals.HasSomeone)
        {
            _deals.Open();
        }
        else
        {
            Hud.Say("Nobody is near enough.");
        }
    }

    private string Tell(RunResult result)
    {
        var rules = new WayRules(Data.Tuning);
        var cogs = result.Prizes.Where(way => way.Prize == PrizeId.COGS).Sum(rules.Amount);
        var loot = $"{Count(result.Kept.Count)}, +{result.CoinsGP} gold, {result.HeatGained:+0.#;-0.#;+0} Heat" +
            (cogs > 0 ? $", +{cogs:0} Cogs" : "");
        var end = result.End switch
        {
            RunEnd.CAUGHT => $"Caught! Lost {Count(result.Lost.Count)}. Kept {loot}",
            RunEnd.FINISHED => $"All floors done! {loot}",
            _ => $"Home early. {loot}",
        };
        return end + (result.BonusGP > 0 ? $", +{result.BonusGP:N0} gold for the Paper Skin" : "") + $"\n{Tell(result.Xp)}";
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

        if (xp.Depth > 0)
        {
            parts.Add($"{xp.Depth:N0} for going deeper");
        }

        if (xp.DogTags > 0)
        {
            parts.Add($"{xp.DogTags:N0} dog-tags");
        }

        if (xp.Fame > 0)
        {
            parts.Add($"{xp.Fame:N0} fame");
        }

        return $"+{xp.Total:N0} XP" + (parts.Count > 1 ? $" ({string.Join(", ", parts)})" : "");
    }

    private static string Count(int items) => items == 1 ? "1 item" : $"{items} items";
}
