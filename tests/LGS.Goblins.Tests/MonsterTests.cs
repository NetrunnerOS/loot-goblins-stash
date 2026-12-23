using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>Room 0 of the small floor, with one monster at (17, 17). The goblin starts at (9, 9).</summary>
public sealed class MonsterTests
{
    private const string Dagger = "002"; // clink 1
    private const string Helm = "023"; // clink 3
    private const string Token = "095";
    private const string Ribs = "093";
    private const string Goblet = "070"; // cursed

    private static readonly WorldPoint Post = new(17, 17);

    [Fact]
    public void Orcs_WaitFiveSecondsForTheirToll_ThenHitEveryTwoSeconds()
    {
        var (campaign, play) = Start(DenizenId.ORC_BRUISER);
        Wait(play, 10);
        Go(play, 14, 16);
        Wait(play, 3.5);
        Assert.Equal(MonsterMood.CALM, Only(play).Mood);

        // Stepping back starts their patience over.
        Go(play, 9, 9);
        Go(play, 14, 16);
        Wait(play, 5.2);
        Assert.Equal(MonsterMood.ANGRY, Only(play).Mood);
        Wait(play, 6);

        Assert.InRange(campaign.Run!.Hp, 60, 80);
        Assert.Equal(0, campaign.Run.Hp % 10);
    }

    [Fact]
    public void AnAngryGroup_GivesUpFarFromItsPost_AndGoesBack()
    {
        var (campaign, play) = Start(DenizenId.SKELETON_CREW);
        Go(play, 13, 15);
        Assert.Equal(MonsterMood.ANGRY, Only(play).Mood);

        Go(play, 40, 10);
        Wait(play, 10);

        Assert.Equal(MonsterMood.CALM, Only(play).Mood);
        Assert.InRange(Only(play).Position.DistanceTo(Post), 0, 1.5);
        Assert.True(campaign.Run!.Hp > 50);
    }

    [Fact]
    public void AnAngryGroup_ChasesWithoutStumblingBack()
    {
        var (_, play) = Start(DenizenId.SKELETON_CREW);
        Go(play, 13, 15);
        var monster = Only(play);
        Assert.Equal(MonsterMood.ANGRY, monster.Mood);
        var heading = double.NaN;
        var steps = 0;

        // Away from it, and never towards it.
        foreach (var corner in new[] { new WorldPoint(4, 15), new WorldPoint(3, 5), new WorldPoint(17, 4) })
        {
            while (play.Goblin.Position.DistanceTo(corner) >= 0.3)
            {
                var from = monster.Position;
                var goblin = play.Goblin.Position;
                play.Step(1 / 30.0, new GoblinInput(corner.X - goblin.X, corner.Y - goblin.Y, Stance.WALK));
                if (monster.Position == from)
                {
                    continue;
                }

                var now = from.DirectionTo(monster.Position);
                Assert.False(Math.Abs(Math.IEEERemainder(now - heading, 360)) > 120, $"Turned back at {from}.");
                heading = now;
                steps++;
            }
        }

        Assert.True(steps > 100);
    }

    [Fact]
    public void AnAngryGroup_CannotFollowIntoATunnel()
    {
        var (campaign, play) = Start(DenizenId.SKELETON_CREW, room: 0, tile: new GridPoint(8, 4));
        Go(play, 13, 4);
        Go(play, 17, 3);
        Go(play, 24, 3);
        var health = campaign.Run!.Hp;
        Wait(play, 6);

        Assert.Equal(health, campaign.Run.Hp);
        Assert.Equal(MonsterMood.CALM, Only(play).Mood);
    }

