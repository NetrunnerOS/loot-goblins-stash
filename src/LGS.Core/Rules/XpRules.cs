using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>XP from one trip, and what it was for.</summary>
/// <param name="Loot">1 for every gold of the new loot's value after tax.</param>
/// <param name="Overload">For coming home over the safe load.</param>
/// <param name="Unseen">For floors finished without a hero hunting the goblin.</param>
public sealed record EarnedXp(int Loot, int Overload, int Unseen)
{
    public int Total => checked(Loot + Overload + Unseen);
}

/// <summary>PROPOSED: how trips earn XP and what perks cost. All goblins share one pot of XP.</summary>
public sealed class XpRules(Tuning tuning)
{
    // Keeps a load that lands exactly on a limit from counting as over it.
    private const double Tolerance = 1e-9;

    /// <param name="netGP">From <see cref="RunResult.NetGP"/>.</param>
    /// <param name="loadRatio">0 when no bonus is due, such as for a goblin that was caught.</param>
    public EarnedXp Earn(int netGP, double loadRatio, int unseenFloors)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(netGP);
        ArgumentOutOfRangeException.ThrowIfNegative(loadRatio);
        ArgumentOutOfRangeException.ThrowIfNegative(unseenFloors);
        var overload = loadRatio > tuning.Value("xp.overload.highAboveL") + Tolerance ? tuning.Value("xp.overload.highShare")
            : loadRatio > 1 + Tolerance ? tuning.Value("xp.overload.share")
            : 0;
        return new EarnedXp(netGP, Share(overload), Share(tuning.Value("xp.unseenFloorShare") * unseenFloors));

        int Share(double share) => checked((int)Math.Floor((netGP * share) + Tolerance));
    }

    public int Price(PerkTier tier) => (int)tuning.Value(tier switch
    {
        PerkTier.T1 => "xp.price.t1",
        PerkTier.T2 => "xp.price.t2",
        PerkTier.T3 => "xp.price.t3",
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Starting perks have no price."),
    });
}
