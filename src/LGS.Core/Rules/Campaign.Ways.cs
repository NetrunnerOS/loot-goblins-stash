using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <content>The two ways into each floor, and what the dangerous ones pay.</content>
public sealed partial class Campaign
{
    private readonly WayRules _ways;

    /// <summary>Trips that have been started, the one under way included.</summary>
    public int Trips { get; private set; }

    /// <summary>The squad on the last floor the goblin was on. It does not come again on the next. Null in a new game.</summary>
    public SquadId? LastSquad { get; private set; }

    /// <summary>
    /// The ways to choose from right now: a calm one and then a dangerous one. Empty when there is nothing to choose, on
    /// the first trip, and while the goblin still has a trick to pick.
    /// </summary>
    public IReadOnlyList<Way> WayOffer => Run is { ChoosesWay: true } run && TrickOffer.Count == 0
        ? WayRules.Offer(
            new RandomStream(run.Seed, $"run.way{run.FloorOfTrip}"),
            Math.Max(Trips, WayRules.FirstTrip),
            FinishedThemes,
            LastSquad,
            run.OnLastFloor,
            [.. Enum.GetValues<PrizeId>().Where(prize => IsOfUse(prize, run))])
        : [];

    /// <summary>What a way's prize is worth. See <see cref="WayRules.Amount"/>.</summary>
    public double AmountOf(Way way) => _ways.Amount(way);

    /// <summary>Goes one of the ways in <see cref="WayOffer"/>. The other one closes.</summary>
    /// <returns>False when it is not on offer.</returns>
    public bool TakeWay(Way way)
    {
        if (!WayOffer.Contains(way))
        {
            return false;
        }

        Enter(Run!, way);
        OnChanged();
        return true;
    }

    private void Enter(Run run, Way way)
    {
        run.Enter(way);
        LastSquad = way.Squad;
    }

    /// <summary>The first trip shows the floors as they are, with nothing to choose.</summary>
    private void EnterWithoutChoice(Run run)
    {
        if (Trips < WayRules.FirstTrip)
        {
            Enter(run, Way.Usual);
        }
    }

    private bool IsOfUse(PrizeId prize, Run run) => prize switch
    {
        PrizeId.SPARE_TRICK => !run.OnLastFloor,
        PrizeId.COGS => NextUpgrade is not null,
        PrizeId.COLD_TRAIL => Heat > 0,
        PrizeId.FAME => _catalog.Perks.Values.Any(perk => PerkIds.IsForSale(perk) && !_perks.Contains(perk.Id)),
        _ => true,
    };

    /// <summary>Cogs are paid at the way out, so getting caught later cannot lose them.</summary>
    private void PayCogs(Run run)
    {
        if (run.Way.Prize == PrizeId.COGS)
        {
            Cogs = checked(Cogs + (int)_ways.Amount(run.Way));
        }
    }

    /// <summary>All of one kind of prize together, from the floors that the goblin has left on its feet.</summary>
    private double Won(IReadOnlyList<Way> ways, PrizeId prize) =>
        ways.Where(way => way.Prize == prize).Sum(_ways.Amount);

    /// <summary>
    /// Older saves don't say how many trips there were. One is enough to know that there was one before, which is all
    /// that the ways ask.
    /// </summary>
    private static int GuessTrips(CampaignState state) =>
        (state.Xp > 0 || state.Heat > 0 || state.GoldGP > 0 || state.FinishedThemes > 0 || state.TunnelsCrawled > 0 ||
            state.Stash.Count > 0 || state.Perks.Count > 0 ? 1 : 0) + (state.Run is null ? 0 : 1);
}
