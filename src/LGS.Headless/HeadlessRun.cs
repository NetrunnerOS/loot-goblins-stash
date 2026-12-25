using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.ProcGen;

namespace LGS.Headless;

/// <summary>What a run in a new game starts from. The goblin brings nothing along.</summary>
/// <param name="Theme">1 to 4.</param>
public sealed record RunSetup(GoblinVariantId Goblin, int Theme, long Seed, double Heat = 0)
{
    /// <summary>What the goblin has equipped, without its starting perk.</summary>
    public IReadOnlyList<int> Perks { get; init; } = [];

    /// <summary>Trips before this one. After the first the goblin chooses its way down.</summary>
    public int TripsBefore { get; init; }
}

/// <summary>Plays one whole run with no screen.</summary>
public sealed class HeadlessRun : HeadlessStage
{
    private static readonly TaxStatus Tax = new();

    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly RunGenerator _generator;
    private RunFloor? _floor;
    private FloorPlay? _play;

    /// <summary>Starts a new game and a run in it.</summary>
    public HeadlessRun(CatalogBundle catalog, Tuning tuning, RunSetup setup)
        : this(catalog, tuning, NewGame(catalog, tuning, setup))
    {
    }

    /// <summary>Plays on from the run under way in a game, which may be a loaded one.</summary>
    public HeadlessRun(CatalogBundle catalog, Tuning tuning, Campaign campaign)
        : base(campaign)
    {
        _catalog = catalog;
        _tuning = tuning;
        var run = campaign.Run ?? throw new ArgumentException("The goblin is at home.", nameof(campaign));
        Goblin = run.Goblin;
        _generator = new RunGenerator(catalog, tuning);
        EnterWhenReady();
    }

    public override GoblinVariantId Goblin { get; }

    /// <summary>
    /// True at the top of the stairs, before the first floor too, while the goblin has a trick to pick or a way to choose.
    /// Until then only <see cref="PickTrick"/> and <see cref="TakeWay"/> do anything.
    /// </summary>
    public bool Choosing => Campaign.TrickOffer.Count > 0 || Campaign.WayOffer.Count > 0;

    /// <summary>The floor being played. While <see cref="Choosing"/> it is the one just left, and there is none before the first.</summary>
    public override RunFloor Floor => _floor ?? throw NotEntered();

    /// <summary>What goes on on <see cref="Floor"/>. Change it only through <see cref="HeadlessStage.Do"/>.</summary>
    public override FloorPlay Play => _play ?? throw NotEntered();

    public override Run? Trip => Campaign.Run;

    /// <summary>Null until the run is over.</summary>
    public RunResult? Result { get; private set; }

    public override bool IsOver => Result is not null;

    private protected override bool TimePasses => !Choosing;

    private protected override void Step(GoblinInput input)
    {
        Play.Step(TickSeconds, input);
        Result = Play.Caught;
    }

    private protected override bool Act(PlayerAction action)
    {
        if (Choosing)
        {
            var chosen = action switch
            {
                PickTrick pick => Campaign.PickTrick(pick.Trick),
                TakeWay take => Campaign.WayOffer.FirstOrDefault(way => way.Squad == take.Squad && way.Mood == take.Mood) is { } way &&
                    Campaign.TakeWay(way),
                _ => false,
            };
            EnterWhenReady();
            return chosen;
        }

        switch (action)
        {
            case PickTrick or TakeWay:
                return false;
            case OpenPassage open:
                return Play.Goblin.Open(open.Method);
            case CallDumbwaiter:
                return Play.CallDumbwaiter();
            case Bribe bribe:
                var payment = bribe.Pay switch
                {
                    BribeKind.ITEM => BribePayment.With(bribe.Item!),
                    BribeKind.HEALTH => BribePayment.Health,
                    BribeKind.WAND => BribePayment.Wand,
                    BribeKind.FREE => BribePayment.Free,
                    _ => BribePayment.Gold,
                };
                return Play.Bribe(
                    Play.Monsters[bribe.Monster], bribe.Deal, payment, [.. bribe.ForItems ?? []]) == BribeResult.OK;
            case SendBasket basket:
                return Play.SendBasket(basket.Items);
            case ThrowVoice voice:
                return Play.ThrowVoice(new WorldPoint(voice.X, voice.Y));
            case SellTo sell:
                return Play.SellTo(Play.Monsters[sell.Monster], sell.Item);
            case SellCursed sell:
                return Play.Shop?.Sell(sell.Item) == true;
            case Buy buy:
                return Play.Shop?.Buy(buy.Slot, buy.Area, new GridPoint(buy.X, buy.Y), buy.Rotation) == SackResult.OK;
            case MendAtBarnaby:
                return Play.Shop?.MendSack() == true;
            case Appraise appraise:
                return Play.Shop?.Appraise(appraise.Item) == true;
            case GiveJerky jerky:
                return Play.Shop?.GiveJerky(jerky.Item) == true;
            case Leave leave:
                return LeaveFloor(leave.Exit);
            default:
                var done = base.Act(action);

                // Moving a cursed item can be the end of a goblin.
                Result = Play.Caught;
                return done;
        }
    }

    private static Campaign NewGame(CatalogBundle catalog, Tuning tuning, RunSetup setup)
    {
        var campaign = new Campaign(
            new CampaignState(0, setup.Heat, setup.Theme - 1, 1, [], null)
            {
                Perks = setup.Perks,
                Unlocked = [setup.Goblin],
                Trips = setup.TripsBefore,
            },
            catalog,
            tuning);
        campaign.Equip(setup.Goblin, setup.Perks);
        campaign.StartRun(setup.Goblin, setup.Theme, setup.Seed);
        return campaign;
    }

    private bool LeaveFloor(FloorExit exit)
    {
        if (!Play.Goblin.CanLeave(exit))
        {
            return false;
        }

        if (Play.Goblin.Leave(exit, Tax) is { } result)
        {
            Result = result;
        }
        else
        {
            EnterWhenReady();
        }

        return true;
    }

    private void EnterWhenReady()
    {
        if (Choosing)
        {
            return;
        }

        // All floors of the trip so far, because a floor's loot depends on what the ones above it held.
        var run = Trip!;
        _floor = _generator.Generate(_catalog.ThemeOf(run.Floor)!, run.Seed, run.StartHeat, run.Ways)[^1];
        _play = new FloorPlay(Campaign, _floor, _catalog, _tuning, Tax);
    }

    private static InvalidOperationException NotEntered() => new("The goblin has not picked a trick or a way yet.");
}
