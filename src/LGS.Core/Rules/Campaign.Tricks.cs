using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <content>Tricks that a goblin picks during a trip, and the one it keeps for the next.</content>
public sealed partial class Campaign
{
    /// <summary>
    /// Tricks held when a goblin last came home from a third floor. They stay until a goblin takes one of them along.
    /// </summary>
    public IReadOnlyList<TrickId> Streak { get; private set; } = [];

    /// <summary>The one that goes along on the next trip, or null without a <see cref="Streak"/>.</summary>
    public TrickId? KeptTrick { get; private set; }

    /// <summary>The tricks to pick one of right now. Empty when the goblin has none to pick.</summary>
    public IReadOnlyList<TrickId> TrickOffer => Run is { PicksLeft: > 0 } run
        ? TrickRules.Offer(
            new RandomStream(run.Seed, $"run.trick{run.Picked}"),
            run.Perks.Tricks,
            TrickRules.All.Select(trick => trick.Id)
                .Where(trick => IsOpen(trick) && CanUse(run.Goblin, run.Perks.Equipped, trick)).ToHashSet(),
            run is { PicksLeft: 1, SparePick: { } spare } ? (int)_ways.Amount(spare) : TrickRules.Offered)
        : [];

    /// <summary>False for a trick that is of no use to a goblin, or that does what a perk it wears already does.</summary>
    public bool CanUse(GoblinVariantId goblin, TrickId trick) => CanUse(goblin, EquippedOn(goblin), trick);

    /// <summary>Picks one of <see cref="TrickOffer"/> for the rest of the trip.</summary>
    /// <returns>False when it is not on offer.</returns>
    public bool PickTrick(TrickId trick)
    {
        if (!TrickOffer.Contains(trick))
        {
            return false;
        }

        var run = Run!;
        run.Learn(PerksOf(run.Goblin, run.Perks.Equipped, [.. run.Perks.Tricks, trick]));
        OnChanged();
        return true;
    }

    /// <summary>Chooses which trick of the <see cref="Streak"/> goes along on the next trip.</summary>
    public void KeepTrick(TrickId trick)
    {
        RequireHome();
        if (!Streak.Contains(trick))
        {
            throw new ArgumentException($"{trick} was not held on the last trip.", nameof(trick));
        }

        KeptTrick = trick;
        OnChanged();
    }

    private bool CanUse(GoblinVariantId goblin, IReadOnlyList<int> worn, TrickId trick) =>
        (trick != TrickId.VENT_GREMLIN || _catalog.GoblinVariants[goblin].Ventilation.OneTileVents) &&
        !(TrickRules.Of(trick).PerkId is { } perk && worn.Contains(perk));

    /// <summary>A trick that this goblin has no use for waits for another one.</summary>
    private IReadOnlyList<TrickId> TakeStreak(GoblinVariantId goblin)
    {
        if (KeptTrick is not { } kept || !CanUse(goblin, kept))
        {
            return [];
        }

        (Streak, KeptTrick) = ([], null);
        return [kept];
    }
}
