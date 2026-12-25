using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

/// <summary>Which two ways into a floor are offered, choosing one, and what the dangerous ones pay. What squads and moods do on a floor is tested elsewhere.</summary>
public sealed class WayTests
{
    private const string Hammer = "013"; // 260 GP

    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly TaxStatus Tax = new();
    private static readonly PrizeId[] Prizes = Enum.GetValues<PrizeId>();

    [Fact]
    public void EverySquadAndMood_HasItsMarks()
    {
        Assert.Equal(Enum.GetValues<SquadId>().Order(), WayRules.Squads.Select(def => def.Id).Order());
        Assert.Equal(Enum.GetValues<MoodId>().Order(), WayRules.Moods.Select(def => def.Id).Order());
        Assert.All(WayRules.Squads, def => Assert.InRange(def.Marks, 0, 2));
        Assert.Equal(1, WayRules.Marks(Way.Usual));
        Assert.Equal(4, WayRules.Marks(new Way(SquadId.HOUND, MoodId.TWO_PARTIES)));
        Assert.Equal(6, WayRules.Of(SquadId.ROOKIES).Members.Count);
        Assert.Equal([HeroClassId.ROGUE], WayRules.Of(SquadId.HOUND).Members);
    }

    [Fact]
    public void EveryOffer_IsACalmWayAndADangerousOne()
    {
        var seen = new HashSet<Way>();
        foreach (var themes in Enumerable.Range(0, 5))
        {
            foreach (var last in Enum.GetValues<SquadId>().Select(squad => (SquadId?)squad).Append(null))
            {
                for (var seed = 0; seed < 60; seed++)
                {
                    var lastFloor = seed % 3 == 0;
                    var offer = Offer(seed);
                    Assert.Equal(offer, Offer(seed));
                    Assert.Equal(2, offer.Count);
                    var (calm, danger) = (offer[0], offer[1]);

                    Assert.InRange(WayRules.Marks(calm), 0, 1);
                    Assert.Null(calm.Prize);
                    Assert.InRange(WayRules.Marks(danger), WayRules.DangerousMarks, WayRules.MaxMarks);
                    Assert.NotNull(danger.Prize);
                    Assert.NotEqual(calm.Squad, danger.Squad);
                    Assert.NotEqual(calm.Mood, danger.Mood);
                    Assert.All(offer, way =>
                    {
                        Assert.NotEqual(last, way.Squad);
                        Assert.True(WayRules.Of(way.Squad).AfterThemes <= themes);
                        Assert.True(WayRules.Of(way.Mood).AfterThemes <= themes);
                        Assert.False(lastFloor && way.Mood == MoodId.NO_WAY_HOME);
                        seen.Add(way with { Prize = null });
                    });

                    IReadOnlyList<Way> Offer(long number) =>
                        WayRules.Offer(new RandomStream(number, $"{themes} {last}"), 2, themes, last, lastFloor, Prizes);
                }
            }
        }

        Assert.Equal(Enum.GetValues<SquadId>().Order(), seen.Select(way => way.Squad).Distinct().Order());
        Assert.Equal(Enum.GetValues<MoodId>().Order(), seen.Select(way => way.Mood).Distinct().Order());
        Assert.Throws<ArgumentOutOfRangeException>(() => WayRules.Offer(new RandomStream(1, ""), 1, 0, null, false, Prizes));
        Assert.Throws<ArgumentOutOfRangeException>(() => WayRules.Offer(new RandomStream(1, ""), 2, 0, null, false, []));
    }

    [Fact]
    public void AThirdMark_PaysMore()
    {
        var rules = new WayRules(Balance);

        Assert.Equal(0, rules.Amount(Way.Usual));
        Check(PrizeId.RICH_FLOOR, 0.5, 1);
        Check(PrizeId.SPARE_TRICK, 3, 5);
        Check(PrizeId.TREASURE, 1, 2);
        Check(PrizeId.COGS, 8, 16);
        Check(PrizeId.COLD_TRAIL, 15, 30);
        Check(PrizeId.FAME, 0.25, 0.5);
        Assert.Throws<ArgumentOutOfRangeException>(() => rules.Amount(Way.Usual with { Prize = (PrizeId)99 }));

        void Check(PrizeId prize, double two, double three)
        {
            Assert.Equal(two, rules.Amount(Two(prize)));
            Assert.Equal(three, rules.Amount(Three(prize)));
        }
    }

    [Fact]
    public void TheFirstTrip_HasNothingToChoose()
    {
        var campaign = new Campaign(Catalog, Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);

        Assert.Equal(1, campaign.Trips);
        PickAll(campaign);
        Assert.Empty(campaign.WayOffer);
        Assert.False(campaign.TakeWay(Way.Usual));
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal([Way.Usual, Way.Usual], campaign.Run!.Ways);
        Assert.Equal(SquadId.USUAL_FOUR, campaign.LastSquad);
    }

