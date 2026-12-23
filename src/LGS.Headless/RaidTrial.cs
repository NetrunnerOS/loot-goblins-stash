using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.StashRaid;

namespace LGS.Headless;

/// <param name="ChangeGP">What the raid did to everything at home. Trips without tax are not counted.</param>
public sealed record RaidTrialResult(RaidResult Raid, double Seconds, int ChangeGP);

/// <summary>Raids on a home with <see cref="SampleHome"/> loot, for comparing numbers.</summary>
public sealed class RaidTrial
{
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly ValuationRules _valuation;
    private readonly SampleHome _home;

    public RaidTrial(CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _tuning = tuning;
        _valuation = new ValuationRules(tuning);
        _home = new SampleHome(catalog, tuning);
    }

    /// <summary>Plays one raid from start to end.</summary>
    /// <param name="baitShare">How much of the stash lies in the False Vault, from 0 to 1.</param>
    /// <param name="seed">For the stash, the raid and the test player.</param>
    /// <param name="burrowLevel">How many upgrades the burrow has, 0 to 4.</param>
    public RaidTrialResult Play(int level, DefenderSkill skill, double baitShare, long seed, int burrowLevel = 0)
    {
        var campaign = new Campaign(
            new CampaignState(SampleHome.PurseGP, 100, 0, 1000, _home.Shelves(seed), null) { RaidLevel = level, BurrowLevel = burrowLevel },
            _catalog,
            _tuning);
        var bait = Bait(campaign.Stash, baitShare);
        var before = Worth(campaign);
        campaign.StartRaid(
            new RaidSetup(GoblinVariantId.SNEAK)
            {
                Bait = Burrow.LayOut(bait),
                Traps =
                [
                    new TrapOrder(0, RaidTrapKind.CRISPY_BOOTLEG),
                    new TrapOrder(1, RaidTrapKind.ROOK_NEST_CHANDELIER),
                    bait.Count > 0
                        ? new TrapOrder(2, RaidTrapKind.FOOLS_JACKPOT, WithGold: true)
                        : new TrapOrder(2, RaidTrapKind.ROOK_NEST_CHANDELIER),
                    .. RaidRules.IsBuilt(3, burrowLevel) ? [new TrapOrder(3, RaidTrapKind.OOZE_GRATE, WithGold: true)] : Array.Empty<TrapOrder>(),
                ],
            },
            seed);
        var play = new RaidPlay(campaign, _catalog, _tuning);
        var result = new RaidDefender(play, skill, _tuning, seed).Play();
        return new RaidTrialResult(result, play.Seconds, (int)Math.Round(Worth(campaign) - before));
    }

    /// <summary>The most valuable things that together are not worth more than the share.</summary>
    private List<string> Bait(IReadOnlyList<ItemInstance> shelves, double share)
    {
        var loot = shelves.Where(item => !SampleHome.IsPart(item)).ToArray();
        var left = loot.Sum(ValueOf) * share;
        var bait = new List<string>();
        foreach (var item in loot.OrderByDescending(ValueOf).ThenBy(item => item.InstanceId, StringComparer.Ordinal))
        {
            if (ValueOf(item) <= left)
            {
                bait.Add(item.InstanceId);
                left -= ValueOf(item);
            }
        }

        return bait;
    }

    private double Worth(Campaign campaign) => campaign.GoldGP + campaign.Stash.Sum(ValueOf);

    private double ValueOf(ItemInstance item) => _valuation.GrossGP(new LootItem(_catalog.Items[item.DefId], item));
}
