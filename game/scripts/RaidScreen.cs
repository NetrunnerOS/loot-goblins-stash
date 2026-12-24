using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;
using LGS.StashRaid;

namespace LGS.Game;

/// <summary>One raid on the stash being played, and how it ended.</summary>
public partial class RaidScreen : StageScreen
{
    private const float FirstZoom = 1.05f;

    /// <summary>Nobody wants to wait long for the end of a raid they can only watch.</summary>
    private const int WatchingSpeed = 4;

    /// <summary>From the tunnels along the top of the burrow, the rooms with the raiders are below.</summary>
    private static readonly Vector2 TowardRooms = new(-40, 80);

    /// <summary>The first row of tiles with rooms.</summary>
    private static readonly int TunnelsEnd = Burrow.Places.Max(place => place.Rope.Y) + 1;

    private readonly HeadlessRaid _raid = null!;
    private readonly bool _practice;
    private readonly double _heatBefore;
    private readonly RaidPanel _panel = null!;
    private RaidResultPanel? _end;
    private (HeroState Activity, bool DoorBroken, bool GoblinOut, int Sprung, IReadOnlyList<HeroClassId> Bags) _before;

    public RaidScreen()
    {
    }

    /// <param name="practice">True for a raid on a copy of the game, which nothing depends on.</param>
    public RaidScreen(GameData data, Campaign campaign, bool practice)
        : this(data, new HeadlessRaid(data.Catalog, data.Tuning, campaign), practice)
    {
    }

    private RaidScreen(GameData data, HeadlessRaid raid, bool practice)
        : base(data, raid, new RaidReach(data, raid), FirstZoom)
    {
        _raid = raid;
        _practice = practice;
        _heatBefore = raid.Campaign.Heat;
        _panel = new RaidPanel(data, raid);
        _before = Now;
    }

    /// <summary>The player wants to practise once more.</summary>
    public event Action? Again;

    protected override int Speed => _raid.Play.GoblinIsOut ? WatchingSpeed : 1;

    protected override (string Name, string Hint) LeaveText => _practice
        ? ("Stop practising", "Nothing here was real.")
        : ("Save and leave", "Later the raid goes on from here.");

    /// <summary>Whoever joins during practice does not join the real game.</summary>
    protected override IEnumerable<GoblinVariantId> Joined => _practice ? [] : base.Joined;

    private (HeroState, bool, bool, int, IReadOnlyList<HeroClassId>) Now =>
        (_raid.Play.Raiders.Activity, _raid.Play.Raiders.DoorBroken, _raid.Play.GoblinIsOut, _raid.Play.Sprung.Count, _raid.Play.Fight.Loaded);

    protected override FloorDrawing NewDrawing() => new BurrowDrawing(Data, _raid);

    protected override IEnumerable<Control> MorePanels() => [_panel];

    /// <summary>A goblin that is out watches the raiders.</summary>
    protected override Vector2 Watched =>
        _raid.Play.GoblinIsOut && _raid.Play.Raiders.Heroes.FirstOrDefault(hero => !hero.Gone && !hero.Fallen) is { } raider
            ? Look.ToScreen(raider.Position)
            : base.Watched + (_raid.Play.Goblin.Position.Tile.Y < TunnelsEnd ? TowardRooms : Vector2.Zero);

    protected override float MessagesTop => RaidPanel.Bottom + 6;

    protected override Tip? NextTip(TipBook book, Moment now) => book.InRaid(now);

    /// <summary>Tells what has changed, and keeps the panel up to date.</summary>
    protected override void Refreshed()
    {
        var play = _raid.Play;
        foreach (var trap in play.Sprung.Skip(_before.Sprung))
        {
            var name = TrapText.Name(trap.Kind);
            Hud.Say(trap.Caught.Count switch
            {
                0 => $"{name}: nobody there. Wasted!",
                1 => $"{name}: it got the {trap.Caught[0].Def.DisplayName}!",
                _ => $"{name}: it got {trap.Caught.Count} of them!",
            });
        }

        if (play.Raiders.Activity != _before.Activity)
        {
            Tell(play.Raiders.Activity);
        }

        // Raiders who fall or panic drop theirs, which the messages about that tell.
        if (play.Raiders.Activity != HeroState.PANIC &&
            play.Raiders.Heroes.Any(hero => hero.KnockedOut && _before.Bags.Contains(hero.Def.Id) && !play.Fight.Loaded.Contains(hero.Def.Id)))
        {
            Hud.Say("You take the bag back.");
        }

        if (play.Raiders.DoorBroken && !_before.DoorBroken)
        {
            Hud.Say("They broke into your hoard!");
        }

        if (play.GoblinIsOut && !_before.GoblinOut)
        {
            Hud.Say("You're down! You can only watch now.");
        }

        _before = Now;
        _panel.QueueRedraw();
    }

    protected override void DoOption(Option option)
    {
        if (Do(option.Action!) && option.Action is SetTrap && IsMoving)
        {
            Hud.Say("Stand still for that.");
        }
    }

    protected override void Over()
    {
        Stop();
        Refresh();
        _end = new RaidResultPanel(Data, _raid, _heatBefore, _practice ? null : [.. Joined], () => Finish(null), () => Again?.Invoke());
        ShowOnTop(_end);
    }

    private void Tell(HeroState activity)
    {
        switch (activity)
        {
            case HeroState.PANIC:
                Hud.Say("They've had enough! They drop everything and run.");
                break;
            case HeroState.BREAK_IN:
                Hud.Say("Not enough bait. They look for your hoard.");
                break;
            case HeroState.EXTRACT:
                Hud.Say(!_raid.Play.Raiders.DoorBroken ? "They have what they want, and leave."
                    : _raid.Play.GoblinIsOut ? "Their bags are full." : "Their bags are full. Stop them!");
                break;
        }
    }
}
