using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>A stash item that lies in the False Vault as bait.</summary>
public sealed record BaitSpot(string InstanceId, GridPoint Tile);

/// <param name="Place">An index in <see cref="RaidRules.Places"/>.</param>
/// <param name="WithGold">Pays gold instead of the trap's part.</param>
public sealed record TrapOrder(int Place, RaidTrapKind Kind, bool WithGold = false);

/// <summary>What the player prepares before the raiders come in.</summary>
public sealed record RaidSetup(GoblinVariantId Goblin)
{
    /// <summary>Supplies for the goblin's sack. They come back if it does not use them.</summary>
    public IReadOnlyList<PackedLoot> Pack { get; init; } = [];

    public IReadOnlyList<TrapOrder> Traps { get; init; } = [];

    public IReadOnlyList<BaitSpot> Bait { get; init; } = [];

    /// <summary>Stash items for the lockbox, which raiders never open.</summary>
    public IReadOnlyList<string> Locked { get; init; } = [];

    public int LockedGold { get; init; }
}

/// <summary>Why a trap was set or not. When it was not, nothing is paid.</summary>
public enum TrapResult
{
    OK, PLACE_TAKEN, WRONG_ZONE, NO_PART, NOT_ENOUGH_GOLD, NO_BAIT, BARNABY_PLAYED, NOT_AT_A_ROPE,

    /// <summary>The raiders have already opened the decoy chests that Barnaby hides among.</summary>
    TOO_LATE,
}

/// <param name="LostBait">Bait that raiders carried out.</param>
/// <param name="Stolen">Taken from the True Hoard.</param>
/// <param name="StolenGold">Taken from the purse.</param>
/// <param name="Gear">Left behind by fallen raiders, now on the shelves.</param>
public sealed record RaidResult(
    RaidOutcome Outcome,
    IReadOnlyList<ItemInstance> LostBait,
    IReadOnlyList<ItemInstance> Stolen,
    int StolenGold,
    IReadOnlyList<ItemInstance> Gear);

/// <content>
/// PROPOSED: raids on the stash. At full Heat heroes come for their loot, and what they carry out of the burrow
/// decides how the raid ends.
/// </content>
public sealed partial class Campaign
{
    private readonly RaidRules _raids;

    /// <summary>True when heroes stand at the door, and the next thing to do is to prepare for them.</summary>
    public bool RaidIsDue => Run is null && Raid is null && Heat >= _tuning.Value("heat.max");

    /// <summary>Null when no raid is under way.</summary>
    public Raid? Raid { get; private set; }

    /// <summary>The level of the next raiders. Every Total Repel raises it.</summary>
    public int RaidLevel { get; private set; }

    /// <summary>Raids that are over, whatever their ending.</summary>
    public int RaidsSurvived { get; private set; }

    /// <summary>Trips without tax that are still to come after a Total Repel.</summary>
    public int TaxFreeTrips { get; private set; }

    /// <summary>
    /// True from a Total Repel until the first trip that is taxed again begins, so that loot from the last tax-free trip
    /// can be sold without tax too.
    /// </summary>
    public bool TaxFree { get; private set; }

    /// <summary>What a trap costs now without its part.</summary>
    public int TrapGold => _raids.TrapGold(DeepestTheme);

