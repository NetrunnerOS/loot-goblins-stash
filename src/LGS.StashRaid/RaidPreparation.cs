using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.StashRaid;

/// <summary>Where a stash item spends the raid.</summary>
public enum StashUse { SHELF, BAIT, LOCKBOX, SACK }

/// <summary>
/// What the player has chosen so far before a raid. Every choice is checked at once, so the raid can start at any time
/// with <see cref="Setup"/>.
/// </summary>
public sealed class RaidPreparation
{
    private readonly Campaign _campaign;
    private readonly CatalogBundle _catalog;
    private readonly RaidRules _rules;
    private readonly ValuationRules _valuation;
    private readonly Dictionary<string, StashUse> _uses = [];

    /// <summary>In the order they were chosen, so that a new trap never takes the part of one that is there.</summary>
    private readonly List<TrapOrder> _traps = [];

    /// <param name="like">Choices to make again, as far as they are still possible.</param>
    public RaidPreparation(
        Campaign campaign, CatalogBundle catalog, Tuning tuning, GoblinVariantId goblin, RaidPreparation? like = null)
    {
        _campaign = campaign;
        _catalog = catalog;
        _rules = new RaidRules(tuning);
        _valuation = new ValuationRules(tuning);
        Goblin = goblin;
        if (like is null)
        {
            return;
        }

        foreach (var (id, use) in like._uses.Where(entry => campaign.Stash.Any(item => item.InstanceId == entry.Key)))
        {
            Put(id, use);
        }

        LockGold(like.LockedGold);
        _traps.AddRange(like._traps.Where(trap => RaidRules.IsBuilt(trap.Place, campaign.BurrowLevel)));
        DropUnpaidTraps();
    }

    public GoblinVariantId Goblin { get; private set; }

    public int LockedGold { get; private set; }

    /// <summary>Traps that the last choice left without their part, gold or bait. They are no longer set.</summary>
    public IReadOnlyList<RaidTrapKind> JustDropped { get; private set; } = [];

    public int LockboxSquares => _rules.LockboxSquares(_campaign.BurrowLevel);

    public int SquaresUsed => _rules.SquaresUsed(With(StashUse.LOCKBOX).Select(item => _catalog.Items[item.DefId]), LockedGold);

    public RaidSetup Setup => SetupWith(_traps);

    public RaidForecast Forecast => _campaign.Forecast(Setup);

    public StashUse UseOf(string instanceId) => _uses.GetValueOrDefault(instanceId);

    public TrapOrder? TrapAt(int place) => _traps.Find(trap => trap.Place == place);

    /// <summary>Chooses what a stash item is for.</summary>
    /// <returns>False when there is no room for it. Nothing changes then.</returns>
    public bool Put(string instanceId, StashUse use)
    {
        if (_campaign.Stash.All(item => item.InstanceId != instanceId))
        {
            throw new ArgumentException($"Instance '{instanceId}' is not in the stash.", nameof(instanceId));
        }

        var before = UseOf(instanceId);
        _uses[instanceId] = use;
        if (SquaresUsed > LockboxSquares || Pack() is null)
        {
            _uses[instanceId] = before;
            JustDropped = [];
            return false;
        }

        DropUnpaidTraps();
        return true;
    }

    /// <summary>Another goblin defends.</summary>
    /// <returns>False when the pack does not fit in its sack, and went back on the shelves.</returns>
    public bool Choose(GoblinVariantId goblin)
    {
        Goblin = goblin;
        var fits = Pack() is not null;
        if (!fits)
        {
            foreach (var item in With(StashUse.SACK))
            {
                _uses[item.InstanceId] = StashUse.SHELF;
            }
        }

        DropUnpaidTraps();
        return fits;
    }

    /// <summary>Puts this much gold in the lockbox, or as much as there is.</summary>
    /// <returns>False when there is no room for it. Nothing changes then.</returns>
    public bool LockGold(int gold)
    {
        var before = LockedGold;
        LockedGold = Math.Clamp(gold, 0, _campaign.GoldGP);
        if (SquaresUsed > LockboxSquares)
        {
            LockedGold = before;
            JustDropped = [];
            return false;
        }

        DropUnpaidTraps();
        return true;
    }

    /// <summary>Whether a trap could be set at a place, instead of what is there now.</summary>
    /// <returns>OK, or why not.</returns>
    public TrapResult CanSet(TrapOrder order) =>
        _campaign.Forecast(SetupWith([.. _traps.Where(trap => trap.Place != order.Place), order])).Traps[^1];

    /// <summary>Goes on to the next way to have a trap at a place: paid with its part, with gold, and no trap.</summary>
    /// <returns>OK, or why this trap cannot be set. Nothing changes then.</returns>
    public TrapResult Switch(int place, RaidTrapKind kind)
    {
        JustDropped = [];
        var now = TrapAt(place);
        var isThere = now?.Kind == kind;
        var why = TrapResult.OK;
        foreach (var withGold in !isThere ? [false, true] : now!.WithGold ? Array.Empty<bool>() : [true])
        {
            var order = new TrapOrder(place, kind, withGold);
            why = CanSet(order);
            if (why == TrapResult.OK)
            {
                _traps.RemoveAll(trap => trap.Place == place);
                _traps.Add(order);
                return TrapResult.OK;
            }
        }

        if (!isThere)
        {
            return why;
        }

        _traps.RemoveAll(trap => trap.Place == place);
        return TrapResult.OK;
    }

    private void DropUnpaidTraps()
    {
        var dropped = new List<RaidTrapKind>();
        while (Forecast.Traps.Index().FirstOrDefault(trap => trap.Item != TrapResult.OK) is { Item: not TrapResult.OK } bad)
        {
            dropped.Add(_traps[bad.Index].Kind);
            _traps.RemoveAt(bad.Index);
        }

        JustDropped = dropped;
    }

    private RaidSetup SetupWith(IReadOnlyList<TrapOrder> traps) => new(Goblin)
    {
        Pack = Pack()!,
        Traps = [.. traps],
        // The best pieces lie where the traps reach.
        Bait = Burrow.LayOut(With(StashUse.BAIT)
            .OrderByDescending(item => _valuation.GrossGP(new LootItem(_catalog.Items[item.DefId], item)))
            .Select(item => item.InstanceId)),
        Locked = [.. With(StashUse.LOCKBOX).Select(item => item.InstanceId)],
        LockedGold = LockedGold,
    };

    private IReadOnlyList<PackedLoot>? Pack() =>
        _campaign.FindRoom(Goblin, With(StashUse.SACK).Select(item => item.InstanceId));

    private ItemInstance[] With(StashUse use) => [.. _campaign.Stash.Where(item => UseOf(item.InstanceId) == use)];
}