    [Fact]
    public void LaterTrips_ChooseBeforeEveryFloor_OnceTheTrickIsPicked()
    {
        var campaign = Game();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var changes = 0;
        var chosen = new List<Way>();
        for (var floor = 1; floor <= 3; floor++)
        {
            var run = campaign.Run!;
            Assert.True(run.ChoosesWay);
            Assert.Equal(Way.Usual, run.Way);
            Assert.Empty(campaign.WayOffer);
            Assert.False(campaign.TakeWay(Way.Usual));

            PickAll(campaign);
            var offer = campaign.WayOffer;
            Assert.Equal(offer, Reload(campaign).WayOffer);
            Assert.DoesNotContain(offer, way => way.Squad == campaign.LastSquad);
            var way = offer[floor % 2];
            campaign.Changed += Count;
            Assert.False(campaign.TakeWay(way with { Prize = way.Prize is null ? PrizeId.COGS : null }));
            Assert.Equal(0, changes);
            Assert.True(campaign.TakeWay(way));
            Assert.Equal(1, changes);
            Assert.False(campaign.TakeWay(way));
            campaign.Changed -= Count;
            changes = 0;

            chosen.Add(way);
            Assert.Equal(way, run.Way);
            Assert.False(run.ChoosesWay);
            Assert.Empty(campaign.WayOffer);
            Assert.Equal(way.Squad, campaign.LastSquad);
            Assert.Equal(chosen, Reload(campaign).Run!.Ways);
            if (floor < 3)
            {
                campaign.Leave(FloorExit.DOWN, Tax);
            }
        }

        campaign.Leave(FloorExit.HOME, Tax);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 6);
        PickAll(campaign);
        Assert.Equal(3, campaign.Trips);
        Assert.DoesNotContain(campaign.WayOffer, way => way.Squad == chosen[^1].Squad);