    /// <summary>Lets the raiders in. The goblin defends with full health.</summary>
    /// <param name="seed">Use a fresh seed for every raid.</param>
    /// <exception cref="ArgumentException">Something in the setup is not possible. Nothing changes.</exception>
    public Raid StartRaid(RaidSetup setup, long seed)
    {
        if (!RaidIsDue)
        {
            throw new InvalidOperationException("No raid is due.");
        }

        string[] used = [.. setup.Locked, .. setup.Bait.Select(bait => bait.InstanceId), .. setup.Pack.Select(pack => pack.InstanceId)];
        if (used.Distinct().Count() != used.Length || Array.Find(used, id => !_stash.Exists(item => item.InstanceId == id)) is not null)
        {
            throw new ArgumentException("Something is not in the stash, or used twice.", nameof(setup));
        }

        if (setup.LockedGold < 0 || setup.LockedGold > GoldGP ||
            !_raids.FitsLockbox(setup.Locked.Select(id => _catalog.Items[InStash(id).DefId]), setup.LockedGold))
        {
            throw new ArgumentException("This does not fit in the lockbox.", nameof(setup));
        }

        RequireUnlocked(setup.Goblin, nameof(setup));
        var goblin = _catalog.GoblinVariants[setup.Goblin];
        var perks = PerksOf(setup.Goblin);
        var sack = PackSack(goblin, perks, setup.Pack);
        DroppedItem[] bait = [.. setup.Bait.Select(spot => new DroppedItem(InStash(spot.InstanceId), spot.Tile))];
        var stash = _stash.Where(item => setup.Locked.Contains(item.InstanceId) || !used.Contains(item.InstanceId)).ToList();
        var (fight, gold) = (new RaidFight { Morale = _raids.StartMorale }, GoldGP);
        foreach (var order in setup.Traps)
        {
            var result = Arm(order, bait, setup.Locked, setup.LockedGold, stash, ref gold, ref fight);
            if (result != TrapResult.OK)
            {
                throw new ArgumentException($"{order.Kind} cannot be set: {result}.", nameof(setup));
            }
        }

        var worth = (int)Math.Round(stash.Where(item => !setup.Locked.Contains(item.InstanceId))
            .Concat(bait.Select(piece => piece.Item)).Sum(ValueOf)) + gold - setup.LockedGold;
        string[] packed = [.. sack.Items.Select(item => item.Instance.InstanceId)];
        var defender = new RunState(seed, Heat, 0, setup.Goblin, goblin.HpMax, false, [], packed, [], bait)
        {
            SackDurability = perks.NewSack,
            Perks = perks.Equipped,
        };
        var state = new RaidState(seed, RaidLevel, worth, _raids.Wants(worth, seed), defender)
        {
            Locked = [.. setup.Locked],
            LockedGold = setup.LockedGold,
            Fight = fight,
        };
        _stash.Clear();
        _stash.AddRange(stash);
        GoldGP = gold;
        Raid = new Raid(state, new Run(defender, goblin, sack, perks, OnChanged), OnChanged);
        OnChanged();
        return Raid;
    }

    /// <summary>Sets a trap during the raid, and pays for it.</summary>
    /// <returns>OK, or why nothing was set or paid.</returns>
    public TrapResult ArmTrap(TrapOrder order)
    {
        var raid = RequireRaid();
        var (fight, gold) = (raid.Fight, GoldGP);
        var result = Arm(order, raid.Defender.Dropped, raid.Locked, raid.LockedGold, _stash, ref gold, ref fight);
        if (result == TrapResult.OK)
        {
            GoldGP = gold;
            raid.Arm(fight);
            OnChanged();
        }

        return result;
    }

    /// <summary>Why a trap cannot be set now, or OK. It changes nothing.</summary>
    public TrapResult CanArmTrap(TrapOrder order)
    {
        var raid = RequireRaid();
        var (fight, gold) = (raid.Fight, GoldGP);
        return Arm(order, raid.Defender.Dropped, raid.Locked, raid.LockedGold, [.. _stash], ref gold, ref fight);
    }

