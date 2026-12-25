using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>What the tricks of a trip change on the small floor of <see cref="Stage"/>. Borrowed perks are tested with the perks.</summary>
public sealed class TrickTests
{
    private const string Dagger = "002";
    private const string Hammer = "013"; // 5.8 kg, 260 GP
    private const string Breastplate = "034"; // 7.5 kg, 280 GP

    /// <summary>Something to keep the heroes on the floor.</summary>
    private static readonly PlacedLoot Gem = new(new ItemInstance("gem", "059"), 1, new GridPoint(38, 8), false);

    [Fact]
    public void QuickFeet_AreFaster_AndLouder()
    {
        var (plain, quick) = (Load(Samples.Floor()).Play, Load(Samples.Floor(), TrickId.QUICK_FEET).Play);
        foreach (var stance in new[] { Stance.CROUCH, Stance.WALK, Stance.SPRINT })
        {
            Assert.Equal(1.25, Metres(quick, stance) / Metres(plain, stance), 6);
            Assert.Equal(1.25 * plain.Goblin.Presence.NoiseRadiusM, quick.Goblin.Presence.NoiseRadiusM, 6);
        }

        static double Metres(FloorPlay play, Stance stance)
        {
            var before = play.Goblin.Position;
            play.Goblin.Run(0.5, new GoblinInput(1, 0, stance));
            return play.Goblin.Position.DistanceTo(before);
        }
    }

    [Fact]
    public void AStrongBack_TiresTwiceAsFast_WhenItSprints()
    {
        var (plain, strong) = (Load(Samples.Floor()).Play.Goblin, Load(Samples.Floor(), TrickId.STRONG_BACK).Play.Goblin);
        plain.Run(1, new GoblinInput(1, 0, Stance.SPRINT));
        strong.Run(1, new GoblinInput(1, 0, Stance.SPRINT));

        Assert.Equal(2 * (100 - plain.Stamina.Value), 100 - strong.Stamina.Value, 6);
    }

    [Fact]
    public void ABottomlessSack_NeverSlowsOrTears_ButStillCountsAsOverloaded()
    {
        var (_, plain) = Load(Samples.Floor(), [], Hammer, Breastplate);
        var (campaign, play) = Load(Samples.Floor(), [TrickId.BOTTOMLESS], Hammer, Breastplate);

        Assert.True(plain.Goblin.Load.Ratio > 1.3);
        Assert.Equal(1, play.Goblin.Load.Ratio);
        Assert.Equal(plain.Goblin.LoadRatio, play.Goblin.LoadRatio);
        Assert.True(play.Goblin.Load.SpeedPct > plain.Goblin.Load.SpeedPct);
        for (var i = 0; i < 40; i++)
        {
            Stage.Go(play, i % 2 == 0 ? 17 : 3, 9);
        }

        Assert.Equal(campaign.Run!.Perks.NewSack, campaign.Run.SackDurability);
        Assert.Equal(2, campaign.Run.Sack.Items.Count);
    }

    [Fact]
    public void TheStolenMap_ShowsTheFloor_ButNotWhoIsWhere()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Load(floor, TrickId.STOLEN_MAP);
        var sight = new GoblinSight(play.Goblin, campaign.Run!, floor, Samples.Balance);