        void Count() => changes++;
    }

    [Fact]
    public void AFloorLeftWithoutAChoice_CountsAsAUsualOne()
    {
        var campaign = Game();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        campaign.Leave(FloorExit.DOWN, Tax);

        Assert.Equal([Way.Usual], campaign.Run!.Ways);
        Assert.True(campaign.Run.ChoosesWay);
    }

    [Fact]
    public void Cogs_AreSafeFromTheWayOutOn()
    {
        var campaign = On(Three(PrizeId.COGS));
        Assert.Equal(0, campaign.Cogs);
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal(16, campaign.Cogs);
        campaign = Enter(campaign, Two(PrizeId.COGS));
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal(24, campaign.Cogs);
        campaign = Enter(campaign, Two(PrizeId.COGS));

        var result = campaign.GetCaught(Tax);
        Assert.Equal(24, campaign.Cogs);
        Assert.Equal([Three(PrizeId.COGS), Two(PrizeId.COGS)], result.Prizes);

        var home = On(Two(PrizeId.COGS));
        Assert.Equal([Two(PrizeId.COGS)], home.Leave(FloorExit.HOME, Tax)!.Prizes);
        Assert.Equal(8, home.Cogs);

        var last = On(Way.Usual, Way.Usual, Two(PrizeId.COGS));
        Assert.Throws<InvalidOperationException>(() => last.Leave(FloorExit.DOWN, Tax));
        Assert.Equal(0, last.Cogs);
    }

    [Fact]
    public void ColdTrailAndFame_NeedAGoblinThatComesHome()
    {
        Way[] ways = [Three(PrizeId.COLD_TRAIL), Two(PrizeId.FAME)];
        var plain = Home([Way.Usual, Way.Usual]);
        var paid = Home(ways);
        Assert.Empty(plain.Result.Prizes);
        Assert.Equal(ways, paid.Result.Prizes);
        Assert.Equal(plain.Campaign.Heat - 30, paid.Campaign.Heat, 9);
        Assert.Equal(plain.Result.HeatGained - 30, paid.Result.HeatGained, 9);
        Assert.Equal(0, plain.Result.Xp.Fame);
        Assert.True(plain.Result.Xp.Total > 0);
        Assert.Equal((int)(plain.Result.Xp.Total * 0.25), paid.Result.Xp.Fame);
        Assert.Equal(plain.Result.Xp.Total + paid.Result.Xp.Fame, paid.Result.Xp.Total);
        Assert.Equal(plain.Campaign.Xp + paid.Result.Xp.Fame, paid.Campaign.Xp);

        // Heat never goes below nothing.
        Assert.Equal(0, Home(ways, heat: 5).Campaign.Heat);

        var caught = On([.. ways, Way.Usual]);
        var result = caught.GetCaught(Tax);
        Assert.Empty(result.Prizes);
        Assert.Equal(0, result.Xp.Fame);

        static (Campaign Campaign, RunResult Result) Home(Way[] ways, double heat = 60)
        {
            var campaign = On(heat, ways);
            Assert.Equal(SackResult.OK, campaign.Run!.Take(new ItemInstance("a", Hammer), SackArea.MAIN, new GridPoint(0, 0), 0));
            return (campaign, campaign.Leave(FloorExit.HOME, Tax)!);
        }
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 5)]
    public void ASpareTrick_IsPickedAtTheNextStairs(bool big, int offered)
    {
        var campaign = On(big ? Three(PrizeId.SPARE_TRICK) : Two(PrizeId.SPARE_TRICK));
        campaign.Leave(FloorExit.DOWN, Tax);

        Assert.Equal(2, campaign.Run!.PicksLeft);
        Assert.Equal(3, campaign.TrickOffer.Count);
        Assert.True(campaign.PickTrick(campaign.TrickOffer[0]));
        Assert.Equal(offered, campaign.TrickOffer.Count);
        Assert.Equal(campaign.TrickOffer, Reload(campaign).TrickOffer);
        Assert.Empty(campaign.WayOffer);
        Assert.True(campaign.PickTrick(campaign.TrickOffer[^1]));
        Assert.Empty(campaign.TrickOffer);
        Assert.Equal(2, campaign.WayOffer.Count);

        campaign.TakeWay(campaign.WayOffer[0]);
        campaign.Leave(FloorExit.DOWN, Tax);
        Assert.Equal(1, campaign.Run.PicksLeft);
    }

    [Fact]
    public void PrizesThatWouldDoNothing_AreNotOffered()
    {
        var everything = Catalog.Perks.Keys.Where(id => PerkIds.IsForSale(Catalog.Perks[id])).ToArray();
        var plain = Seen(Game());
        var hot = Seen(Game(state => state with { Heat = 10 }));
        var done = Seen(Game(state => state with { Heat = 10, Perks = everything, BurrowLevel = RaidRules.TopBurrowLevel }));

        Assert.DoesNotContain(PrizeId.COLD_TRAIL, plain[0]);
        Assert.Contains(PrizeId.COLD_TRAIL, hot[0]);
        Assert.Contains(PrizeId.SPARE_TRICK, hot[0]);
        Assert.Contains(PrizeId.SPARE_TRICK, hot[1]);
        Assert.DoesNotContain(PrizeId.SPARE_TRICK, hot[2]);
        Assert.Contains(PrizeId.FAME, hot[2]);
        Assert.DoesNotContain(PrizeId.FAME, done[0]);
        Assert.Contains(PrizeId.COGS, hot[2]);
        Assert.DoesNotContain(PrizeId.COGS, done[2]);

        // The prizes offered for each floor of many trips.
        static HashSet<PrizeId>[] Seen(Campaign start)
        {
            HashSet<PrizeId>[] seen = [[], [], []];
            for (var seed = 0; seed < 80; seed++)
            {
                var campaign = Reload(start);
                campaign.StartRun(GoblinVariantId.SNEAK, 1, seed);
                for (var floor = 0; floor < 3; floor++)
                {
                    PickAll(campaign);
                    seen[floor].Add(campaign.WayOffer[1].Prize!.Value);
                    campaign.TakeWay(campaign.WayOffer[0]);
                    if (floor < 2)
                    {
                        campaign.Leave(FloorExit.DOWN, Tax);
                    }
                }
            }

            return seen;
        }
    }

    [Fact]
    public void OlderSaves_ChooseFromTheNextStairsOn()
    {
        // A game with something to show for it had a trip before, a new one did not.
        var empty = new CampaignState(0, 0, 0, 1, [], null);
        Assert.Equal(0, new Campaign(empty, Catalog, Balance).Trips);
        foreach (var used in new[]
        {
            empty with { GoldGP = 1 },
            empty with { Heat = 1 },
            empty with { FinishedThemes = 1 },
            empty with { Xp = 1 },
            empty with { TunnelsCrawled = 1 },
            empty with { Stash = [new ItemInstance("a", Hammer)] },
            empty with { Perks = [PerkIds.ShoulderCharge] },
        })
        {
            Assert.Equal(1, new Campaign(used, Catalog, Balance).Trips);
        }

        // Its run was on a floor from before there were ways.
        var state = On(Way.Usual, Way.Usual).ToState();
        var older = state with { Trips = null, Heat = 1, Run = state.Run! with { Ways = null } };
        var campaign = new Campaign(older, Catalog, Balance);
        Assert.Equal(2, campaign.Trips);
        Assert.Equal([Way.Usual, Way.Usual], campaign.Run!.Ways);
        Assert.Empty(campaign.WayOffer);
        campaign.Leave(FloorExit.DOWN, Tax);
        PickAll(campaign);
        Assert.Equal(2, campaign.WayOffer.Count);
    }

    [Fact]
    public void BrokenWays_AreRefused()
    {
        var good = On(Two(PrizeId.COGS)).ToState();
        CampaignState[] broken =
        [
            good with { Trips = -1 },
            good with { LastSquad = (SquadId)99 },
            WithWays(Way.Usual, Way.Usual),
            WithWays([null!]),
            WithWays(new Way((SquadId)99, MoodId.CALM)),
            WithWays(new Way(SquadId.HOUND, (MoodId)99)),
            WithWays(Way.Usual with { Prize = (PrizeId)99 }),
        ];

        Assert.All(broken, state => Assert.ThrowsAny<Exception>(() => new Campaign(state, Catalog, Balance)));

        CampaignState WithWays(params Way[] ways) => good with { Run = good.Run! with { Ways = ways } };
    }

    [Fact]
    public void ASquad_IsSavedWithItsOwnMembers()
    {
        var campaign = On(new Way(SquadId.HOUND, MoodId.CALM));
        var hound = new SquadSnapshot(3, 0, [new HeroSnapshot(HeroClassId.ROGUE, 40, new WorldPoint(1, 1), 0, 0)]) { Squad = SquadId.HOUND, TookHere = 1 };
        campaign.Run!.KeepFloor(new FloorState([hound], null));

        Assert.Equal(hound.Squad, Reload(campaign).Run!.FloorNow!.Squads[0].Squad);
        campaign.Run.KeepFloor(new FloorState([hound with { Squad = SquadId.QUIET_KNIVES }], null));
        Assert.ThrowsAny<Exception>(() => Reload(campaign));
        campaign.Run.KeepFloor(new FloorState([hound with { TookHere = -1 }], null));
        Assert.ThrowsAny<Exception>(() => Reload(campaign));
        campaign.Run.KeepFloor(new FloorState([hound with { Squad = (SquadId)99 }], null));
        Assert.ThrowsAny<Exception>(() => Reload(campaign));
    }

    [Fact]
    public void SomeSquads_AreWeakerOrOfAHigherLevel()
    {
        var rules = new HeroRules(Balance);
        var vanguard = Catalog.Heroes[HeroClassId.VANGUARD];

        Assert.Equal((0, 1, 2), (rules.ExtraLevels(SquadId.USUAL_FOUR), rules.ExtraLevels(SquadId.CANDLE_CLUB), rules.ExtraLevels(SquadId.VETERANS)));
        Assert.Equal(rules.MaxHealth(vanguard, 4), rules.MaxHealth(vanguard, 4, SquadId.VETERANS));
        Assert.Equal(rules.MaxHealth(vanguard, 4) * 0.6, rules.MaxHealth(vanguard, 4, SquadId.ROOKIES), 0.5);
    }

    private static Way Two(PrizeId prize) => new(SquadId.VETERANS, MoodId.CALM) { Prize = prize };

    private static Way Three(PrizeId prize) => new(SquadId.VETERANS, MoodId.ECHO) { Prize = prize };

    /// <summary>A game with one trip behind it.</summary>
    private static Campaign Game(Func<CampaignState, CampaignState>? change = null)
    {
        var state = new CampaignState(0, 0, 0, 1, [], null) { Trips = 1 };
        return new Campaign(change?.Invoke(state) ?? state, Catalog, Balance);
    }

    private static Campaign On(params Way[] ways) => On(0, ways);

    /// <summary>A Sneak on the last of these floors, who picked no tricks.</summary>
    private static Campaign On(double heat, params Way[] ways)
    {
        var campaign = Game(state => state with { Heat = heat });
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        campaign = Enter(campaign, ways[0]);
        foreach (var way in ways.Skip(1))
        {
            campaign.Leave(FloorExit.DOWN, Tax);
            campaign = Enter(campaign, way);
        }

        return campaign;
    }

    private static Campaign Enter(Campaign campaign, Way way)
    {
        var state = campaign.ToState();
        return new Campaign(state with { Run = state.Run! with { PicksLeft = 0, Ways = [.. state.Run.Ways!, way] } }, Catalog, Balance);
    }

    private static void PickAll(Campaign campaign)
    {
        while (campaign.TrickOffer is [var first, ..])
        {
            Assert.True(campaign.PickTrick(first));
        }
    }

    private static Campaign Reload(Campaign campaign) => new(campaign.ToState(), Catalog, Balance);
}
