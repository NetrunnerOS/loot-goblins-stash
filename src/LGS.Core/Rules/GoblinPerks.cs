using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>
/// What one goblin's starting perk and equipped perks change, as plain numbers. A goblin without a perk gets the
/// ordinary ones, so nobody else has to know which perk does what.
/// </summary>
public sealed class GoblinPerks
{
    private readonly GoblinVariantDef _goblin;
    private readonly Tuning _tuning;
    private readonly PerkEffect[] _effects;

    /// <param name="equipped">Without the starting perk. Check it with <see cref="PerkLoadoutValidator"/> first.</param>
    public GoblinPerks(GoblinVariantDef goblin, IEnumerable<int> equipped, IReadOnlyDictionary<int, PerkDef> perks, Tuning tuning)
    {
        _goblin = goblin;
        _tuning = tuning;
        Equipped = [.. equipped];
        _effects = [.. Equipped.Prepend(goblin.InnatePerkId).SelectMany(id => perks[id].Effects)];
    }

    public IReadOnlyList<int> Equipped { get; }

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

    /// <summary>Health a curse really takes. Never less than 1.</summary>
    public double CurseDamage(double damage) => Has(PerkIds.CurseCallous)
        ? Math.Max(1, Math.Floor(damage * _tuning.Value("perk.callous.damageMult")))
        : damage;

    public bool Has(int perkId) => Equipped.Contains(perkId);
}
