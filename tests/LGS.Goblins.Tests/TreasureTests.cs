using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;
using static LGS.Goblins.Tests.Stage;

namespace LGS.Goblins.Tests;

/// <summary>Treasures that do something on the floor, see <see cref="Stage"/> for the scenes.</summary>
public sealed class TreasureTests
{
    private const string Hood = "037"; // cloth, 1 x 1
    private const string Dagger = "002";
    private const string Token = "095";

    [Fact]
    public void TheCompass_PointsAtTheDumbwaiter_FromTheStart()
    {
        Assert.Null(CompassPoint());
        Assert.Equal(new GridPoint(1, 4), CompassPoint(TreasureIds.StarCompass));

        static GridPoint? CompassPoint(params string[] carried)
        {
            var floor = Samples.Floor();
            var (campaign, play) = Start(floor, carried);
            return new GoblinSight(play.Goblin, campaign.Run!, floor, Samples.Balance).CompassPoint;
        }
    }

    [Fact]
    public void TheRibWand_KeepsSkeletonsCalm_AndSendsThemAtTheHeroes_OncePerFloor()
    {
        var floor = Floor(DenizenId.SKELETON_CREW, DenizenId.SKELETON_CREW);
        var (campaign, play) = Start(floor, TreasureIds.RibWand);
        Go(play, 15, 15);
        Wait(play, 3);
        Assert.All(play.Monsters, crew => Assert.Equal(MonsterMood.CALM, crew.Mood));

        Assert.True(play.WandReady);
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(play.Monsters[0], MonsterDeal.IGNORE, BribePayment.Wand));
        Assert.Equal(BribeResult.OK, play.Bribe(play.Monsters[0], MonsterDeal.ATTACK_HEROES, BribePayment.Wand));
        Assert.Equal(MonsterMood.ATTACKING, play.Monsters[0].Mood);
        Assert.Single(campaign.Run!.Sack.Items);