    /// <summary>Ends the raid once every raider has fallen or left. What they carry decides the ending.</summary>
    public RaidResult FinishRaid()
    {
        var raid = RequireRaid();
        var raiders = raid.Defender.FloorNow?.Squads[0].Heroes ?? [];
        if (raiders.Count == 0 || raiders.Any(hero => hero is { Gone: false, Health: > 0 }))
        {
            throw new InvalidOperationException("There are still raiders in the burrow.");
        }

        var hoard = _stash.Where(item => !raid.Locked.Contains(item.InstanceId)).Select(ToLoot).ToArray();
        var escaped = raiders.Where(hero => hero.Gone).ToArray();
        ItemInstance[] lost = [.. escaped.SelectMany(hero => hero.Carried)];
        var thieves = hoard.Length > 0 || GoldGP > raid.LockedGold
            ? escaped.Count(hero => raid.Fight.Loaded.Contains(hero.Class))
            : 0;
        var outcome = thieves > 0 ? RaidOutcome.SANCTUM_BREACH : lost.Length > 0 ? RaidOutcome.SUCCESSFUL_CON : RaidOutcome.TOTAL_REPEL;

        IReadOnlyList<LootItem> stolen = [];
        var stolenGold = 0;
        if (thieves > 0)
        {
            (stolen, stolenGold) = _raids.Steal(hoard, _valuation.GrossGP, GoldGP - raid.LockedGold, thieves);
            _stash.RemoveAll(item => stolen.Any(loot => loot.Instance.InstanceId == item.InstanceId));
            GoldGP -= stolenGold;
        }

        // Whatever is left in the burrow goes back on the shelves.
        _stash.AddRange(raid.Defender.Dropped.Select(dropped => dropped.Item)
            .Concat(raid.Defender.Sack.Items.Select(item => item.Instance))
            .Select(item => item with { Placement = null, Wrap = null }));

        ItemInstance[] gear = [];
        if (outcome == RaidOutcome.TOTAL_REPEL)
        {
            gear = GearOf(raiders.Count(hero => !hero.Gone), raid);
            _stash.AddRange(gear);
            RaidLevel = Math.Min(RaidLevel + 1, _raids.MaxLevel);
            TaxFreeTrips = (int)_tuning.Value("raid.repel.taxFreeTrips");
            TaxFree = true;
        }

        Heat = _heat.AfterRaid(outcome);
        RaidsSurvived++;
        Unlock(GoblinUnlockKind.RAID_SURVIVAL);
        raid.Defender.End();
        Raid = null;
        OnChanged();
        return new RaidResult(outcome, lost, [.. stolen.Select(item => item.Instance)], stolenGold, gear);
    }

    private TrapResult Arm(
        TrapOrder order,
        IReadOnlyList<DroppedItem> bait,
        IReadOnlyList<string> locked,
        int lockedGold,
        List<ItemInstance> stash,
        ref int gold,
        ref RaidFight fight)
    {
        var (place, kind, withGold) = order;
        if (RaidRules.Places[place] != RaidRules.ZoneOf(kind))
        {
            return TrapResult.WRONG_ZONE;
        }

        if (fight.Traps[place] is not null)
        {
            return TrapResult.PLACE_TAKEN;
        }

        if (kind == RaidTrapKind.MIMIC_ROULETTE && fight.BarnabyPlayed)
        {
            return TrapResult.BARNABY_PLAYED;
        }

        var trap = new RaidTrap(kind);
        if (kind == RaidTrapKind.FOOLS_JACKPOT)
        {
            var taken = fight.Traps.Select(other => other?.BaitId).ToArray();
            if (bait.Where(piece => !taken.Contains(piece.Item.InstanceId)).MaxBy(piece => ValueOf(piece.Item)) is not { } best)
            {
                return TrapResult.NO_BAIT;
            }

            trap = trap with { BaitId = best.Item.InstanceId, SmashesBait = !withGold };
        }

        if (withGold)
        {
            if (gold - lockedGold < TrapGold)
            {
                return TrapResult.NOT_ENOUGH_GOLD;
            }

            gold -= TrapGold;
        }
        else if (kind != RaidTrapKind.FOOLS_JACKPOT)
        {
            var part = stash.Where(item => !locked.Contains(item.InstanceId) && RaidRules.IsPart(kind, ToLoot(item))).MinBy(ValueOf);
            if (part is null)
            {
                return TrapResult.NO_PART;
            }

            stash.Remove(part);
        }

        fight = fight with
        {
            Traps = [.. fight.Traps.Select((other, index) => index == place ? trap : other)],
            BarnabyPlayed = fight.BarnabyPlayed || kind == RaidTrapKind.MIMIC_ROULETTE,
        };
        return TrapResult.OK;
    }

    private ItemInstance[] GearOf(int fallen, Raid raid)
    {
        ItemDef[] gear = [.. _catalog.Items.Values
            .Where(item => item.Category is ItemCategory.A or ItemCategory.B && item.Tier == RaidRules.GearTier(raid.Level))
            .OrderBy(item => item.Id, StringComparer.Ordinal)];
        new RandomStream(raid.Seed, "raid.gear").Shuffle(gear);
        return [.. gear.Take(fallen).Select(item => new ItemInstance($"stash{_nextItemNumber++}", item.Id))];
    }

    private double ValueOf(ItemInstance item) => _valuation.GrossGP(ToLoot(item));

    private ItemInstance InStash(string id) => _stash.First(item => item.InstanceId == id);

    private Raid RequireRaid() => Raid ?? throw new InvalidOperationException("No raid is under way.");
}
