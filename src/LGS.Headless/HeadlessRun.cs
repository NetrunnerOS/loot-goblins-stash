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

/// <summary>
/// Plays one whole run with no screen, in fixed ticks. Every action goes through <see cref="Do"/>, which
/// records it, so any run can be turned into a <see cref="Replay"/>.
/// </summary>
public sealed class HeadlessRun
{
    /// <summary>Often enough that a key press shows at once.</summary>
    public const int TicksPerSecond = 30;

    public const double TickSeconds = 1.0 / TicksPerSecond;

    /// <summary>10 s between fingerprints, so that a replay that goes wrong shows about when it did.</summary>
    public const int TicksPerFingerprint = 10 * TicksPerSecond;

    private static readonly TaxStatus Tax = new();

    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly IReadOnlyList<RunFloor> _floors;
    private readonly List<PlayerAction> _actions = [];
    private readonly List<string> _fingerprints = [];

    /// <summary>Starts a new game and a run in it.</summary>
    public HeadlessRun(CatalogBundle catalog, Tuning tuning, RunSetup setup)
        : this(catalog, tuning, NewGame(catalog, tuning, setup))
    {
    }

    /// <summary>Plays on from the run under way in a game, which may be a loaded one.</summary>
    public HeadlessRun(CatalogBundle catalog, Tuning tuning, Campaign campaign)
    {
        _catalog = catalog;
        _tuning = tuning;
        Campaign = campaign;
        Start = campaign.ToState();
        var run = campaign.Run ?? throw new ArgumentException("The goblin is at home.", nameof(campaign));
        Goblin = run.Goblin;
        _floors = new RunGenerator(catalog, tuning).Generate(catalog.ThemeOf(run.Floor)!, run.Seed, run.StartHeat);
        Enter(run.Floor);
    }

    /// <summary>The game as it was when the recording began.</summary>
    public CampaignState Start { get; }

    public GoblinVariantId Goblin { get; }

    public Campaign Campaign { get; }

    public RunFloor Floor { get; private set; } = null!;

    /// <summary>The floor being played. Change it only through <see cref="Do"/>.</summary>
    public FloorPlay Play { get; private set; } = null!;

    /// <summary>Null until the run is over.</summary>
    public RunResult? Result { get; private set; }

    /// <summary>Time played over all floors, in ticks.</summary>
    public int Ticks { get; private set; }

    /// <summary>One for every 10 s played and one for the end. Each also depends on all before it.</summary>
    public IReadOnlyList<string> Fingerprints => _fingerprints.AsReadOnly();

    public Replay ToReplay() => new(Replay.CurrentVersion, Start, [.. _actions], [.. _fingerprints]);

    /// <returns>False when the game refused the action. The run then goes on unchanged.</returns>
    public bool Do(PlayerAction action)
    {
        if (Result is not null)
        {
            throw new InvalidOperationException("This run is over.");
        }

        Record(action);
        var goblin = Play.Goblin;
        switch (action)
        {
            case Go go:
                Move(go);
                return true;
            case PickUp pick:
                return goblin.PickUp(pick.Item, pick.Area, new GridPoint(pick.X, pick.Y), pick.Rotation);
            case PickUpOnto pick:
                return goblin.PickUpOnto(pick.Item, pick.Into);
            case Drop drop:
                return Play.Drop(drop.Item) == SackResult.OK;
            case Rearrange move:
                return EndIfCaught(Play.Rearrange(
                    move.Item, move.Area, new GridPoint(move.X, move.Y), move.Rotation) == SackResult.OK);
            case Flip flip:
                return EndIfCaught(Play.Flip(flip.Item) == SackResult.OK);
            case Merge merge:
                return Campaign.Run!.Merge(merge.From, merge.Into) == SackResult.OK;
            case OpenPassage open:
                return goblin.Open(open.Method);
            case MendSack:
                return goblin.MendSack();
            case Consume consume:
                return goblin.Consume(consume.Item);
            case Use use:
                return Play.Supplies.Use(use.Item, new WorldPoint(use.X, use.Y));
            case UseOn use:
                return Play.Supplies.UseOn(use.Item, use.Target);
            case CastHex hex:
                return Play.Supplies.CastHex(hex.Item, hex.Kind);
            case Stab:
                return Play.Stab() is not null;
            case Steal:
                return Play.Tricks.Steal();
            case SnuffLight:
                return Play.Tricks.SnuffLight() is not null;
            case PlayDead:
                return goblin.PlayDead();
            case Crush crush:
                return Play.Tricks.Crush(crush.Item);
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
                throw new ArgumentOutOfRangeException(nameof(action), action, null);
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

    /// <summary>Joins equal moves in a row into one.</summary>
    private void Record(PlayerAction action)
    {
        if (action is Go go && _actions is [.., Go last] && last with { Ticks = go.Ticks } == go)
        {
            _actions[^1] = last with { Ticks = last.Ticks + go.Ticks };
            return;
        }

        _actions.Add(action);
    }

    private void Move(Go go)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(go.Ticks);
        for (var i = 0; i < go.Ticks && Result is null; i++)
        {
            Play.Step(TickSeconds, new GoblinInput(go.X, go.Y, go.Stance));
            Ticks++;
            if (Play.Caught is not null)
            {
                End(Play.Caught);
            }
            else if (Ticks % TicksPerFingerprint == 0)
            {
                TakeFingerprint();
            }
        }
    }

    private bool EndIfCaught(bool done)
    {
        if (Play.Caught is { } caught)
        {
            End(caught);
        }

        return done;
    }

    private bool LeaveFloor(FloorExit exit)
    {
        if (!Play.Goblin.CanLeave(exit))
        {
            return false;
        }

        if (Play.Goblin.Leave(exit, Tax) is { } result)
        {
            End(result);
        }
        else
        {
            Enter(Campaign.Run!.Floor);
        }

        return true;
    }

    private void Enter(int number)
    {
        Floor = _floors.Single(floor => floor.Dungeon.FloorNumber == number);
        Play = new FloorPlay(Campaign, Floor, _catalog, _tuning, Tax);
    }

    private void End(RunResult result)
    {
        Result = result;
        TakeFingerprint();
    }

    private void TakeFingerprint() =>
        _fingerprints.Add(Fingerprint.Of(_fingerprints.LastOrDefault(""), Campaign, Play, Ticks));
}