        (campaign, play) = Reload(campaign, floor);
        Go(play, 15, 15);
        Assert.False(play.WandReady);
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(play.Monsters[1], MonsterDeal.ATTACK_HEROES, BribePayment.Wand));
        Assert.Equal(MonsterMood.CALM, play.Monsters[1].Mood);

        // It works again on the next floor.
        campaign.Leave(FloorExit.DOWN, new TaxStatus());
        floor = floor with { Dungeon = floor.Dungeon with { FloorNumber = 2 } };
        Assert.True(new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()).WandReady);
    }

    [Theory]
    [InlineData(DenizenId.ORC_BRUISER, true)]
    [InlineData(DenizenId.SKELETON_CREW, false)]
    public void OnlySkeletons_ObeyAWand_ThatIsThere(DenizenId id, bool carried)
    {
        var (_, play) = Start(Floor(id), carried ? [TreasureIds.RibWand] : [Token]);
        Go(play, 13, 15);
        Assert.Equal(
            BribeResult.NOT_ACCEPTED, play.Bribe(play.Monsters[0], MonsterDeal.ATTACK_HEROES, BribePayment.Wand));
    }

    [Theory]
    [InlineData(Token)]
    [InlineData(TreasureIds.RibWand)]
    public void TheRapier_MakesSkeletonsAttackOnSight_WhateverElseIsInTheSack(string charm)
    {
        var (_, play) = Start(Floor(DenizenId.SKELETON_CREW), charm);
        Wait(play, 3);
        Assert.Equal(MonsterMood.CALM, play.Monsters[0].Mood);

        // The goblin stands 11 m away.
        (_, play) = Start(Floor(DenizenId.SKELETON_CREW), TreasureIds.SilveredRapier, charm);
        Wait(play, 3);
        Assert.Equal(MonsterMood.ANGRY, play.Monsters[0].Mood);
    }

    [Fact]
    public void ABribe_StillWorksWithTheRapier()
    {
        var (_, play) = Start(Floor(DenizenId.SKELETON_CREW), TreasureIds.SilveredRapier, Token);
        while (play.Monsters[0].Position.DistanceTo(play.Goblin.Position) > 7)
        {
            Wait(play, 0.1);
        }

        Assert.Equal(BribeResult.OK, play.Bribe(play.Monsters[0], MonsterDeal.IGNORE, BribePayment.With("c1")));
        Wait(play, 5);
        Assert.Equal(MonsterMood.CALM, play.Monsters[0].Mood);
    }

    [Fact]
    public void TheLantern_GlowsThroughTheSack_ExceptThroughCloth()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: [TreasureIds.WispLantern]);
        Assert.True(goblin.Glows);
        Assert.Equal(0.5, goblin.Presence.Glow);

        var run = campaign.Run!;
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("hood", Hood), SackArea.MAIN, new GridPoint(3, 3), 0));
        Assert.True(goblin.Glows);
        Assert.Equal(SackResult.OK, run.Rearrange("hood", SackArea.MAIN, new GridPoint(1, 0), 0));
        Assert.False(goblin.Glows);
        Assert.Equal(0, goblin.Presence.Glow);

        Assert.Equal(0, Samples.Start(Samples.Floor()).Goblin.Presence.Glow);
    }

    [Fact]
    public void TheLantern_ShowsCorridorsFromTwiceAsFar()
    {
        // The goblin stands at x 16, and the corridor starts at 20.
        Assert.Equal((23, 31), (Furthest(), Furthest(TreasureIds.WispLantern)));

        static double Furthest(params string[] carried)
        {
            var floor = Samples.Floor();
            var (campaign, goblin) = Samples.Start(floor, carried: carried);
            Assert.True(goblin.WalkTo(new WorldPoint(15.9, 9)));
            return new GoblinSight(goblin, campaign.Run!, floor, Samples.Balance).Explored
                .Where(tile => tile.Y is 4 or 5).Max(tile => WorldPoint.MiddleOf(tile).X);
        }
    }

    [Fact]
    public void TheChakram_Hums_UnlessItIsWrappedOrTouchesCloth()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: [TreasureIds.ClockworkChakram]);
        var (_, silent) = Samples.Start(Samples.Floor(), carried: []);
        goblin.Run(1);
        Assert.Equal(1, goblin.Presence.NoiseRadiusM);
        goblin.Run(1, new GoblinInput(0, 1, Stance.CROUCH));
        silent.Run(1, new GoblinInput(0, 1, Stance.CROUCH));
        Assert.True(goblin.Presence.NoiseRadiusM > silent.Presence.NoiseRadiusM + 1);

        var run = campaign.Run!;
        goblin.Run(1);
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("hood", Hood), SackArea.MAIN, new GridPoint(0, 2), 0));
        Assert.Equal(0, goblin.Presence.NoiseRadiusM);
        Assert.Equal(SackResult.OK, run.Rearrange("hood", SackArea.MAIN, new GridPoint(4, 3), 0));
        Assert.Equal(1, goblin.Presence.NoiseRadiusM);

        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("wax", SupplyIds.MuffleWax), SackArea.MAIN, new GridPoint(3, 3), 0));
        Assert.True(run.Wrap("wax", "c0"));
        Assert.Equal(0, goblin.Presence.NoiseRadiusM);
    }

    [Fact]
    public void TheRunehammer_SmashesAWallInOneSecond_JustAsLoud()
    {
        var (_, goblin) = Samples.Start(Samples.Floor(HiddenPassageKind.CRACKED_WALL), carried: [TreasureIds.Runehammer]);
        Assert.True(goblin.WalkTo(new WorldPoint(18.6, 17)));
        Assert.True(goblin.Open(OpeningMethod.SMASH));
        goblin.Run(0.9);
        Assert.Equal(20, goblin.Presence.NoiseRadiusM);
        Assert.False(goblin.PassageOpen);
        goblin.Run(0.1);
        Assert.True(goblin.PassageOpen);
    }

    [Fact]
    public void ASlam_KnocksOverHeroesWithin3Metres_ButNotTheVanguard_Every30Seconds()
    {
        // They stand 1.5, 2.5, 3.5 and 4.5 m away.
        var (campaign, play) = Load(Samples.Floor(), Corridor, Hunters(1.5), TreasureIds.Runehammer);
        var heroes = play.Squads[0].Heroes;
        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
        Assert.Equal([0, 2, 0, 0], heroes.Select(hero => hero.StaggeredSeconds));
        Assert.Equal(30, play.Goblin.SlamSeconds);
        Assert.Single(campaign.Run!.Sack.Items);

        Assert.False(play.Supplies.Use("c0", play.Goblin.Position));
        play.Goblin.Run(29.9);
        Assert.False(play.Supplies.Use("c0", play.Goblin.Position));
        play.Goblin.Run(0.1);
        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
    }

    [Fact]
    public void ASlam_IsHeardFar_AndStunsAngryMonsters()
    {
        var play = AtTheEnd(Samples.Floor(), new WorldPoint(52, 10), HeroState.DELVE, TreasureIds.Runehammer);
        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
        Assert.All(play.Squads[0].Heroes, hero => Assert.Equal((HeroState.INVESTIGATE, new WorldPoint(52, 10)), (hero.Alert, hero.LastKnown)));

        (_, play) = Start(Floor(DenizenId.SKELETON_CREW), TreasureIds.Runehammer);
        Go(play, 15, 16);
        Wait(play, 0.5);
        Assert.Equal(MonsterMood.ANGRY, play.Monsters[0].Mood);
        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
        Assert.True(play.Monsters[0].Stunned);
    }

    [Fact]
    public void GoldTeeth_StopTheNearestTwoHeroes_EvenInAChase()
    {
        var (campaign, play) = Load(Samples.Floor(), Corridor, Hunters(4), TreasureIds.GoldTeeth);
        Assert.True(play.Supplies.Use("c0", new WorldPoint(44, 10)));
        Assert.Equal([true, true, false, false], play.Squads[0].Heroes.Select(hero => hero.Baited));
        Assert.Empty(campaign.Run!.Sack.Items);

        var before = play.Squads[0].Heroes.Select(hero => hero.Position).ToArray();
        Flee(play, 3.9);
        Assert.Equal([true, true, false, false], play.Squads[0].Heroes.Select((hero, i) => hero.Position == before[i]));
        Flee(play, 1);
        Assert.All(play.Squads[0].Heroes.Take(2).Zip(before), pair => Assert.True(pair.First.Position.X < pair.Second.X));
    }

    [Fact]
    public void Acid_PutsTheOozeToSleep_ForAsLongAsTheGoblinIsThere()
    {
        var floor = Floor(DenizenId.CRUCIBLE_OOZE);
        var (campaign, play) = Start(floor, SupplyIds.LockAcid, TreasureIds.KettleHelm);

        // It is kept when it would hit nothing: the Ooze is 11 m away, and acid flies 8.
        Assert.Null(play.Supplies.OozeAt(new WorldPoint(9, 17)));
        Assert.False(play.Supplies.Use("c0", new WorldPoint(9, 17)));
        Assert.Equal(2, campaign.Run!.Sack.Items.Count);

        Go(play, 11, 13);
        Assert.Same(play.Monsters[0], play.Supplies.OozeAt(Post));
        Assert.True(play.Supplies.Use("c0", Post));
        Assert.Equal(MonsterMood.ASLEEP, play.Monsters[0].Mood);
        Assert.Empty(FloorPlay.DealsWith(play.Monsters[0]));

        // Metal in the sack would have made it angry.
        (campaign, play) = Reload(campaign, floor);
        Go(play, 15, 16);
        Wait(play, 20);
        Assert.Equal(MonsterMood.ASLEEP, play.Monsters[0].Mood);
        Assert.Equal(100, campaign.Run!.Hp);
        Assert.Null(play.Supplies.OozeAt(Post));
    }

    [Theory]
    [InlineData(MonsterMood.CALM, true)]
    [InlineData(MonsterMood.ASLEEP, false)]
    public void Heroes_DoNotFightAnOozeThatSleeps(MonsterMood mood, bool fight)
    {
        var state = new FloorState([Line(HeroState.COMBAT_ENGAGED)], new HuntedGoblin(new WorldPoint(9, 9), new Stamina(100, 5, false)))
        {
            Monsters = [new MonsterSnapshot(mood, new WorldPoint(75, 15), false)],
        };
        var (_, play) = Load(Floor(1, new GridPoint(37, 7), DenizenId.CRUCIBLE_OOZE), state);
        Wait(play, 0.1);
        Assert.Equal(fight, play.Squads[0].Activity == HeroState.COMBAT_ENGAGED);
        Assert.Equal(mood, play.Monsters[0].Mood);
    }

    [Theory]
    [InlineData(HexKind.LEAD_MARROW)]
    [InlineData(HexKind.RED_MIST)]
    public void AHex_HitsTheNearestSquad_FromAnywhere(HexKind kind)
    {
        // From (9, 9) to heroes at x 64 to 70.
        var (campaign, play) = Load(Samples.Floor(), new WorldPoint(9, 9), Line(), SupplyIds.EffigyHex, Dagger);
        Assert.False(play.Supplies.CastHex("c1", kind));
        Assert.True(play.Supplies.CastHex("c0", kind));
        Assert.Equal("c1", Assert.Single(campaign.Run!.Sack.Items).Instance.InstanceId);
        Assert.All(play.Squads[0].Heroes, hero => Assert.Equal(
            (kind == HexKind.LEAD_MARROW, kind == HexKind.RED_MIST), (hero.SlowSeconds == 20, hero.Raging)));
        Assert.False(play.Supplies.CastHex("c0", kind));
    }

    [Fact]
    public void ATwitchingBody_DrawsThem_WhenThereIsOne()
    {
        var (_, play) = Load(Samples.Floor(), new WorldPoint(9, 9), Line(), SupplyIds.EffigyHex);
        Assert.False(play.Supplies.CanHex(HexKind.CORPSE_TWITCH));
        Assert.True(play.Supplies.CanHex(HexKind.LEAD_MARROW));
        Assert.False(play.Supplies.CastHex("c0", HexKind.CORPSE_TWITCH));

        var body = new GridPoint(32, 8);
        var floor = Samples.Floor();
        floor = floor with
        {
            Contents = floor.Contents with
            {
                Mess = [new FightMess(FightMessKind.BODY, 0, new GridPoint(2, 2)), new FightMess(FightMessKind.BODY, 1, body)],
            },
        };
        (_, play) = Load(floor, new WorldPoint(9, 9), Line(), SupplyIds.EffigyHex);
        Assert.True(play.Supplies.CastHex("c0", HexKind.CORPSE_TWITCH));
        Assert.All(play.Squads[0].Heroes, hero =>
            Assert.Equal((HeroState.INVESTIGATE, WorldPoint.MiddleOf(body)), (hero.Alert, hero.LastKnown)));
    }

    [Fact]
    public void Chalk_KeepsTheNewestThreeMarks_AndIsNotUsedUp()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Start(floor, SupplyIds.ChalkStub);
        var spots = new List<WorldPoint>();
        for (var i = 0; i < 4; i++)
        {
            spots.Add(play.Goblin.Position);
            Assert.True(play.Supplies.Use("c0", Post));
            Go(play, 9 + (2 * i), 5);
            Wait(play, 1);
        }

        Assert.Equal(spots.Skip(1), play.Supplies.Marks);
        Assert.Single(campaign.Run!.Sack.Items);
        Assert.Equal(spots.Skip(1), Reload(campaign, floor).Play.Supplies.Marks);
    }

    [Fact]
    public void Orcs_GuardForAKettleHelm_ButFightTheHeroesForAHornedOne()
    {
        Assert.Equal([MonsterDeal.GUARD, MonsterDeal.ATTACK_HEROES], FloorPlay.DealsWith(Orcs().Monsters[0]));

        var play = Orcs(TreasureIds.KettleHelm, SupplyIds.TrophyHelm);
        var orcs = play.Monsters[0];
        Assert.False(FloorPlay.TakesGold(orcs, MonsterDeal.ATTACK_HEROES));
        Assert.True(FloorPlay.TakesGold(orcs, MonsterDeal.GUARD));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(orcs, MonsterDeal.ATTACK_HEROES, BribePayment.Gold));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(orcs, MonsterDeal.ATTACK_HEROES, BribePayment.With("c0")));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c1")));
        Assert.Equal(BribeResult.OK, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c0")));
        Assert.Equal(MonsterMood.GUARDING, orcs.Mood);

        play = Orcs(SupplyIds.TrophyHelm);
        Assert.Equal(BribeResult.OK, play.Bribe(play.Monsters[0], MonsterDeal.ATTACK_HEROES, BribePayment.With("c0")));
        Assert.Equal(MonsterMood.ATTACKING, play.Monsters[0].Mood);

        // They fight for 30 seconds and are gone.
        Wait(play, 29);
        Assert.Equal(MonsterMood.ATTACKING, play.Monsters[0].Mood);
        Wait(play, 10);
        Assert.Equal(MonsterMood.BEATEN, play.Monsters[0].Mood);
        Assert.Contains(play.Squads[0].Heroes, hero => hero.Health < hero.MaxHealth);

        static FloorPlay Orcs(params string[] carried)
        {
            // The gem keeps the heroes on the floor, in the same room.
            var floor = Floor(1, new GridPoint(31, 4), DenizenId.ORC_BRUISER);
            floor = floor with
            {
                Contents = new DungeonContents([new PlacedLoot(new ItemInstance("gem", "059"), 1, new GridPoint(38, 8), false)], []),
            };
            var (_, play) = Start(floor, carried);
            play.Goblin.WalkTo(new WorldPoint(56, 10));
            return play;
        }
    }

    [Fact]
    public void Trapsmiths_BuyACrossbow_AndStillLayTheirTrap()
    {
        var (campaign, play) = Start(Floor(DenizenId.TRAPSMITH), TreasureIds.SnappedCrossbow, Dagger, "048");
        var smith = play.Monsters[0];
        Assert.Null(play.OfferFor(smith, "c0")); // too far away
        Assert.False(play.SellTo(smith, "c0"));

        Go(play, 11, 13);
        var price = play.OfferFor(smith, "c0")!.Value;
        Assert.Equal((int)Math.Floor(Samples.Catalog.Items[TreasureIds.SnappedCrossbow].BaseGP * 1.5), price);
        Assert.Null(play.OfferFor(smith, "c1"));
        Assert.True(play.SellTo(smith, "c0"));
        Assert.Equal(price, campaign.GoldGP);
        Assert.False(smith.Bribed);
        Assert.Equal([MonsterDeal.TRAP], FloorPlay.DealsWith(smith));
    }

    [Fact]
    public void AngryTrapsmiths_BuyNothing()
    {
        var floor = Floor(DenizenId.TRAPSMITH);
        floor = floor with
        {
            Contents = floor.Contents with { Loot = [new PlacedLoot(new ItemInstance("loot", Dagger), 0, new GridPoint(5, 6), false)] },
        };
        var (_, play) = Start(floor, TreasureIds.SnappedCrossbow);
        Go(play, 11, 13);
        Assert.True(play.Goblin.PickUp("loot", SackArea.MAIN, new GridPoint(4, 0), 0));
        Wait(play, 1.2);
        Assert.Equal(MonsterMood.ANGRY, play.Monsters[0].Mood);
        Assert.Null(play.OfferFor(play.Monsters[0], "c0"));
    }

    [Fact]
    public void AWritNextToAHero_BringsTheCustodianFromAnywhere_AndHeGoesForThatHero()
    {
        // The Custodian is in the first room, 50 m away.
        var floor = Floor(DenizenId.CLOCKWORK_TAX_CUSTODIAN);
        var (campaign, play) = Load(floor, new WorldPoint(62, 12), Line(), TreasureIds.RoyalWrit);
        var framed = play.Squads[0].Heroes[3];
        Assert.InRange(framed.Position.DistanceTo(play.Goblin.Position), 0, 4);
        Assert.Equal(SackResult.OK, play.Drop("c0"));

        var custodian = play.Monsters[0];
        Assert.Equal((MonsterMood.ATTACKING, "hero0.CLERIC", true), (custodian.Mood, custodian.Prey, custodian.Bribed));
        Assert.Empty(campaign.Run!.Sack.Items);
        Assert.Empty(campaign.Run.Dropped);

        (_, play) = Reload(campaign, floor);
        Assert.Equal((MonsterMood.ATTACKING, "hero0.CLERIC"), (play.Monsters[0].Mood, play.Monsters[0].Prey));
    }

    [Theory]
    [InlineData(DenizenId.CLOCKWORK_TAX_CUSTODIAN, 52, TreasureIds.RoyalWrit)] // no hero near
    [InlineData(DenizenId.ORC_BRUISER, 62, TreasureIds.RoyalWrit)] // no Custodian
    [InlineData(DenizenId.CLOCKWORK_TAX_CUSTODIAN, 62, Dagger)] // no writ
    public void OtherwiseADropIsJustADrop(DenizenId id, double x, string item)
    {
        var (campaign, play) = Load(Floor(id), new WorldPoint(x, 11), Line(), item);
        Assert.Equal(SackResult.OK, play.Drop("c0"));
        Assert.Equal("c0", Assert.Single(campaign.Run!.Dropped).Item.InstanceId);
        Assert.Equal(MonsterMood.CALM, play.Monsters[0].Mood);
    }

    [Fact]
    public void AWrit_AlsoMovesACustodianWhoHasMadeHisDeal()
    {
        var state = new FloorState([Line()], new HuntedGoblin(new WorldPoint(62, 12), new Stamina(100, 5, false)))
        {
            Monsters = [new MonsterSnapshot(MonsterMood.CALM, Post, Bribed: true)],
        };
        var (_, play) = Load(Floor(DenizenId.CLOCKWORK_TAX_CUSTODIAN), state, TreasureIds.RoyalWrit);
        Assert.Empty(FloorPlay.DealsWith(play.Monsters[0]));
        Assert.Equal(SackResult.OK, play.Drop("c0"));
        Assert.Equal(MonsterMood.ATTACKING, play.Monsters[0].Mood);
    }
}
