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
}

/// <summary>Plays one whole run with no screen.</summary>
public sealed class HeadlessRun : HeadlessStage
{
    private static readonly TaxStatus Tax = new();

    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly IReadOnlyList<RunFloor> _floors;
    private RunFloor _floor = null!;
    private FloorPlay _play = null!;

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
        _floors = new RunGenerator(catalog, tuning).Generate(catalog.ThemeOf(run.Floor)!, run.Seed, run.StartHeat);
        Enter(run.Floor);
    }

    public override GoblinVariantId Goblin { get; }

    public override RunFloor Floor => _floor;

    /// <summary>The floor being played. Change it only through <see cref="HeadlessStage.Do"/>.</summary>
    public override FloorPlay Play => _play;

    public override Run? Trip => Campaign.Run;

    /// <summary>Null until the run is over.</summary>
    public RunResult? Result { get; private set; }

    public override bool IsOver => Result is not null;

    private protected override void Step(GoblinInput input)
    {
        Play.Step(TickSeconds, input);
        Result = Play.Caught;
    }

    private protected override bool Act(PlayerAction action)
    {
        switch (action)
        {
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
                    _ => BribePayment.Gold,
                };
                return Play.Bribe(
                    Play.Monsters[bribe.Monster], bribe.Deal, payment, [.. bribe.ForItems ?? []]) == BribeResult.OK;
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
            new CampaignState(0, setup.Heat, setup.Theme - 1, 1, [], null) { Perks = setup.Perks, Unlocked = [setup.Goblin] },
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
            Enter(Campaign.Run!.Floor);
        }

        return true;
    }

    private void Enter(int number)
    {
        _floor = _floors.Single(floor => floor.Dungeon.FloorNumber == number);
        _play = new FloorPlay(Campaign, Floor, _catalog, _tuning, Tax);
    }
}
