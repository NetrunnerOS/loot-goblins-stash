using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>XP from one trip, and what it was for.</summary>
/// <param name="Loot">1 for every gold of the new loot's value after tax.</param>
/// <param name="Overload">For coming home over the safe load.</param>
/// <param name="Unseen">For floors finished without a hero hunting the goblin.</param>
public sealed record EarnedXp(int Loot, int Overload, int Unseen)
{
    /// <summary>For coming home from the second or third floor of a trip.</summary>
    public int Depth { get; init; }

    /// <summary>For Guild Dog-Tags on the shelf at home.</summary>
    public int DogTags { get; init; }

    /// <summary>For the Fame prize of dangerous floors.</summary>
    public int Fame { get; init; }

    public int Total => checked(Loot + Overload + Unseen + Depth + DogTags + Fame);
}

/// <summary>PROPOSED: how trips earn XP and what perks cost. All goblins share one pot of XP.</summary>
public sealed class XpRules(Tuning tuning)
{
    // Keeps a load that lands exactly on a limit from counting as over it.
    private const double Tolerance = 1e-9;

    /// <param name="netGP">From <see cref="RunResult.NetGP"/>.</param>
    /// <param name="loadRatio">0 when no bonus is due, such as for a goblin that was caught.</param>
    /// <param name="dogTags">Guild Dog-Tags on the shelf at home. Each adds a little to everything else.</param>
    /// <param name="floors">The floor of the trip that the goblin went home from, 1 to 3. 1 for one that was caught.</param>
    /// <param name="fame">What Fame adds, as a share of everything else.</param>
    public EarnedXp Earn(int netGP, double loadRatio, int unseenFloors, int dogTags = 0, int floors = 1, double fame = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(netGP);
        ArgumentOutOfRangeException.ThrowIfNegative(loadRatio);
        ArgumentOutOfRangeException.ThrowIfNegative(unseenFloors);
        ArgumentOutOfRangeException.ThrowIfNegative(dogTags);
        ArgumentOutOfRangeException.ThrowIfLessThan(floors, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(floors, FloorDef.FloorsPerTheme);
        ArgumentOutOfRangeException.ThrowIfNegative(fame);
        var overload = loadRatio > tuning.Value("xp.overload.highAboveL") + Tolerance ? tuning.Value("xp.overload.highShare")
            : loadRatio > 1 + Tolerance ? tuning.Value("xp.overload.share")
            : 0;
        var earned = new EarnedXp(netGP, Share(netGP, overload), Share(netGP, tuning.Value("xp.unseenFloorShare") * unseenFloors))
        {
            Depth = Share(netGP, floors switch { 1 => 0, 2 => tuning.Value("xp.depth.second"), _ => tuning.Value("xp.depth.third") }),
        };
        earned = earned with
        {
            DogTags = Share(earned.Total, Math.Min(tuning.Value("xp.dogTags.most"), tuning.Value("xp.dogTags.share") * dogTags)),
        };
        return earned with { Fame = Share(earned.Total, fame) };

        static int Share(int xp, double share) => checked((int)Math.Floor((xp * share) + Tolerance));
    }

    public int Price(PerkTier tier) => (int)tuning.Value(tier switch
    {
        PerkTier.T1 => "xp.price.t1",
        PerkTier.T2 => "xp.price.t2",
        PerkTier.T3 => "xp.price.t3",
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Starting perks have no price."),
    });
}
