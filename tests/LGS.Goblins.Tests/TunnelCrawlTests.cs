using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>On the sample floor, the tunnel runs along row 1 from tile 10 to tile 29.</summary>
public sealed class TunnelCrawlTests
{
    private static readonly WorldPoint Left = new(19, 3);
    private static readonly WorldPoint Middle = new(40, 3);
    private static readonly WorldPoint Right = new(62, 3);

    [Fact]
    public void ATunnel_Counts_FromOneEndToTheOther_AndOnlyOnce()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(Left));
        Assert.True(goblin.WalkTo(new WorldPoint(57, 3)));
        Assert.Equal(0, campaign.TunnelsCrawled);
        Assert.True(goblin.WalkTo(Right));
        Assert.Equal(1, campaign.TunnelsCrawled);
        Assert.Equal([0], campaign.Run!.Crawled);

        Assert.True(goblin.WalkTo(Left));
        Assert.Equal(1, campaign.TunnelsCrawled);

        // Nor after loading.
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        goblin = new GoblinOnFloor(loaded, Samples.Floor(), Samples.Catalog, Samples.Balance);
        Assert.True(goblin.WalkTo(Left));
        Assert.True(goblin.WalkTo(Right));
        Assert.Equal(1, loaded.TunnelsCrawled);
    }

    [Fact]
    public void LookingIntoBothEnds_IsNotEnough()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(Left));
        Assert.True(goblin.WalkTo(Middle));
        Assert.True(goblin.WalkTo(Left));

        // Around through the corridor, and in at the other end.
        foreach (var spot in new WorldPoint[] { new(17, 10), new(62, 10), Right, Middle, Right })
        {
            Assert.True(goblin.WalkTo(spot));
        }

        Assert.Equal(0, campaign.TunnelsCrawled);
    }

    [Fact]
    public void ACulvert_CountsForTheHobgoblin()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(tunnel: PassageKind.CULVERT), GoblinVariantId.HOBGOBLIN);
        Assert.True(goblin.WalkTo(new WorldPoint(18, 4)));
        Assert.True(goblin.WalkTo(new WorldPoint(62, 4)));
        Assert.Equal(1, campaign.TunnelsCrawled);
    }

    [Fact]
    public void CorridorsAndHiddenPassages_DoNotCount()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(HiddenPassageKind.CANAL));
        foreach (var spot in new WorldPoint[] { new(17, 10), new(62, 10), new(62, 18), new(18, 18) })
        {
            Assert.True(goblin.WalkTo(spot));
        }

        Assert.Equal(0, campaign.TunnelsCrawled);
    }

    [Fact]
    public void EveryGeneratedTunnel_CanBeCrawled()
    {
        for (var theme = 1; theme <= FloorDef.ThemeCount; theme++)
        {
            for (var seed = 0; seed < 25; seed++)
            {
                foreach (var dungeon in Samples.Generator.Generate(Samples.Catalog.ThemeOf(((theme - 1) * 3) + 1)!, seed).Select(floor => floor.Dungeon))
                {
                    for (var i = 0; i < dungeon.Tunnels.Count; i++)
                    {
                        Assert.Contains(i, Follow(dungeon, dungeon.Tunnels[i].Path));
                        Assert.Contains(i, Follow(dungeon, dungeon.Tunnels[i].Path.Reverse()));
                    }
                }
            }
        }

        static IEnumerable<int> Follow(Dungeon dungeon, IEnumerable<GridPoint> path)
        {
            var crawl = new TunnelCrawl(dungeon, new HashSet<int>());
            return path.SelectMany(crawl.Enter).ToArray();
        }
    }
}
