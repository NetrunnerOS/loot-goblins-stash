using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>
/// What one goblin's starting perk, equipped perks and tricks change, as plain numbers. A goblin without any gets the
/// ordinary ones, so nobody else has to know which perk or trick does what.
/// </summary>
public sealed class GoblinPerks
{
    private readonly GoblinVariantDef _goblin;
    private readonly Tuning _tuning;
    private readonly PerkEffect[] _effects;
    private readonly int[] _active;

    /// <param name="equipped">Without the starting perk. Check it with <see cref="PerkLoadoutValidator"/> first.</param>
    /// <param name="tricks">What the goblin has picked on this trip.</param>
    public GoblinPerks(
        GoblinVariantDef goblin,
        IEnumerable<int> equipped,
        IReadOnlyDictionary<int, PerkDef> perks,
        Tuning tuning,
        IEnumerable<TrickId>? tricks = null)
    {
        _goblin = goblin;
        _tuning = tuning;
        Equipped = [.. equipped];
        Tricks = [.. tricks ?? []];
        _active = [.. Equipped.Union(Tricks.Select(trick => TrickRules.Of(trick).PerkId).OfType<int>())];
        _effects = [.. _active.Prepend(goblin.InnatePerkId).SelectMany(id => perks[id].Effects)];
    }

    /// <summary>Perks in a slot. A trick can bring another one along for the trip, see <see cref="Has(int)"/>.</summary>
    public IReadOnlyList<int> Equipped { get; }

    /// <summary>In the order they were picked. Always empty at home and in raids.</summary>
    public IReadOnlyList<TrickId> Tricks { get; }

    public int HpMax => Has(TrickId.PAPER_SKIN)
        ? (int)Math.Ceiling(_goblin.HpMax * _tuning.Value("trick.paperSkin.healthMult"))
        : _goblin.HpMax;

    public double SafeLoadKg => _goblin.SafeLoadKg * (Has(TrickId.STRONG_BACK) ? _tuning.Value("trick.strongBack.safeLoadMult") : 1);

    /// <summary>True for a goblin that a load over the safe one neither slows nor tires, and whose sack then holds.</summary>
    public bool CarriesAnything => Has(TrickId.BOTTOMLESS);

    /// <summary>What new loot is worth once it is home, compared with its ordinary value.</summary>
    public double LootWorthMult => Has(TrickId.PAPER_SKIN) ? _tuning.Value("trick.paperSkin.worthMult") : 1;

    /// <summary>How fast it moves in any stance.</summary>
    public double SpeedMult => Has(TrickId.QUICK_FEET) ? _tuning.Value("trick.quickFeet.speedMult") : 1;

    /// <summary>How far away it is heard, whatever it does.</summary>
    public double NoiseMult => (Has(TrickId.QUICK_FEET) ? _tuning.Value("trick.quickFeet.noiseMult") : 1) *
        (Has(TrickId.BOTTOMLESS) ? _tuning.Value("trick.bottomless.noiseMult") : 1);

    /// <summary>What <see cref="TrickId.SLIPPERY"/> leaves the goblin.</summary>
    public int SlipperyHealth => Math.Min(HpMax, (int)_tuning.Value("trick.slippery.health"));

    public double SprintDrainMult => Has(TrickId.STRONG_BACK) ? _tuning.Value("trick.strongBack.sprintDrainMult") : 1;

    /// <summary>The <see cref="Run.SackDurability"/> of a sack with no wear. 1 is a standard one.</summary>
    public double NewSack => _effects.OfType<SetMaxSackDurabilityEffect>().Select(effect => effect.Value).DefaultIfEmpty(1).Max();

    /// <summary>The load above which the sack can tear, or null for the ordinary one.</summary>
    public double? TearThresholdL => _effects.OfType<ShiftTearThresholdEffect>().Select(effect => (double?)effect.ToL).Max();

    public GridFootprint SecretPocket => _effects.OfType<SecretPocketGridEffect>()
        .Select(effect => new GridFootprint(effect.Cols, effect.Rows)).LastOrDefault(_goblin.SecretPocket);

