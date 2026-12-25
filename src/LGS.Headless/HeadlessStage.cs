using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.ProcGen;

namespace LGS.Headless;

/// <summary>
/// Something played with no screen, in fixed ticks: a trip or a raid. Every action goes through <see cref="Do"/>, which
/// records it, so that it can be turned into a <see cref="Replay"/>.
/// </summary>
public abstract class HeadlessStage
{
    /// <summary>Often enough that a key press shows at once.</summary>
    public const int TicksPerSecond = 30;

    public const double TickSeconds = 1.0 / TicksPerSecond;

    /// <summary>10 s between fingerprints, so that a replay that goes wrong shows about when it did.</summary>
    public const int TicksPerFingerprint = 10 * TicksPerSecond;

    private readonly List<PlayerAction> _actions = [];
    private readonly List<string> _fingerprints = [];

    private protected HeadlessStage(Campaign campaign)
    {
        Campaign = campaign;
        Start = campaign.ToState();
    }

    /// <summary>The game as it was when the recording began.</summary>
    public CampaignState Start { get; }

    public Campaign Campaign { get; }

    public abstract GoblinVariantId Goblin { get; }

    public abstract RunFloor Floor { get; }

    /// <summary>What is being played. Change it only through <see cref="Do"/>.</summary>
    public abstract IGoblinPlay Play { get; }

    /// <summary>The goblin's sack, health and perks, or null once it is home from a run.</summary>
    public abstract Run? Trip { get; }

    public abstract bool IsOver { get; }

    /// <summary>Time played, in ticks.</summary>
    public int Ticks { get; private set; }

    /// <summary>One for every 10 s played and one for the end. Each also depends on all before it.</summary>
    public IReadOnlyList<string> Fingerprints => _fingerprints.AsReadOnly();

    /// <summary>Plays on from the raid or the run under way in a game, which may be a loaded one.</summary>
    public static HeadlessStage Open(CatalogBundle catalog, Tuning tuning, Campaign campaign) => campaign.Raid is null
        ? new HeadlessRun(catalog, tuning, campaign)
        : new HeadlessRaid(catalog, tuning, campaign);

    public Replay ToReplay() => new(Replay.CurrentVersion, Start, [.. _actions], [.. _fingerprints]);

    /// <returns>False when the game refused the action. It then goes on unchanged.</returns>
    public bool Do(PlayerAction action)
    {
        if (IsOver)
        {
            throw new InvalidOperationException("This is over.");
        }

        Record(action);
        if (action is Go go)
        {
            return Move(go);
        }

        var done = Act(action);
        if (IsOver)
        {
            TakeFingerprint();
        }

        return done;
    }

    /// <summary>False while nothing can move, because the player has something to choose first.</summary>
    private protected virtual bool TimePasses => true;

    /// <summary>Moves time forward by one tick.</summary>
    private protected abstract void Step(GoblinInput input);

    /// <summary>Does everything except moving.</summary>
    private protected virtual bool Act(PlayerAction action)
    {
        var goblin = Play.Goblin;
        return action switch
        {
            PickUp pick => goblin.PickUp(pick.Item, pick.Area, new GridPoint(pick.X, pick.Y), pick.Rotation),
            PickUpOnto pick => goblin.PickUpOnto(pick.Item, pick.Into),
            Drop drop => Play.Drop(drop.Item) == SackResult.OK,
            Rearrange move => Play.Rearrange(move.Item, move.Area, new GridPoint(move.X, move.Y), move.Rotation) == SackResult.OK,
            Flip flip => Play.Flip(flip.Item) == SackResult.OK,
            Merge merge => Trip!.Merge(merge.From, merge.Into) == SackResult.OK,
            MendSack => goblin.MendSack(),
            Consume consume => goblin.Consume(consume.Item),
            Use use => Play.Supplies.Use(use.Item, new WorldPoint(use.X, use.Y)),
            ThrowJunk junk => Play.Supplies.ThrowJunk(junk.Item, new WorldPoint(junk.X, junk.Y)),
            UseOn use => Play.Supplies.UseOn(use.Item, use.Target),
            CastHex hex => Play.Supplies.CastHex(hex.Item, hex.Kind),
            Stab => Play.Stab() is not null,
            Strike => Play.Moves.Strike(),
            Steal => Play.Tricks.Steal(),
            SnuffLight => Play.Tricks.SnuffLight() is not null,
            PlayDead => goblin.PlayDead(),
            Crush crush => Play.Tricks.Crush(crush.Item),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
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

    private bool Move(Go go)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(go.Ticks);
        if (!TimePasses)
        {
            return false;
        }

        for (var i = 0; i < go.Ticks && !IsOver; i++)
        {
            Step(new GoblinInput(go.X, go.Y, go.Stance));
            Ticks++;
            if (IsOver || Ticks % TicksPerFingerprint == 0)
            {
                TakeFingerprint();
            }
        }

        return true;
    }

    private void TakeFingerprint() =>
        _fingerprints.Add(Fingerprint.Of(_fingerprints.LastOrDefault(""), Campaign, Play, Ticks));
}