    [Theory]
    [InlineData(DenizenId.SKELETON_CREW, Token, false)]
    [InlineData(DenizenId.SKELETON_CREW, Dagger, true)]
    [InlineData(DenizenId.CRUCIBLE_OOZE, Dagger, false)]
    [InlineData(DenizenId.CRUCIBLE_OOZE, Helm, true)]
    [InlineData(DenizenId.HEX_WEAVER, Dagger, false)]
    [InlineData(DenizenId.HEX_WEAVER, "084", true)]
    [InlineData(DenizenId.CLOCKWORK_TAX_CUSTODIAN, Dagger, false)]
    [InlineData(DenizenId.CLOCKWORK_TAX_CUSTODIAN, "051", true)]
    [InlineData(DenizenId.SKITTER_QUEEN_VESPERA, Helm, false)]
    [InlineData(DenizenId.SUMP_WARDEN_MURK, Helm, false)]
    public void WhatTheGoblinCarries_CanProvokeAMonster(DenizenId id, string item, bool angry)
    {
        var (_, play) = Start(id, item);
        Go(play, 12, 15, Stance.CROUCH);

        Assert.Equal(angry ? MonsterMood.ANGRY : MonsterMood.CALM, Only(play).Mood);
    }

    [Theory]
    [InlineData(DenizenId.SKITTER_QUEEN_VESPERA)]
    [InlineData(DenizenId.SUMP_WARDEN_MURK)]
    public void AnOverloadedGoblin_ProvokesVesperaAndMurk(DenizenId id)
    {
        var (_, play) = Start(id, "034", "066");
        Assert.True(play.Goblin.Load.Ratio > 1);
        Go(play, 12, 15, Stance.CROUCH);

        Assert.Equal(MonsterMood.ANGRY, Only(play).Mood);
    }

    [Fact]
    public void VesperasBite_PoisonsForTenSeconds_EvenAfterReloading()
    {
        var floor = Floor(DenizenId.SKITTER_QUEEN_VESPERA, 0, new GridPoint(8, 8));
        var (campaign, play) = Start(floor, "034", "066");
        Go(play, 12, 15);
        for (var i = 0; i < 50 && campaign.Run!.PoisonSeconds == 0; i++)
        {
            Wait(play, Samples.Tick);
        }

        Assert.Equal(10, campaign.Run!.PoisonSeconds);
        Assert.Equal(90, campaign.Run.Hp);

        // Without her near, only the poison hurts: 2 health for each of 10 seconds.
        var state = campaign.ToState();
        campaign = new Campaign(state with { Run = state.Run! with { FloorNow = null } }, Samples.Catalog, Samples.Balance);
        play = new FloorPlay(campaign, Samples.Floor(), Samples.Catalog, Samples.Balance, new TaxStatus());
        Wait(play, 0.9);
        Assert.Equal(90, campaign.Run!.Hp);
        Wait(play, 0.1);
        Assert.Equal(88, campaign.Run.Hp);
        Wait(play, 9);
        Assert.Equal(70, campaign.Run.Hp);
        Wait(play, 5);
        Assert.Equal((70, 0.0), (campaign.Run.Hp, campaign.Run.PoisonSeconds));
    }

    [Fact]
    public void OtherMonsters_DoNotPoison()
    {
        var (campaign, play) = Start(DenizenId.SKELETON_CREW);
        Go(play, 14, 16);
        Wait(play, 3);
        Assert.True(campaign.Run!.Hp < 100);
        Assert.Equal(0, campaign.Run.PoisonSeconds);
    }

    [Fact]
    public void Poison_CanGetTheGoblinCaught()
    {
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        campaign.Hurt(97, new TaxStatus());
        campaign.Run!.Poison(10);
        var play = new FloorPlay(campaign, Samples.Floor(), Samples.Catalog, Samples.Balance, new TaxStatus());
        Wait(play, 2);
        Assert.Equal(RunEnd.CAUGHT, play.Caught!.End);
    }

    [Fact]
    public void TheTaxCustodian_HearsALoudGoblinFromAfar()
    {
        var (_, play) = Start(DenizenId.CLOCKWORK_TAX_CUSTODIAN, "034", Helm);
        Wait(play, 1);
        Assert.Equal(MonsterMood.CALM, Only(play).Mood);
        for (var i = 0; i < 10; i++)
        {
            play.Step(Samples.Tick, new GoblinInput(i % 2 == 0 ? 1 : -1, 0, Stance.SPRINT));
        }

        Assert.True(play.Goblin.Presence.NoiseRadiusM > 11.3, $"{play.Goblin.Presence.NoiseRadiusM}");
        Assert.Equal(MonsterMood.ANGRY, Only(play).Mood);
    }