    /// <summary>What metal packed next to cloth weighs, as a share of its weight. Weapons, armour and treasure that clink are metal.</summary>
    public double PaddedMetalMult => Has(PerkIds.PackRatGeometry) ? _tuning.Value("perk.packRat.weightMult") : 1;

    public double CrouchSpeedMult => _effects.OfType<MoveSpeedMultiplierEffect>()
        .Where(effect => effect.Mode == MoveMode.CROUCH).Aggregate(1.0, (all, effect) => all * effect.Value);

    public double VentSpeedMult => Has(PerkIds.VentGremlin) ? _tuning.Value("perk.vent.speedMult") : 1;

    /// <summary>How much faster the goblin is for the loot it carries.</summary>
    /// <param name="netGP">Value of everything in the sack, after tax.</param>
    public double GreedSpeedMult(int netGP) => Has(PerkIds.GreedMomentum)
        ? 1 + Math.Min(_tuning.Value("perk.greed.speedMax"), netGP / 100 * _tuning.Value("perk.greed.speedPer100GP"))
        : 1;

    /// <summary>Time to strip a body, as a share of the ordinary time.</summary>
    public double StripTimeMult => _effects.OfType<StripTimeMultiplierEffect>().Aggregate(1.0, (all, effect) => all * effect.Value);

    /// <summary>How fast heroes notice the goblin when it is crouched and still outside bright light.</summary>
    public double ShadowSightMult => _effects.OfType<VisionDetectionMultiplierEffect>()
        .Aggregate(1.0, (all, effect) => all * effect.Value);

    /// <summary>Time until a called dumbwaiter arrives.</summary>
    public double CallSeconds => _tuning.Value(Has(PerkIds.DumbwaiterOverdrive) ? "perk.overdrive.callSeconds" : "exit.callSeconds");

    /// <summary>How far away the dumbwaiter's bell is heard.</summary>
    public double BellM =>
        _tuning.Value("exit.bellM") * (Has(PerkIds.DumbwaiterOverdrive) ? _tuning.Value("perk.overdrive.bellMult") : 1);

    /// <summary>How many things Barnaby has for sale.</summary>
    public int ShopStock =>
        (int)(_tuning.Value("barnaby.stock") + (Has(PerkIds.BarnabysChum) ? _tuning.Value("perk.chum.extraStock") : 0));

    /// <summary>Barnaby's credit for cursed things, compared with the ordinary amount.</summary>
    public double CursedCreditMult => Has(PerkIds.BarnabysChum) ? _tuning.Value("perk.chum.creditMult") : 1;

    /// <summary>How fast time runs for the curses the goblin carries.</summary>
    public double CursePace => Has(PerkIds.CurseCallous) ? _tuning.Value("perk.callous.pace") : 1;

    /// <summary>Health a curse really takes: at least 1, or nothing with <see cref="TrickId.CURSE_LOVER"/>.</summary>
    public double CurseDamage(double damage) => Has(TrickId.CURSE_LOVER) ? 0
        : Has(PerkIds.CurseCallous) ? Math.Max(1, Math.Floor(damage * _tuning.Value("perk.callous.damageMult")))
        : damage;

    /// <summary>How much faster the goblin is for the cursed things it carries.</summary>
    public double CursedSpeedMult(int cursedThings) => Has(TrickId.CURSE_LOVER)
        ? 1 + Math.Min(_tuning.Value("trick.curseLover.speedMax"), cursedThings * _tuning.Value("trick.curseLover.speedEach"))
        : 1;

    /// <summary>How many sack squares of loot the dumbwaiter takes home without the goblin, once per floor. Usually 0.</summary>
    public int BasketCells => Has(TrickId.SECOND_BASKET) ? (int)_tuning.Value("trick.basket.cells") : 0;

    /// <summary>True for a perk in a slot, and for one that a trick lends the goblin.</summary>
    public bool Has(int perkId) => _active.Contains(perkId);

    public bool Has(TrickId trick) => Tricks.Contains(trick);
}
