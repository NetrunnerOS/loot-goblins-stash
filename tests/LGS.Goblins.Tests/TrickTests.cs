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

    [Fact]
    public void ALivingShadow_IsNotSeenInTheDark_WhileItStandsStill()
    {
        // They look along the corridor at the goblin, the Cleric from 4 m away. The Mage's light is dim there.
        var at = new WorldPoint(54, 10);
        var looking = Stage.Line() with
        {
            Heroes = [.. Stage.Line().Heroes.Select(hero => hero with
            {
                FacingDegrees = 180, Position = hero.Class == HeroClassId.CLERIC ? new WorldPoint(58, 10) : hero.Position,
            })],
        };
        Assert.True(Noticed(Samples.Floor(), looking));
        Assert.False(Noticed(Samples.Floor(), looking, TrickId.LIVING_SHADOW));

        // In bright light, or once they hunt it, the trick does nothing.
        var lit = Samples.Floor();
        lit = lit with
        {
            Dungeon = lit.Dungeon with
            {
                Mood = MoodId.BRIGHT_LIGHTS,
                Rooms = [.. lit.Dungeon.Rooms.Select(room => room with { Floor = room.Floor.Append(at.Tile).ToHashSet() })],
            },
        };
        Assert.True(Noticed(lit, looking, TrickId.LIVING_SHADOW));
        var hunting = looking with
        {
            Heroes = [.. looking.Heroes.Select(hero => hero with { Alert = HeroState.GOBLIN_HUNT, Meter = 90, LastKnown = at })],
        };
        var play = Load(Samples.Floor(), State(hunting, at), [TrickId.LIVING_SHADOW]).Play;
        play.Squads[0].Step(Samples.Tick, play.Goblin.Presence);
        Assert.Contains(play.Squads[0].Heroes, hero => hero.Meter > 90);

        play.Step(Samples.Tick, new GoblinInput(-1, 0, Stance.CROUCH));
        Assert.False(play.Goblin.Presence.OneWithTheShadows);

        bool Noticed(RunFloor floor, SquadSnapshot squad, params TrickId[] tricks)
        {
            var play = Load(floor, State(squad, at), tricks).Play;
            play.Squads[0].Step(Samples.Tick, play.Goblin.Presence);
            return play.Squads[0].Heroes.Any(hero => hero.Meter > 0);
        }
    }

    [Fact]
    public void ALoudMouth_SendsHeroesToLookSomewhereElse_EveryTwentySeconds()
    {
        var floor = Samples.Floor(loot: Gem);
        var (campaign, play) = Load(floor, State(Stage.Line(), Stage.Corridor), [TrickId.LOUD_MOUTH]);
        Assert.False(Load(floor, State(Stage.Line(), Stage.Corridor)).Play.ThrowVoice(new WorldPoint(60, 10)));

        // It comes from 15 m away at most, which is 9 m from the last in line and 15 m from the first.
        Assert.Equal(new WorldPoint(55, 10), play.Goblin.VoiceSpot(new WorldPoint(75, 10)));
        Assert.True(play.ThrowVoice(new WorldPoint(75, 10)));
        var squad = play.Squads[0];
        Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(squad.Heroes[3]));
        Assert.NotEqual(HeroState.INVESTIGATE, squad.StateOf(squad.Heroes[0]));
        Assert.Equal(new WorldPoint(55, 10), squad.Heroes[3].LastKnown);
        Assert.False(campaign.Run!.SpottedHere);

        Assert.False(play.ThrowVoice(new WorldPoint(30, 10)));
        Stage.Flee(play, 5);
        Assert.InRange(play.Goblin.VoiceSeconds, 14.9, 15.1);
        play.Goblin.Run(15);
        Assert.True(play.Goblin.CanThrowVoice);
        Assert.Throws<ArgumentOutOfRangeException>(() => play.ThrowVoice(new WorldPoint(double.NaN, 1)));

        // A wall stops it.
        Assert.True(play.Goblin.VoiceSpot(new WorldPoint(play.Goblin.Position.X, 500)).Y < 20);
        Assert.Equal(0, campaign.FeatOf(TrickId.LOUD_MOUTH).Done);
    }

    [Fact]
    public void TheSecondBasket_GoesHomeWithoutTheGoblin_AndRingsTheBell()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Load(floor, [TrickId.SECOND_BASKET], Dagger, Hammer, Breastplate);
        Assert.False(play.Goblin.CanSendBasket);
        Assert.False(play.SendBasket(["c0"])); // too far from it
        Stage.Go(play, 5, 9);
        Assert.True(play.Goblin.CanSendBasket);
        Assert.False(play.SendBasket(["c0", "c1"])); // five squares

        Assert.True(play.SendBasket(["c1"]));
        Assert.Equal("c1", Assert.Single(campaign.Run!.SentHome).InstanceId);
        Assert.False(play.Goblin.CanSendBasket);
        Assert.False(play.SendBasket(["c0"]));
        Assert.False(play.Goblin.DumbwaiterCalled);
        Assert.True(play.CallDumbwaiter()); // for the goblin itself

        // Nothing goes where the dumbwaiter is broken.
        var broken = floor with { Dungeon = floor.Dungeon with { Mood = MoodId.NO_WAY_HOME } };
        (_, play) = Load(broken, [TrickId.SECOND_BASKET], Dagger);
        Stage.Go(play, 5, 9);
        Assert.False(play.SendBasket(["c0"]));
    }

    [Fact]
    public void TheBasketsBell_CallsHeroes()
    {
        var near = Stage.Line() with
        {
            Heroes = [.. Stage.Line().Heroes.Select((hero, i) => hero with { Position = new WorldPoint(17, 5 + (2 * i)), OnRoute = 0 })], ProgressM = 0,
        };
        var (_, play) = Load(Samples.Floor(loot: Gem), State(near, new WorldPoint(5, 9)), [TrickId.SECOND_BASKET], Dagger);
        Assert.True(play.SendBasket(["c0"]));
        Assert.All(play.Squads[0].Heroes, hero => Assert.Equal(HeroState.INVESTIGATE, play.Squads[0].StateOf(hero)));
    }

    [Fact]
    public void ACurseLover_RunsOnCurses_AndIsNotBitten()
    {
        var bites = Samples.Catalog.Items.Values
            .First(item => item.Curse?.Effects.OfType<HpOnGridMoveCurseEffect>().Any() == true && item.Footprint.Cells <= 4).Id;
        var (hurt, plain) = Load(Samples.Floor(), [], bites);
        var (campaign, play) = Load(Samples.Floor(), [TrickId.CURSE_LOVER], bites);
        Assert.Equal(1.06, Metres(play) / Metres(plain), 6);

        var hp = campaign.Run!.Hp;
        Assert.Equal(SackResult.OK, Move(plain));
        Assert.Equal(SackResult.OK, Move(play));
        Assert.NotEmpty(plain.Curses);
        Assert.Empty(play.Curses);
        Assert.True(hurt.Run!.Hp < hp);
        Assert.Equal(hp, campaign.Run.Hp);

        static double Metres(FloorPlay play)
        {
            var before = play.Goblin.Position;
            play.Goblin.Run(0.5, new GoblinInput(1, 0, Stance.WALK));
            return play.Goblin.Position.DistanceTo(before);
        }

        static SackResult Move(FloorPlay play) => play.Rearrange("c0", SackArea.MAIN, new GridPoint(1, 1), 0);
    }

    [Fact]
    public void OldFriends_DoTheirDealForNothing()
    {
        var floor = Stage.Floor(DenizenId.ORC_BRUISER);
        var (_, plain) = Load(floor);
        var (campaign, play) = Load(floor, TrickId.OLD_FRIENDS);
        foreach (var scene in new[] { plain, play })
        {
            Stage.Go(scene, 14, 16);
        }

        Assert.Equal(BribeResult.CANNOT_AFFORD, plain.Bribe(plain.Monsters[0], MonsterDeal.GUARD, BribePayment.Free));

        // Orcs take no gold for this one, but they do it for a friend.
        Assert.False(FloorPlay.TakesGold(play.Monsters[0], MonsterDeal.ATTACK_HEROES));
        Assert.Equal(BribeResult.OK, play.Bribe(play.Monsters[0], MonsterDeal.ATTACK_HEROES, BribePayment.Free));
        Assert.Equal(MonsterMood.ATTACKING, play.Monsters[0].Mood);
        Assert.Equal(BribeResult.NO_DEAL, play.Bribe(play.Monsters[0], MonsterDeal.GUARD, BribePayment.Free));
        Assert.Equal((0, 1), (campaign.GoldGP, campaign.FeatOf(TrickId.OLD_FRIENDS).Done));
    }

    [Fact]
    public void FooledHeroes_CountForTheLoudMouth()
    {
        var floor = Samples.Floor(loot: Gem);
        var (campaign, play) = Load(floor, State(Stage.Line(), new WorldPoint(56, 10)), [], SupplyIds.DecoyCracker, TreasureIds.GoldTeeth);
        Assert.True(play.Supplies.Use("c0", new WorldPoint(60, 10)));
        var lured = play.Squads[0].Heroes.Count(hero => play.Squads[0].StateOf(hero) == HeroState.INVESTIGATE);
        Assert.True(lured > 0);
        Assert.Equal(lured, campaign.FeatOf(TrickId.LOUD_MOUTH).Done);

        play.Goblin.Run(5);
        Assert.True(play.Supplies.Use("c1", new WorldPoint(64, 10)));
        var baited = play.Squads[0].Heroes.Count(hero => hero.Baited);
        Assert.True(baited > 0);
        Assert.Equal(lured + baited, campaign.FeatOf(TrickId.LOUD_MOUTH).Done);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeavingWhileHunted_CountsForOverdrive(bool hunted)
    {
        var squad = hunted ? Stage.Hunters(0) : Stage.Line();
        var (campaign, play) = Load(Samples.Floor(loot: Gem), State(squad, new WorldPoint(5, 9)), [TrickId.DUMBWAITER_OVERDRIVE]);
        Assert.True(play.CallDumbwaiter());
        play.Goblin.Run(3);
        Assert.Equal(RunEnd.WENT_HOME, play.Goblin.Leave(FloorExit.HOME, new TaxStatus())!.End);
        Assert.Equal(hunted ? 1 : 0, campaign.FeatOf(TrickId.DUMBWAITER_OVERDRIVE).Done);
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