        Assert.True(play.Goblin.Map.Tiles.All(sight.Explored.Contains));
        Assert.False(sight.CanSee(WorldPoint.MiddleOf(new GridPoint(39, 0))));
    }

    [Fact]
    public void AGoldNose_PointsAtTheBestThingItCanGetTo()
    {
        var floor = Samples.Floor(
            loot:
            [
                new PlacedLoot(new ItemInstance("cheap", Dagger), 0, new GridPoint(5, 5), false),
                new PlacedLoot(new ItemInstance("best", Breastplate), 0, new GridPoint(6, 4), false),
                new PlacedLoot(new ItemInstance("walled in", Breastplate) { Condition = ConditionTier.MASTERWORK }, 1, new GridPoint(20, 8), false),
            ]);
        Assert.Null(Load(floor).Play.Tricks.BestLeft);

        var (campaign, play) = Load(floor, TrickId.GOLD_NOSE);
        Assert.Equal("best", play.Tricks.BestLeft!.Item.InstanceId);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(11, 9)));
        Assert.True(play.Goblin.PickUp("best", SackArea.MAIN, new GridPoint(0, 0), 0));
        play.Goblin.Run(8);
        Assert.Equal("cheap", play.Tricks.BestLeft!.Item.InstanceId);

        campaign.Run!.Drop("best", new GridPoint(4, 4));
        Assert.Equal(new GridPoint(4, 4), play.Tricks.BestLeft!.Tile);
    }

    [Fact]
    public void SwampStink_KeepsMonstersCalm_AndHeroesAwake()
    {
        var floor = Stage.Floor(DenizenId.SKELETON_CREW);
        var (_, plain) = Load(floor);
        var (campaign, play) = Load(floor, TrickId.SWAMP_STINK);
        foreach (var scene in new[] { plain, play })
        {
            Stage.Go(scene, 15, 16);
            Stage.Wait(scene, 6);
        }

        Assert.NotEqual(MonsterMood.CALM, plain.Monsters[0].Mood);
        Assert.Equal(MonsterMood.CALM, play.Monsters[0].Mood);
        Assert.NotEmpty(FloorPlay.DealsWith(play.Monsters[0])); // it can still trade
        Assert.Equal(4, play.Goblin.Presence.SmelledWithinM);
        Assert.Equal(0, plain.Goblin.Presence.SmelledWithinM);
        Assert.False(campaign.Run!.SpottedHere);
    }

    [Theory]
    [InlineData(3.5, true)]
    [InlineData(5, false)]
    public void HeroesSmellTheSwamp_EvenBehindTheirBacks(double metres, bool noticed)
    {
        // The hero at x 64 looks the other way, and the goblin lies still.
        var at = new WorldPoint(64 - metres, 10);
        var plain = Load(Samples.Floor(), State(Stage.Line(), at)).Play;
        var smelly = Load(Samples.Floor(), State(Stage.Line(), at), [TrickId.SWAMP_STINK]).Play;
        plain.Squads[0].Step(Samples.Tick, plain.Goblin.Presence);
        smelly.Squads[0].Step(Samples.Tick, smelly.Goblin.Presence);

        Assert.Equal(0, plain.Squads[0].Heroes[3].Meter);
        Assert.Equal(noticed, smelly.Squads[0].Heroes[3].Meter > 0);
    }

    [Fact]
    public void NobodyHome_MakesHeroesForgetTheirFirstHunt_OncePerFloor()
    {
        var floor = Samples.Floor(loot: Gem);
        var (campaign, play) = Load(floor, State(Stage.Hunters(8), Stage.Corridor), [TrickId.NOBODY_HOME]);
        Assert.True(play.Squads[0].IsHunting);

        play.Step(Samples.Tick, GoblinInput.Wait);
        Assert.False(play.Squads[0].IsHunting);
        Assert.False(campaign.Run!.SpottedHere);
        Assert.All(play.Squads[0].Heroes, hero => Assert.True(hero.Dazed));
        Assert.True(campaign.Run.FloorNow!.Forgotten);

        Assert.All(Stage.Reload(campaign, floor).Play.Squads[0].Heroes, hero => Assert.True(hero.Dazed));

        // They look around again after a while, and nothing saves the goblin a second time.
        for (var i = 0; i < 100 && !play.Squads[0].IsHunting; i++)
        {
            play.Step(Samples.Tick, new GoblinInput(1, 0, Stance.WALK));
        }

        Assert.True(play.Squads[0].IsHunting);
        play.Step(Samples.Tick, GoblinInput.Wait);
        Assert.True(play.Squads[0].IsHunting);
        Assert.True(campaign.Run!.SpottedHere);
    }

    [Fact]
    public void ThrownJunk_FellsTheFirstHeroInItsWay_AndBreaks()
    {
        var (campaign, play) = Load(Samples.Floor(), State(Rogue(6), Stage.Corridor), [TrickId.JUNK_THROWER], Hammer, Breastplate);
        var hero = play.Squads[0].Heroes.MinBy(hero => hero.Position.X)!;
        var aim = new WorldPoint(Stage.Corridor.X + 8, Stage.Corridor.Y);

        Assert.Equal("c0", play.Supplies.Junk!.Instance.InstanceId); // the cheaper one
        Assert.Same(hero, play.Supplies.HeroInTheWay(aim));
        Assert.True(play.Supplies.ThrowJunk("c0", aim));
        Assert.True(hero.Staggered);
        Assert.InRange(hero.StaggeredSeconds, 2.9, 3);
        var broken = Assert.Single(campaign.Run!.Dropped);
        Assert.Equal((ConditionTier.SHATTERED, hero.Position.Tile), (broken.Item.Condition, broken.Tile));

        Assert.False(play.Supplies.ThrowJunk("c1", aim)); // too soon
        Assert.False(play.Supplies.ThrowJunk("nothing", aim));
        play.Goblin.Run(5);
        Assert.True(play.Supplies.ThrowJunk("c1", new WorldPoint(36, 10))); // away from everybody
        Assert.Equal(1, play.Squads[0].Heroes.Count(other => other.Staggered));
        Assert.Null(play.Supplies.Junk);
    }

    [Fact]
    public void ThrownJunk_StopsAtAVanguard_WhoStaysUp()
    {
        var squad = Stage.Hunters(6) with
        {
            Heroes = [.. Stage.Hunters(6).Heroes.OrderBy(hero => hero.Position.X)],
        };
        var (_, play) = Load(Samples.Floor(), State(squad, Stage.Corridor), [TrickId.JUNK_THROWER], Hammer);
        var first = play.Squads[0].Heroes.MinBy(hero => hero.Position.X)!;
        Assert.False(first.Def.CanBeKnockedOver);

        Assert.True(play.Supplies.ThrowJunk("c0", new WorldPoint(Stage.Corridor.X + 9, Stage.Corridor.Y)));
        Assert.DoesNotContain(play.Squads[0].Heroes, hero => hero.Staggered);
    }

    [Fact]
    public void WithoutTheTrick_NothingIsJunk()
    {
        var (campaign, play) = Load(Samples.Floor(), [], Hammer);
        Assert.Null(play.Supplies.Junk);
        Assert.False(play.Supplies.ThrowJunk("c0", Stage.Corridor));
        Assert.Single(campaign.Run!.Sack.Items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InARiot_EveryoneNearAFallingHeroFallsToo(bool riot)
    {
        var (campaign, play) = Load(
            Samples.Floor(), State(Laden(Stage.Hunters(6)), Stage.Corridor), riot ? [TrickId.ONE_GOBLIN_RIOT] : []);
        var squad = play.Squads[0];
        var far = squad.Heroes[0];
        squad.Trip(squad.Heroes[^1], 5);

        // They stand one metre apart, and all but the last to fall were up.
        Assert.Equal(riot ? 4 : 1, squad.Heroes.Count(hero => hero.Staggered));
        Assert.Equal(riot ? 4 : 0, campaign.Run!.Dropped.Count);
        Assert.Equal(riot, far.Staggered);
    }

    [Fact]
    public void ARiot_ReachesSixMetres_AndTheLaterSquadToo()
    {
        var spread = Laden(Stage.Hunters(6));
        spread = spread with
        {
            Heroes = [.. spread.Heroes.Select((hero, i) => hero with { Position = new WorldPoint(46 + (4 * i), 10) })],
        };
        var (_, play) = Load(Samples.Floor(), State(spread, Stage.Corridor), [TrickId.ONE_GOBLIN_RIOT]);
        play.Squads[0].Trip(play.Squads[0].Heroes[0], 5);
        Assert.Equal([true, true, false, false], play.Squads[0].Heroes.Select(hero => hero.Staggered));
    }

    [Fact]
    public void ASlipperyGoblin_BlindsItsHunters_AndLosesItsBestThings()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Load(floor, State(Stage.Hunters(4), Stage.Corridor), [TrickId.SLIPPERY], Hammer, Dagger, "001", Breastplate);
        campaign.Hurt(campaign.Run!.Hp - 1, new TaxStatus());
        for (var i = 0; i < 200 && !campaign.Run.Slipped; i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }

        Assert.True(campaign.Run.Slipped);
        Assert.Null(play.Caught);
        Assert.Equal(25, campaign.Run.Hp);
        Assert.Equal(["c0", "c3"], campaign.Run.Dropped.Select(dropped => dropped.Item.InstanceId).Order());
        Assert.True(play.Squads[0].Heroes.Count(hero => hero.Blinded) >= 3);
    }

    [Fact]
    public void TheKingOfTheDump_SendsEveryOrdinaryMonster_AndNobodyIsLeftToTradeWith()
    {
        var floor = Stage.Floor(DenizenId.ORC_BRUISER, DenizenId.CRUCIBLE_OOZE, DenizenId.BARNABY) with
        {
            Contents = new DungeonContents([Gem], []),
        };
        var (_, plain) = Load(floor);
        var (campaign, play) = Load(floor, TrickId.KING_OF_THE_DUMP);
        Stage.Wait(plain, 2);
        Stage.Wait(play, 2);

        Assert.All(plain.Monsters, monster => Assert.Equal(MonsterMood.CALM, monster.Mood));
        Assert.All(play.Monsters, monster => Assert.Equal(
            monster.Def.Id == DenizenId.BARNABY ? MonsterMood.CALM : MonsterMood.ATTACKING, monster.Mood));
        Assert.All(play.Monsters.Where(monster => monster.Mood == MonsterMood.ATTACKING), monster => Assert.NotEqual(
            BribeResult.OK, play.Bribe(monster, FloorPlay.DealsWith(monster).FirstOrDefault(), BribePayment.Gold)));

        // They keep going in a loaded game.
        (_, play) = Stage.Reload(campaign, floor);
        Assert.Equal(2, play.Monsters.Count(monster => monster.Mood == MonsterMood.ATTACKING));
    }

    private static FloorState State(SquadSnapshot squad, WorldPoint goblin) =>
        new([squad], new HuntedGoblin(goblin, new Stamina(100, 5, false)));

    /// <summary>Everyone carries something.</summary>
    private static SquadSnapshot Laden(SquadSnapshot squad) => squad with
    {
        Heroes = [.. squad.Heroes.Select((hero, i) => hero with { Carried = [new ItemInstance($"h{i}", Dagger)] })],
    };

    /// <summary>The hunters of <see cref="Stage"/>, with the Vanguard at the back.</summary>
    private static SquadSnapshot Rogue(double metres)
    {
        var squad = Stage.Hunters(metres);
        var spots = squad.Heroes.Select(hero => hero.Position).ToArray();
        return squad with
        {
            Heroes = [.. squad.Heroes.Select((hero, i) => hero with { Position = spots[(i + spots.Length - 1) % spots.Length] })],
        };
    }

    private static (Campaign Campaign, FloorPlay Play) Load(RunFloor floor, params TrickId[] tricks) => Load(floor, null, tricks);

    private static (Campaign Campaign, FloorPlay Play) Load(RunFloor floor, TrickId[] tricks, params string[] carried) =>
        Load(floor, null, tricks, carried);

    private static (Campaign Campaign, FloorPlay Play) Load(
        RunFloor floor, FloorState? state, TrickId[]? tricks = null, params string[] carried)
    {
        var (campaign, _) = Stage.Start(floor, carried);
        if (state is not null)
        {
            campaign.Run!.KeepFloor(state);
        }

        var saved = campaign.ToState();
        campaign = new Campaign(
            saved with { Run = saved.Run! with { Tricks = tricks ?? [], PicksLeft = 0 } }, Samples.Catalog, Samples.Balance);
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
