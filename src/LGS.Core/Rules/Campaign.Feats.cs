using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <content>What the player has to do once to earn a trick. It counts for all goblins together, and also when they are caught.</content>
public sealed partial class Campaign
{
    private readonly SortedDictionary<TrickId, TrickFeat> _feats = [];

    /// <summary>True for a trick that can be on offer: one that is open from the start, or has been earned.</summary>
    public bool IsOpen(TrickId trick) => TrickRules.Of(trick).FeatKey is null || FeatOf(trick).Earned;

    /// <summary>The tricks the player has earned.</summary>
    public IEnumerable<TrickId> Earned => _feats.Values.Where(feat => feat.Earned).Select(feat => feat.Trick);

    /// <summary>How far the player is with earning a trick.</summary>
    public TrickFeat FeatOf(TrickId trick) => _feats.GetValueOrDefault(trick) ?? new TrickFeat(trick, 0, false);

    /// <summary>What <see cref="TrickFeat.Done"/> has to reach. 0 for a trick that is open from the start.</summary>
    public int FeatGoal(TrickId trick) => TrickRules.Of(trick).FeatKey is { } key ? (int)_tuning.Value(key) : 0;

    private void Achieve(TrickId trick, int more) => Reach(trick, FeatOf(trick).Done + more);

    /// <summary>Sets how much is done. Less than before changes nothing.</summary>
    private void Reach(TrickId trick, int done)
    {
        var (before, goal) = (FeatOf(trick), FeatGoal(trick));
        done = Math.Clamp(done, before.Done, Math.Max(before.Done, goal));
        if (done > before.Done)
        {
            _feats[trick] = new TrickFeat(trick, done, before.Earned || done >= goal);
        }
    }

    /// <summary>The goblin leaves a floor on its feet, whichever way.</summary>
    private void CountFloor(Run run)
    {
        if (!run.SpottedHere)
        {
            Achieve(TrickId.LIVING_SHADOW, 1);
        }

        if (run.Way.Squad == SquadId.CANDLE_CLUB)
        {
            Achieve(TrickId.SNUFF_DART, 1);
        }
    }

    /// <param name="loot">What came home and was not brought from there.</param>
    /// <param name="net">What that is worth.</param>
    private void CountLoot(IEnumerable<LootItem> loot, int net)
    {
        Reach(TrickId.SECOND_BASKET, net);
        Achieve(TrickId.CURSE_LOVER, loot.Count(item => CurseRules.IsCursed(item.Def, item.Instance)));
    }
}
