using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>PROPOSED numbers of a stash raid: traps, morale, greed, the lockbox and what a breach costs.</summary>
public sealed class RaidRules
{
    /// <summary>Raiders take an item with this ref first, whatever it is worth.</summary>
    public const string PriorityTargetRef = "raid:priority-target";

    /// <summary>A burrow with every upgrade.</summary>
    public const int TopBurrowLevel = (int)BurrowUpgrade.MEANER_TRAPS;

    /// <summary>The zone of each trap place. The last one comes with an upgrade, though raiders reach it first.</summary>
    public static readonly IReadOnlyList<RaidZone> Places =
        [RaidZone.MUD_CHUTE, RaidZone.FALSE_VAULT, RaidZone.FALSE_VAULT, RaidZone.MUD_CHUTE];

    private const int UpgradePlace = 3;

    // Keeps rounding from pushing an exact fit over the edge.
    private const double Tolerance = 1e-6;

    private const string OozeJarId = "108";

    private readonly Tuning _tuning;

    public RaidRules(Tuning tuning) => _tuning = tuning;

    public int MaxLevel => (int)_tuning.Value("raid.maxLevel");

    public double StartMorale => _tuning.Value("raid.morale.start");

    public static RaidZone ZoneOf(RaidTrapKind kind) => kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG or RaidTrapKind.OOZE_GRATE or RaidTrapKind.RUST_AND_RUIN => RaidZone.MUD_CHUTE,
        RaidTrapKind.FOOLS_JACKPOT or RaidTrapKind.MIMIC_ROULETTE or RaidTrapKind.ROOK_NEST_CHANDELIER => RaidZone.FALSE_VAULT,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>False for a trap place that an upgrade has yet to add.</summary>
    public static bool IsBuilt(int place, int burrowLevel) => place != UpgradePlace || Has(burrowLevel, BurrowUpgrade.SECOND_CHUTE_TRAP);

    public int UpgradeCogs(BurrowUpgrade upgrade) => (int)_tuning.Value(upgrade switch
    {
        BurrowUpgrade.OILED_ROPES => "burrow.ropes.cogs",
        BurrowUpgrade.BIGGER_LOCKBOX => "burrow.lockbox.cogs",
        BurrowUpgrade.SECOND_CHUTE_TRAP => "burrow.chute.cogs",
        BurrowUpgrade.MEANER_TRAPS => "burrow.meaner.cogs",
        _ => throw new ArgumentOutOfRangeException(nameof(upgrade), upgrade, null),
    });

    /// <summary>How long the goblin takes to set a trap during a raid.</summary>
    public double SetSeconds(int burrowLevel) =>
        _tuning.Value(Has(burrowLevel, BurrowUpgrade.OILED_ROPES) ? "burrow.ropes.setSeconds" : "raid.trap.setSeconds");

    public int LockboxSquares(int burrowLevel) =>
        (int)_tuning.Value(Has(burrowLevel, BurrowUpgrade.BIGGER_LOCKBOX) ? "burrow.lockbox.squares" : "raid.lockbox.squares");

    /// <summary>False for traps that raiders set off themselves.</summary>
    public static bool HasRope(RaidTrapKind kind) => kind is not (RaidTrapKind.FOOLS_JACKPOT or RaidTrapKind.MIMIC_ROULETTE);

