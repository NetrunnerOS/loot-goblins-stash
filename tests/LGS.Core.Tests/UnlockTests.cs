using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Goblins that have to be earned. What counts as crawling a tunnel is tested in LGS.Goblins.Tests.</summary>
public sealed class UnlockTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    private static Campaign Load(CampaignState state) => new(state, Catalog, Balance);

    private static Campaign Reload(Campaign campaign) => Load(campaign.ToState());

    [Theory]
    [InlineData(GoblinVariantId.SNEAK, true)]
    [InlineData(GoblinVariantId.HOARDER, true)]
    [InlineData(GoblinVariantId.ALCHEMIST, true)]
    [InlineData(GoblinVariantId.PRY_RAT, false)]
    public void ANewGame_StartsWithThreeGoblins(GoblinVariantId goblin, bool open)
    {
        var campaign = new Campaign(Catalog, Balance);
        Assert.Empty(campaign.Unlocked);
        Assert.Equal(open, campaign.IsUnlocked(goblin));
        if (open)
        {
            Assert.Equal(goblin, campaign.StartRun(goblin, 1, 5).Goblin);
            return;
        }

        Assert.Contains("not unlocked", Assert.Throws<ArgumentException>(() => campaign.StartRun(goblin, 1, 5)).Message);
        Assert.Null(campaign.Run);
    }

    [Fact]
    public void Fifteen_DifferentTunnels_UnlockThePryRat_ForGood()
    {
        var campaign = new Campaign(Catalog, Balance);
        Assert.Equal(15, campaign.TunnelsToUnlock);

        // The same number on another floor or trip is another tunnel.
        for (var trip = 0; trip < 3; trip++)
        {
            campaign.StartRun(trip == 0 ? GoblinVariantId.SNEAK : GoblinVariantId.HOARDER, 1, trip);
            Crawl(0, 1, 2, 1);
            campaign = Reload(campaign);
            Crawl(2);
            Assert.Equal([0, 1, 2], campaign.Run!.Crawled);
            campaign.Leave(FloorExit.DOWN, new TaxStatus());
            Assert.Empty(campaign.Run!.Crawled);
            Assert.False(campaign.IsUnlocked(GoblinVariantId.PRY_RAT));
            Crawl(0, trip == 2 ? 0 : 1);
            campaign.GetCaught(new TaxStatus());
        }

        Assert.Equal(14, campaign.TunnelsCrawled);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 9);
        Crawl(3);
        Assert.Equal([GoblinVariantId.PRY_RAT], campaign.Unlocked);
        campaign.GetCaught(new TaxStatus());

        campaign = Reload(campaign);
        Assert.Equal(GoblinVariantId.PRY_RAT, campaign.StartRun(GoblinVariantId.PRY_RAT, 1, 5).Goblin);

        void Crawl(params int[] tunnels) => Array.ForEach(tunnels, campaign.CrawlTunnel);
    }

    [Fact]
    public void ATunnel_IsSavedAtOnce_AndOnlyCountsOnATrip()
    {
        var campaign = new Campaign(Catalog, Balance);
        Assert.Throws<InvalidOperationException>(() => campaign.CrawlTunnel(0));

        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var saves = 0;
        campaign.Changed += () => saves++;
        campaign.CrawlTunnel(0);
        campaign.CrawlTunnel(0);
        Assert.Equal(1, saves);
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.CrawlTunnel(-1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void TheFirstRaid_UnlocksTheHobgoblin_HoweverItEnds(int escaped)
    {
        var campaign = Load(new CampaignState(500, 100, 0, 2, [new ItemInstance("stash1", "006")], null));
        Assert.Equal(!RaidRules.ArePlayable, campaign.IsUnlocked(GoblinVariantId.HOBGOBLIN));
        Assert.Throws<ArgumentException>(() => campaign.StartRaid(new RaidSetup(GoblinVariantId.PRY_RAT), 1));

        campaign.StartRaid(new RaidSetup(GoblinVariantId.SNEAK), 1);
        Assert.Empty(campaign.Unlocked);
        var classes = Enum.GetValues<HeroClassId>();
        campaign.Raid!.Keep(
            campaign.Raid.Fight with { Loaded = classes[..escaped] },
            new FloorState(
                [
                    new SquadSnapshot(1, 0, [.. classes.Select((id, i) => new HeroSnapshot(id, i < escaped ? 50 : 0, default, 0, 0)
                    {
                        Gone = i < escaped, Carried = [],
                    })]),
                ],
                null));
        Assert.Equal(escaped == 0 ? RaidOutcome.TOTAL_REPEL : RaidOutcome.SANCTUM_BREACH, campaign.FinishRaid().Outcome);

        Assert.Equal([GoblinVariantId.HOBGOBLIN], campaign.Unlocked);
        campaign = Reload(campaign);
        Assert.Equal(GoblinVariantId.HOBGOBLIN, campaign.StartRun(GoblinVariantId.HOBGOBLIN, 1, 5).Goblin);
    }

    [Fact]
    public void ATripWithALockedGoblin_CanStillBeFinished()
    {
        var run = new RunState(5, 0, 1, GoblinVariantId.PRY_RAT, 10, false, [], [], [], []);
        var campaign = Load(new CampaignState(0, 0, 0, 1, [], run));
        Assert.Equal(RunEnd.WENT_HOME, campaign.Leave(FloorExit.HOME, new TaxStatus())!.End);
        Assert.False(campaign.IsUnlocked(GoblinVariantId.PRY_RAT));
    }
}
