using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>What bribed monsters take from a run, and what they give.</summary>
public sealed class MonsterGiftTests
{
    private const string Dagger = "002"; // 22 GP
    private const string DogTags = "043"; // stacks
    private const string Hourglass = "068"; // cursed, 240 GP
    private const string Gauntlet = "071"; // cannot be dropped

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly GridPoint Tile = new(7, 9);

    [Fact]
    public void Giving_TakesOneUnit_AndNeverALockedItem()
    {
        var (campaign, run) = Start(new ItemInstance("tags", DogTags) { StackUnits = 2 }, new ItemInstance("glove", Gauntlet));

        Assert.True(run.Give("tags"));
        Assert.Equal(1, run.Sack.Items[0].Instance.StackUnits);
        Assert.True(run.Give("tags"));
        Assert.False(run.Give("glove"));
        Assert.Equal(["glove"], Reload(campaign).Run!.Sack.Items.Select(item => item.Instance.InstanceId));
        Assert.Throws<ArgumentException>(() => run.Give("tags"));
    }

    [Fact]
    public void AGift_LiesOnTheFloor_WithItsOwnId()
    {
        var (campaign, run) = Start();
        var first = run.Receive(Dagger, Tile);
        run = Reload(campaign).Run!;
        var second = run.Receive(Dagger, Tile);

        Assert.NotEqual(first.InstanceId, second.InstanceId);
        Assert.Equal([first, second], run.Dropped.Select(drop => drop.Item));
        Assert.All(run.Dropped, drop => Assert.Equal(Tile, drop.Tile));
    }

    [Fact]
    public void Condition_GoesUpOneStep_UntilMasterwork()
    {
        var worn = new ItemInstance("a", Dagger) { Condition = ConditionTier.SHATTERED };
        var (campaign, run) = Start(worn, new ItemInstance("tags", DogTags), new ItemInstance("ribs", "093"));

        Assert.True(run.ImproveCondition("a"));
        Assert.Equal(ConditionTier.SHATTERED + 1, Reload(campaign).Run!.Sack.Items[0].Instance.Condition);
        while (run.ImproveCondition("a"))
        {
        }

        Assert.Equal(ConditionTier.MASTERWORK, run.Sack.Items[0].Instance.Condition);
        Assert.False(run.ImproveCondition("tags"));
        Assert.False(run.ImproveCondition("ribs"));
    }

    [Fact]
    public void ALiftedCurse_StaysLifted_AndOnlyLiftsOnce()
    {
        var (campaign, run) = Start(new ItemInstance("a", Hourglass), new ItemInstance("b", Dagger));

        Assert.True(run.LiftCurse("a"));
        Assert.False(run.LiftCurse("a"));
        Assert.False(run.LiftCurse("b"));
        var item = Reload(campaign).Run!.Sack.Items[0];
        Assert.Equal(240 * 1.4, new ValuationRules(Balance).GrossGP(new LootItem(item.Def, item.Instance)), 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LootSentHome_ArrivesEvenWhenTheGoblinIsCaught(bool caught)
    {
        var (campaign, run) = Start(new ItemInstance("a", Dagger), new ItemInstance("glove", Gauntlet));
        run.SendHome(["a", "glove"]);
        Assert.Equal(["a"], run.SentHome.Select(item => item.InstanceId));
        Assert.Equal(["glove"], run.Sack.Items.Select(item => item.Instance.InstanceId));

        campaign = Reload(campaign);
        _ = caught ? campaign.GetCaught(new TaxStatus()) : campaign.Leave(FloorExit.HOME, new TaxStatus());
        Assert.Equal(caught ? 1 : 2, campaign.Stash.Count);
        Assert.Contains(campaign.Stash, item => item.DefId == Dagger);
    }

    [Fact]
    public void BrokenSaves_AreRefused()
    {
        var (campaign, _) = Start();
        var good = campaign.ToState();
        CampaignState[] broken =
        [
            good with { BarnabyCredit = -1 },
            good with { Run = good.Run! with { Handed = -1 } },
            good with { Run = good.Run! with { Sold = null! } },
            good with { Run = good.Run! with { SentHome = null! } },
            good with { Run = good.Run! with { SentHome = [new ItemInstance("a", "999")] } },
        ];
        Assert.All(broken, state => Assert.Throws<DataValidationException>(() => new Campaign(state, Catalog, Balance)));
    }

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);

    private static (Campaign Campaign, Run Run) Start(params ItemInstance[] items)
    {
        var campaign = new Campaign(Catalog, Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        for (var i = 0; i < items.Length; i++)
        {
            Assert.Equal(SackResult.OK, run.Take(items[i], SackArea.MAIN, new GridPoint(i, 0), 0));
        }

        return (campaign, run);
    }
}