    /// <summary>True when an item from the stash can pay for a trap. A Fool's Jackpot takes bait instead.</summary>
    public static bool IsPart(RaidTrapKind kind, LootItem item) => kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG => item.Def.Id == SupplyIds.BatGrease,
        RaidTrapKind.OOZE_GRATE => item.Def.Id == OozeJarId,
        RaidTrapKind.RUST_AND_RUIN => item.Def.Id == SupplyIds.LockAcid,
        RaidTrapKind.MIMIC_ROULETTE => CurseRules.IsCursed(item.Def, item.Instance),
        RaidTrapKind.ROOK_NEST_CHANDELIER => item.Def.Id == TreasureIds.GoldTeeth,
        _ => false,
    };

    /// <summary>The gold price of a trap without its part.</summary>
    /// <param name="deepestTheme">From <see cref="Campaign.DeepestTheme"/>.</param>
    public int TrapGold(int deepestTheme) => (int)_tuning.Value("raid.trap.goldPerTheme") * deepestTheme;

    public int TrapDamage(RaidTrapKind kind, bool corroded)
    {
        var damage = kind switch
        {
            RaidTrapKind.CRISPY_BOOTLEG => _tuning.Value("raid.bootleg.damage"),
            RaidTrapKind.OOZE_GRATE => _tuning.Value("raid.ooze.damage"),
            RaidTrapKind.FOOLS_JACKPOT => _tuning.Value("raid.jackpot.damage"),
            _ => 0,
        };
        return (int)Math.Round(damage * (corroded ? _tuning.Value("raid.ooze.laterDamageMult") : 1), MidpointRounding.AwayFromZero);
    }

    /// <summary>Morale lost when a trap goes off. A hero who holds loot is harder to scare.</summary>
    /// <param name="emptyHanded">Heroes it caught who hold nothing.</param>
    /// <param name="withLoot">Heroes it caught who hold bait or hoard loot.</param>
    /// <param name="sinceTrapSeconds">Time since the last trap, or null.</param>
    public double TrapMorale(
        RaidTrapKind kind, int level, int emptyHanded, int withLoot, double? sinceTrapSeconds, int burrowLevel = 0)
    {
        var perHero = _tuning.Value(kind switch
        {
            RaidTrapKind.CRISPY_BOOTLEG => "raid.bootleg.morale",
            RaidTrapKind.OOZE_GRATE => "raid.ooze.morale",
            RaidTrapKind.RUST_AND_RUIN => "raid.rust.morale",
            RaidTrapKind.FOOLS_JACKPOT => "raid.jackpot.morale",
            RaidTrapKind.MIMIC_ROULETTE => "raid.mimic.morale",
            _ => "raid.rooks.morale",
        });
        var chained = sinceTrapSeconds <= _tuning.Value("raid.morale.chainSeconds") + Tolerance;
        return perHero * Scared(emptyHanded, withLoot, level) * (chained ? _tuning.Value("raid.morale.chainMult") : 1) *
            (Has(burrowLevel, BurrowUpgrade.MEANER_TRAPS) ? _tuning.Value("burrow.meaner.moraleMult") : 1);
    }

    /// <summary>Morale lost to something the goblin throws or lays that blinds, trips or holds heroes.</summary>
    public double BombMorale(int level, int emptyHanded, int withLoot) =>
        _tuning.Value("raid.morale.perBombed") * Scared(emptyHanded, withLoot, level);

    public double FallenMorale(int level, int fallen) => _tuning.Value("raid.morale.perFallen") * fallen * Nerves(level);

    /// <summary>What sends the raiders home happy is somewhere in this range.</summary>
    public (int Min, int Max) WantsRange(int worthGP) => (
        (int)Math.Round(worthGP * _tuning.Value("raid.wants.minShare")), (int)Math.Round(worthGP * _tuning.Value("raid.wants.maxShare")));

    public int Wants(int worthGP, long seed)
    {
        var (min, max) = WantsRange(worthGP);
        return new RandomStream(seed, "raid.greed").Next(min, max);
    }

    /// <summary>The share of the True Hoard that is gone when this many raiders carry some of it out.</summary>
    public double BreachShare(int thieves)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(thieves, 1);
        return Math.Clamp(
            _tuning.Value("raid.breach.minShare") + (_tuning.Value("raid.breach.sharePerThief") * (thieves - 2)),
            _tuning.Value("raid.breach.minShare"),
            _tuning.Value("raid.breach.maxShare"));
    }

    /// <summary>
    /// Picks what is gone after a breach: a priority target first, then the most valuable things that still fit in the
    /// share, and gold for the rest.
    /// </summary>
    /// <param name="valueOf">What an item is worth.</param>
    /// <param name="gold">Gold that is not in the lockbox.</param>
    public (IReadOnlyList<LootItem> Items, int Gold) Steal(
        IReadOnlyCollection<LootItem> hoard, Func<LootItem, double> valueOf, int gold, int thieves)
    {
        var left = (hoard.Sum(valueOf) + gold) * BreachShare(thieves);
        var stolen = new List<LootItem>();
        foreach (var item in hoard.OrderByDescending(IsPriority).ThenByDescending(valueOf)
            .ThenBy(item => item.Instance.InstanceId, StringComparer.Ordinal))
        {
            if (IsPriority(item) || valueOf(item) <= left + Tolerance)
            {
                stolen.Add(item);
                left = Math.Max(0, left - valueOf(item));
            }
        }

        return (stolen, Math.Min(gold, (int)Math.Floor(left + Tolerance)));

        static bool IsPriority(LootItem item) => item.Def.SpecialRefs?.Contains(PriorityTargetRef) == true;
    }

    /// <summary>True when items and gold fit in the lockbox together.</summary>
    public bool FitsLockbox(IEnumerable<ItemDef> items, int gold, int burrowLevel = 0) =>
        SquaresUsed(items, gold) <= LockboxSquares(burrowLevel);

    /// <summary>The lockbox squares that items and gold take up.</summary>
    public int SquaresUsed(IEnumerable<ItemDef> items, int gold) =>
        items.Sum(item => item.Footprint.Cells) + (int)Math.Ceiling(gold / _tuning.Value("raid.lockbox.goldPerSquare"));

    /// <summary>Raiders of a higher level wear better gear.</summary>
    public static ItemTier GearTier(int level) => level >= 5 ? ItemTier.T4 : level >= 3 ? ItemTier.T3 : ItemTier.T2;

    private static bool Has(int burrowLevel, BurrowUpgrade upgrade) => burrowLevel >= (int)upgrade;

    private double Scared(int emptyHanded, int withLoot, int level) =>
        (emptyHanded + (withLoot * _tuning.Value("raid.morale.withLootMult"))) * Nerves(level);

    private double Nerves(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        return Math.Max(0, 1 - (_tuning.Value("raid.morale.perLevel") * (level - 1)));
    }
}
