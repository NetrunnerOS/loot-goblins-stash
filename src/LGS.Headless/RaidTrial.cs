using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.StashRaid;

namespace LGS.Headless;

/// <param name="ChangeGP">What the raid did to everything at home. Trips without tax are not counted.</param>
public sealed record RaidTrialResult(RaidResult Raid, double Seconds, int ChangeGP);

/// <summary>
/// Raids on a made-up home, for comparing numbers: about 4,800 GP of common loot, 400 GP and a few trap parts, which is
/// what a player has when Heat first reaches 100.
/// </summary>
public sealed class RaidTrial
{
    private const int StashGP = 4800;
    private const int PurseGP = 400;

    // Two of most, so that some traps can be set again during the raid.
    private static readonly string[] Parts = ["079", "079", "044", "044"];

    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly ValuationRules _valuation;
    private readonly ItemDef[] _common;

    public RaidTrial(CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _tuning = tuning;
        _valuation = new ValuationRules(tuning);
        _common =
        [
            .. catalog.Items.Values
                .Where(item => item.Stack is null && item.Tier != ItemTier.T4 && !Parts.Contains(item.Id) &&
                    item.Category is ItemCategory.A or ItemCategory.B or ItemCategory.C or ItemCategory.D)
                .OrderBy(item => item.Id, StringComparer.Ordinal),
        ];
    }

    /// <summary>Plays one raid from start to end.</summary>
    /// <param name="baitShare">How much of the stash lies in the False Vault, from 0 to 1.</param>
    /// <param name="seed">For the stash, the raid and the test player.</param>
    public RaidTrialResult Play(int level, DefenderSkill skill, double baitShare, long seed)
    {
        var campaign = new Campaign(
            new CampaignState(PurseGP, 100, 0, 1000, Shelves(seed), null) { RaidLevel = level }, _catalog, _tuning);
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
                ],
            },
            seed);
        var play = new RaidPlay(campaign, _catalog, _tuning);
        var result = new RaidDefender(play, skill, _tuning, seed).Play();
        return new RaidTrialResult(result, play.Seconds, (int)Math.Round(Worth(campaign) - before));
    }

    private List<ItemInstance> Shelves(long seed)
    {
        var random = new RandomStream(seed, "raid.trial");
        List<ItemInstance> shelves = [.. Parts.Select((id, index) => new ItemInstance($"part{index}", id))];
        for (var worth = 0.0; worth < StashGP; worth += ValueOf(shelves[^1]))
        {
            shelves.Add(new ItemInstance($"loot{shelves.Count}", _common[random.Next(0, _common.Length - 1)].Id));
        }

        return shelves;
    }

    /// <summary>The most valuable things that together are not worth more than the share.</summary>
    private List<string> Bait(IReadOnlyList<ItemInstance> shelves, double share)
    {
        var loot = shelves.Where(item => !Parts.Contains(item.DefId)).ToArray();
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
