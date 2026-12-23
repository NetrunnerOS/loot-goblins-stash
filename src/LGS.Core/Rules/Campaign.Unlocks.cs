using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <content>Goblins that have to be earned. How is in the catalog, as <see cref="GoblinVariantDef.Unlock"/>.</content>
public sealed partial class Campaign
{
    private readonly SortedSet<GoblinVariantId> _unlocked;

    /// <summary>Goblins that were earned, without those that are open from the start. They are never lost.</summary>
    public IReadOnlySet<GoblinVariantId> Unlocked => _unlocked;

    /// <summary>Different tunnels crawled from end to end, over all trips and by all goblins.</summary>
    public int TunnelsCrawled { get; private set; }

    /// <summary>How many of them unlock the goblins with a <see cref="GoblinUnlockKind.MILESTONE"/>.</summary>
    public int TunnelsToUnlock => (int)_tuning.Value("unlock.tunnels");

    /// <summary>True for a goblin that may go on trips and defend the stash.</summary>
    public bool IsUnlocked(GoblinVariantId goblin) => _unlocked.Contains(goblin) || _catalog.GoblinVariants[goblin].Unlock.Kind switch
    {
        GoblinUnlockKind.START => true,
        GoblinUnlockKind.RAID_SURVIVAL => !RaidRules.ArePlayable,
        _ => false,
    };

    /// <summary>
    /// Remembers that the goblin crawled a tunnel on this floor from one end to the other. Each tunnel counts once, and
    /// still counts when the goblin is caught later.
    /// </summary>
    /// <param name="tunnel">Its index on the floor.</param>
    public void CrawlTunnel(int tunnel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tunnel);
        if (!RequireRun().Crawl(tunnel))
        {
            return;
        }

        TunnelsCrawled++;
        if (TunnelsCrawled >= TunnelsToUnlock)
        {
            Unlock(GoblinUnlockKind.MILESTONE);
        }

        OnChanged();
    }

    private void Unlock(GoblinUnlockKind earned) =>
        _unlocked.UnionWith(_catalog.GoblinVariants.Values.Where(goblin => goblin.Unlock.Kind == earned).Select(goblin => goblin.Id));

    private void RequireUnlocked(GoblinVariantId goblin, string parameter)
    {
        if (!IsUnlocked(goblin))
        {
            throw new ArgumentException($"{_catalog.GoblinVariants[goblin].DisplayName} is not unlocked.", parameter);
        }
    }
}
