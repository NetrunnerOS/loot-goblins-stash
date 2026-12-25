using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>PROPOSED: which tricks there are, and which of them a goblin may pick from.</summary>
public static class TrickRules
{
    /// <summary>How many tricks of a family bring up its master.</summary>
    public const int ForMaster = 2;

    /// <summary>How many tricks an ordinary pick is from.</summary>
    public const int Offered = 3;

    /// <summary>By family, each with its master last.</summary>
    public static IReadOnlyList<TrickDef> All { get; } =
    [
        new(TrickId.PAPER_SKIN, TrickFamily.SHADOW),
        new(TrickId.STOLEN_MAP, TrickFamily.SHADOW),
        new(TrickId.PLAY_POSSUM, TrickFamily.SHADOW) { PerkId = PerkIds.PlayPossum },
        new(TrickId.LIVING_SHADOW, TrickFamily.SHADOW) { FeatKey = "feat.livingShadow.floors" },
        new(TrickId.SNUFF_DART, TrickFamily.SHADOW) { PerkId = PerkIds.SnuffDart, FeatKey = "feat.snuffDart.floors" },
        new(TrickId.NOBODY_HOME, TrickFamily.SHADOW) { IsMaster = true },
        new(TrickId.QUICK_FEET, TrickFamily.RACKET),
        new(TrickId.JUNK_THROWER, TrickFamily.RACKET),
        new(TrickId.SHOULDER_CHARGE, TrickFamily.RACKET) { PerkId = PerkIds.ShoulderCharge },
        new(TrickId.LOUD_MOUTH, TrickFamily.RACKET) { FeatKey = "feat.loudMouth.heroes" },
        new(TrickId.VOLATILE_RECYCLING, TrickFamily.RACKET)
        {
            PerkId = PerkIds.VolatileRecycling, FeatKey = "feat.recycling.things",
        },
        new(TrickId.ONE_GOBLIN_RIOT, TrickFamily.RACKET) { IsMaster = true },
        new(TrickId.STRONG_BACK, TrickFamily.GREED),
        new(TrickId.GOLD_NOSE, TrickFamily.GREED),
        new(TrickId.GREED_MOMENTUM, TrickFamily.GREED) { PerkId = PerkIds.GreedMomentum },
        new(TrickId.SECOND_BASKET, TrickFamily.GREED) { FeatKey = "feat.basket.goldInOneTrip" },
        new(TrickId.DUMBWAITER_OVERDRIVE, TrickFamily.GREED)
        {
            PerkId = PerkIds.DumbwaiterOverdrive, FeatKey = "feat.overdrive.escapes",
        },
        new(TrickId.BOTTOMLESS, TrickFamily.GREED) { IsMaster = true },
        new(TrickId.SWAMP_STINK, TrickFamily.FILTH),
        new(TrickId.SLIPPERY, TrickFamily.FILTH),
        new(TrickId.VENT_GREMLIN, TrickFamily.FILTH) { PerkId = PerkIds.VentGremlin },
        new(TrickId.CURSE_LOVER, TrickFamily.FILTH) { FeatKey = "feat.curseLover.things" },
        new(TrickId.OLD_FRIENDS, TrickFamily.FILTH) { FeatKey = "feat.oldFriends.deals" },
        new(TrickId.KING_OF_THE_DUMP, TrickFamily.FILTH) { IsMaster = true },
    ];

    public static TrickDef Of(TrickId trick) => All.First(def => def.Id == trick);

    /// <summary>
    /// The tricks to pick from. Each comes from another family while there are enough of those. The family of the first
    /// trick held always has one, and so does a family with <see cref="ForMaster"/> tricks held: its master.
    /// </summary>
    /// <param name="random">A stream of its own for each pick, so that quitting never changes an offer.</param>
    /// <param name="held">In the order they were picked.</param>
    /// <param name="usable">Tricks that are open, and that this goblin has a use for.</param>
    /// <param name="count">How many to offer. Fewer come back when there are no more.</param>
    public static IReadOnlyList<TrickId> Offer(
        RandomStream random, IReadOnlyList<TrickId> held, IReadOnlySet<TrickId> usable, int count = Offered)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var left = All.Where(trick => usable.Contains(trick.Id) && !held.Contains(trick.Id) &&
            (!trick.IsMaster || HoldsTwoOf(trick.Family))).ToList();
        var families = Enum.GetValues<TrickFamily>();
        random.Shuffle(families);
        var first = held.Count > 0 ? Of(held[0]).Family : (TrickFamily?)null;
        var offer = new List<TrickDef>();
        foreach (var family in families
            .OrderByDescending(family => left.Exists(trick => trick.IsMaster && trick.Family == family))
            .ThenByDescending(family => family == first))
        {
            Add([.. left.Where(trick => trick.Family == family)]);
        }

        while (offer.Count < count && left.Count > 0)
        {
            Add([.. left]);
        }

        // Shuffled, so that the place of a trick says nothing about it.
        var tricks = offer.Select(trick => trick.Id).ToArray();
        random.Shuffle(tricks);
        return tricks;

        bool HoldsTwoOf(TrickFamily family) => held.Count(trick => Of(trick).Family == family) >= ForMaster;

        void Add(TrickDef[] tricks)
        {
            if (tricks.Length == 0 || offer.Count == count)
            {
                return;
            }

            var pick = Array.Find(tricks, trick => trick.IsMaster) ?? tricks[random.Next(0, tricks.Length - 1)];
            offer.Add(pick);
            left.Remove(pick);
        }
    }
}