    [Theory]
    [InlineData(DenizenId.TRAPSMITH, false, true)]
    [InlineData(DenizenId.CARRION_ROOKS, false, false)]
    [InlineData(DenizenId.CARRION_ROOKS, true, true)]
    public void TakingLoot_ProvokesTrapsmiths_AndRooksWhenABodyIsNear(DenizenId id, bool body, bool angry)
    {
        var floor = Floor(id, 0, new GridPoint(8, 8));
        floor = floor with
        {
            Contents = new DungeonContents(
                [new PlacedLoot(new ItemInstance("loot", Dagger), 0, new GridPoint(4, 5), false)],
                body ? [new FightMess(FightMessKind.BODY, 0, new GridPoint(5, 6))] : []),
        };
        var (_, play) = Start(floor);
        Assert.True(play.Goblin.PickUp("loot", SackArea.MAIN, new GridPoint(0, 0), 0));
        Wait(play, 1.1);

        Assert.Equal(angry ? MonsterMood.ANGRY : MonsterMood.CALM, Only(play).Mood);
    }

    [Fact]
    public void ABribe_IsCheckedBeforeAnythingIsPaid_AndMadeOnce()
    {
        var (campaign, play) = Start(DenizenId.ORC_BRUISER, Ribs, Dagger, Ribs);
        var orcs = Only(play);
        Assert.Equal(BribeResult.TOO_FAR, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c0")));
        Go(play, 14, 16);

        Assert.Equal(BribeResult.NO_DEAL, play.Bribe(orcs, MonsterDeal.GEM, BribePayment.With("c0")));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c1")));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.Health));
        Assert.Equal(BribeResult.CANNOT_AFFORD, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.Gold));
        Assert.Equal(3, campaign.Run!.Sack.Items.Count);

        // Paying also ends their anger.
        Wait(play, 5.2);
        Assert.Equal(MonsterMood.ANGRY, orcs.Mood);
        Assert.Equal(BribeResult.OK, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c0")));
        Assert.Equal(MonsterMood.GUARDING, orcs.Mood);
        Assert.Equal(["c1", "c2"], campaign.Run.Sack.Items.Select(item => item.Instance.InstanceId));
        Wait(play, 60);
        Assert.Equal(MonsterMood.CALM, orcs.Mood);
        Assert.Equal(BribeResult.NO_DEAL, play.Bribe(orcs, MonsterDeal.GUARD, BribePayment.With("c2")));
    }

    [Theory]
    [InlineData(GoblinVariantId.SNEAK, 40)]
    [InlineData(GoblinVariantId.HOBGOBLIN, 26)]
    public void Gold_BuysAnyDeal_AndTheHobgoblinPaysLess(GoblinVariantId goblin, int price)
    {
        var floor = Floor(DenizenId.SKELETON_CREW, 0, new GridPoint(5, 6));
        var campaign = new Campaign(new CampaignState(100, 0, 0, 1, [], null), Samples.Catalog, Samples.Balance);
        campaign.StartRun(goblin, 1, 1);
        var play = new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus());

        Assert.Equal(price, play.BribeGold);
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.IGNORE, BribePayment.Gold));
        Assert.Equal(100 - price, campaign.GoldGP);
        Wait(play, 5);
        Assert.Equal(MonsterMood.CALM, Only(play).Mood);
    }

    [Fact]
    public void TheRooks_TakeGoldTeeth_ButNoGold()
    {
        var floor = Floor(DenizenId.CARRION_ROOKS, 0, new GridPoint(5, 6));
        var campaign = new Campaign(new CampaignState(1000, 0, 0, 1, [], null), Samples.Catalog, Samples.Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 1);
        var play = new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus());

        Assert.False(FloorPlay.TakesGold(Only(play), MonsterDeal.GEM));
        Assert.Equal(BribeResult.NOT_ACCEPTED, play.Bribe(Only(play), MonsterDeal.GEM, BribePayment.Gold));
        Assert.Equal(1000, campaign.GoldGP);
        Assert.Empty(play.Goblin.LootInReach);
    }

    [Fact]
    public void TheLairOwners_KeepTheirSideOfTheDeal()
    {
        var (campaign, play) = Start(DenizenId.CRUCIBLE_OOZE, new GridPoint(5, 6), Ribs, Dagger);
        Assert.Equal(BribeResult.NO_USE, play.Bribe(Only(play), MonsterDeal.IMPROVE, BribePayment.With("c0")));
        Assert.Equal(BribeResult.NO_USE, play.Bribe(Only(play), MonsterDeal.IMPROVE, BribePayment.With("c0"), "c0"));
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.IMPROVE, BribePayment.With("c0"), "c1"));
        Assert.Equal(ConditionTier.MASTERWORK, campaign.Run!.Sack.Items.Single().Instance.Condition);

        (campaign, play) = Start(DenizenId.SKITTER_QUEEN_VESPERA, new GridPoint(5, 6), Ribs);
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.SILK_WRAP, BribePayment.With("c0")));
        Assert.Equal("105", play.Goblin.LootInReach.Single().Item.DefId);

        (campaign, play) = Start(DenizenId.CARRION_ROOKS, new GridPoint(5, 6), "044");
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.GEM, BribePayment.With("c0")));
        Assert.Contains(play.Goblin.LootInReach.Single().Item.DefId, new[] { "054", "055", "059", "062" });

        (campaign, play) = Start(DenizenId.HEX_WEAVER, new GridPoint(5, 6), "043", Goblet);
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.LIFT_CURSE, BribePayment.With("c0"), "c1"));
        var freed = campaign.Run!.Sack.Items.Single();
        Assert.Equal(260 * 1.4, new ValuationRules(Samples.Balance).GrossGP(new LootItem(freed.Def, freed.Instance)), 6);
    }

    [Fact]
    public void Murk_TakesLootHome_WhereGettingCaughtCannotLoseIt()
    {
        var (campaign, play) = Start(DenizenId.SUMP_WARDEN_MURK, new GridPoint(5, 6), Dagger, Helm);
        Assert.Equal(BribeResult.NO_USE, play.Bribe(Only(play), MonsterDeal.FERRY, BribePayment.Health));
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.FERRY, BribePayment.Health, "c1"));
        Assert.Equal(90, campaign.Run!.Hp);

        campaign = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var result = campaign.GetCaught(new TaxStatus());
        Assert.Equal(Helm, result.Kept.Single().DefId);
        Assert.Equal(Dagger, result.Lost.Single().DefId);
    }

    [Fact]
    public void ATrap_HurtsTheFirstHeroWhoStepsOnIt()
    {
        var floor = Floor(DenizenId.TRAPSMITH, 0, new GridPoint(5, 6));
        var (campaign, goblin) = Samples.Start(floor, carried: "097");
        var monsters = new MonstersOnFloor(campaign, campaign.Run!, floor, Samples.Catalog, Samples.Balance);
        var squad = new HeroSquad(floor.Dungeon, Samples.Catalog.Heroes, 1, Samples.Balance);
        Assert.True(goblin.WalkTo(squad.Heroes[0].Position));
        Assert.Equal(
            BribeResult.OK,
            monsters.Bribe(monsters.All[0], MonsterDeal.TRAP, BribePayment.With("c0"), [], goblin));

        // The trap is gone after the first hero.
        Assert.Single(monsters.Traps);
        monsters.Step(Samples.Tick, goblin, [squad]);
        monsters.Step(Samples.Tick, goblin, [squad]);
        Assert.Equal(40, squad.Heroes.Sum(hero => hero.MaxHealth - hero.Health));
        Assert.Empty(monsters.Traps);
    }

    [Fact]
    public void GuardingOrcs_StopHeroesInTheirRoom()
    {
        var floor = Floor(DenizenId.ORC_BRUISER, 1, new GridPoint(31, 4));
        var (campaign, play) = Start(floor, Ribs);
        Go(play, 56, 10);
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.GUARD, BribePayment.With("c0")));

        var front = play.Squads[0].Heroes[0].Position;
        Go(play, 54, 10, Stance.CROUCH);
        Wait(play, 30);
        Assert.Equal(front, play.Squads[0].Heroes[0].Position);
        Assert.Equal(100, campaign.Run!.Hp);
    }

    [Fact]
    public void BribedSkeletons_FightTheHeroes_AndAreGoneAfterwards()
    {
        var floor = Floor(DenizenId.SKELETON_CREW, 1, new GridPoint(31, 4));
        floor = floor with
        {
            // Something to keep the heroes on the floor.
            Contents = new DungeonContents([new PlacedLoot(new ItemInstance("gem", "059"), 1, new GridPoint(38, 8), false)], []),
        };
        var (campaign, play) = Start(floor, "096");
        play.Goblin.WalkTo(new WorldPoint(56, 10));
        Assert.Equal(BribeResult.OK, play.Bribe(Only(play), MonsterDeal.ATTACK_HEROES, BribePayment.With("c0")));
        Wait(play, 20);
        Assert.Equal(MonsterMood.ATTACKING, Only(play).Mood);

        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        play = new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, new TaxStatus());
        Wait(play, 20);
        Assert.Equal(MonsterMood.BEATEN, Only(play).Mood);
        Assert.True(play.Squads[0].Heroes.Sum(hero => hero.MaxHealth - hero.Health) >= 100);
    }

    [Fact]
    public void Reloading_DoesNotShakeOffAnAngryGroup()
    {
        var floor = Floor(DenizenId.SKELETON_CREW, 0, new GridPoint(8, 8));
        var (campaign, play) = Start(floor);
        Go(play, 13, 15);
        Assert.Equal(MonsterMood.ANGRY, Only(play).Mood);

        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, new TaxStatus());
        Assert.Equal(MonsterMood.ANGRY, Only(again).Mood);
        Assert.InRange(again.Goblin.Position.DistanceTo(play.Goblin.Position), 0, 3);
    }

    [Fact]
    public void Barnaby_OnlyTradesUpClose_AndIsNotAMonster()
    {
        var (_, play) = Start(DenizenId.BARNABY);
        Assert.Empty(play.Monsters);
        Assert.Null(play.Shop);
        Go(play, 15, 16);
        Assert.Equal(3, play.Shop!.Stock.Count);
    }

    private static Monster Only(FloorPlay play) => play.Monsters.Single();

    private static void Wait(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }
    }

    private static void Go(FloorPlay play, double x, double y, Stance stance = Stance.WALK)
    {
        for (var i = 0; i < 1000; i++)
        {
            var from = play.Goblin.Position;
            if (from.DistanceTo(new WorldPoint(x, y)) < 0.3)
            {
                return;
            }

            play.Step(Samples.Tick / 2, new GoblinInput(x - from.X, y - from.Y, stance));
        }

        Assert.Fail($"Cannot get to ({x}, {y}).");
    }

    private static RunFloor Floor(DenizenId id, int room, GridPoint tile)
    {
        var floor = Samples.Floor();
        return floor with { Population = floor.Population with { Denizens = [new PlacedDenizen(id, room, tile)] } };
    }

    private static (Campaign Campaign, FloorPlay Play) Start(DenizenId id, params string[] carried) =>
        Start(id, new GridPoint(8, 8), carried);

    private static (Campaign Campaign, FloorPlay Play) Start(DenizenId id, int room, GridPoint tile) =>
        Start(Floor(id, room, tile));

    private static (Campaign Campaign, FloorPlay Play) Start(DenizenId id, GridPoint tile, params string[] carried) =>
        Start(Floor(id, 0, tile), carried);

    /// <summary>Packs each item in the first spot where it fits.</summary>
    private static (Campaign Campaign, FloorPlay Play) Start(RunFloor floor, params string[] carried)
    {
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, floor.Dungeon.Seed);
        for (var i = 0; i < carried.Length; i++)
        {
            var item = new ItemInstance($"c{i}", carried[i]);
            var spots = from y in Enumerable.Range(0, 4) from x in Enumerable.Range(0, 5) from turn in new[] { 0, 90 } select (x, y, turn);
            Assert.Contains(spots, spot => run.Take(item, SackArea.MAIN, new GridPoint(spot.x, spot.y), spot.turn) == SackResult.OK);
        }

        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
