using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>
/// What perks change on the floor. Room 0 is at x 0 to 20 m, room 1 at 60 to 80 m, a vent joins them at y 3 m, and
/// the squad starts fighting orcs in the middle of room 1.
/// </summary>
public sealed class PerkTests
{
    private const string Dagger = "002";
    private const string Breastplate = "034"; // 7.5 kg, 280 GP, takes 5 s to strip
    private const string Lute = "072";
    private const string Ribs = "093";
    private const string Shroom = "088";
    private static readonly TaxStatus Tax = new();

    [Fact]
    public void TheSneak_CrouchesFaster_AndThePryRatIsFastInVents()
    {
        var plain = Metres(GoblinVariantId.ALCHEMIST, Stance.CROUCH, 5);
        Assert.Equal(1.2, Metres(GoblinVariantId.SNEAK, Stance.CROUCH, 5) / plain, 6);
        Assert.Equal(1, Metres(GoblinVariantId.SNEAK, Stance.WALK, 5) / Metres(GoblinVariantId.ALCHEMIST, Stance.WALK, 5), 6);

        // Goblins always crouch in vents.
        Assert.Equal(1.35, Metres(GoblinVariantId.PRY_RAT, Stance.CROUCH, 1, PerkIds.VentGremlin) / plain, 6);
        Assert.Equal(1, Metres(GoblinVariantId.PRY_RAT, Stance.CROUCH, 5, PerkIds.VentGremlin) / plain, 6);

        static double Metres(GoblinVariantId variant, Stance stance, int row, params int[] perks)
        {
            var (_, play) = Start(Samples.Floor(), variant, perks);
            Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(9, row))));
            Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(12, row)), Stance.CROUCH));
            var before = play.Goblin.Position;
            play.Goblin.Run(1, new GoblinInput(1, 0, stance));
            return play.Goblin.Position.DistanceTo(before);
        }
    }

    [Fact]
    public void GreedMomentum_CountsWhatIsInTheSack()
    {
        Assert.Equal(1, Speed(0) / Speed(0, Dagger), 6);
        Assert.Equal(1.03, Speed(PerkIds.GreedMomentum, Breastplate) / Speed(0, Breastplate), 6); // 280 GP less 15% is 238

        static double Speed(int perk, params string[] carried)
        {
            var (campaign, play) = Start(Samples.Floor(), GoblinVariantId.HOARDER, perk == 0 ? [] : [perk]);
            Carry(campaign.Run!, carried);
            var before = play.Goblin.Position;
            play.Goblin.Run(1, new GoblinInput(1, 0, Stance.WALK));
            return play.Goblin.Position.DistanceTo(before);
        }
    }

    [Fact]
    public void TheDumbwaiter_ComesSooner_AndRingsSofter()
    {
        var (_, play) = Start(Samples.Floor(), GoblinVariantId.PRY_RAT, PerkIds.DumbwaiterOverdrive);
        Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(2, 4))));

        Assert.Equal(6, play.Goblin.CallDumbwaiter()!.RadiusM, 9);
        play.Goblin.Run(2.9);
        Assert.False(play.Goblin.DumbwaiterHere);
        play.Goblin.Run(0.1);
        Assert.True(play.Goblin.CanLeave(FloorExit.HOME));
    }

    [Fact]
    public void LeavingOverloaded_IsPaidByTheLoadAtTheCallToo()
    {
        var early = Leave(carriedAtTheCall: true);
        Assert.True(early.Loot > 0);
        Assert.Equal(early.Loot / 2, early.Overload);
        Assert.Equal(early with { Overload = 0 }, Leave(carriedAtTheCall: false));

        static EarnedXp Leave(bool carriedAtTheCall)
        {
            var (campaign, play) = Start(Samples.Floor(), GoblinVariantId.SNEAK);
            Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(2, 4))));
            var run = campaign.Run!;
            if (carriedAtTheCall)
            {
                Fill(run);
            }

            Assert.True(play.CallDumbwaiter());
            play.Goblin.Run(8);
            if (!carriedAtTheCall)
            {
                Fill(run);
            }

            return play.Goblin.Leave(FloorExit.HOME, Tax)!.Xp;
        }

        static void Fill(Run run)
        {
            // 11.1 kg, on a Sneak whose safe load is 9.
            Carry(run, Breastplate);
            Assert.Equal(SackResult.OK, run.Take(new ItemInstance("r1", "107"), SackArea.MAIN, new GridPoint(3, 0), 0));
            Assert.Equal(SackResult.OK, run.Take(new ItemInstance("r2", "107"), SackArea.MAIN, new GridPoint(4, 0), 0));
        }
    }

    [Fact]
    public void StrippingABody_IsFasterForSomePerks_ButNeverUnderASecond()
    {
        var plate = new PlacedLoot(new ItemInstance("plate", Breastplate), 0, new GridPoint(5, 5), false);
        var strip = Samples.Catalog.Items[Breastplate].StripSeconds!.Value;
        Assert.Equal(strip, Seconds(GoblinVariantId.HOARDER, false), 9);
        Assert.Equal(strip * 0.75, Seconds(GoblinVariantId.SNEAK, false), 9);
        Assert.Equal(strip / 1.5, Seconds(GoblinVariantId.HOARDER, true), 9);
        Assert.Equal(strip * 0.75 / 1.5, Seconds(GoblinVariantId.SNEAK, true), 9);

        double Seconds(GoblinVariantId goblin, bool frenzy)
        {
            var floor = Samples.Floor(loot: plate);
            floor = floor with
            {
                Contents = floor.Contents with { Mess = [new FightMess(FightMessKind.BODY, 0, new GridPoint(6, 5))] },
            };
            var (_, play) = Start(floor, goblin, PerkIds.BloodInTheWater);
            if (frenzy)
            {
                play.Goblin.SmellBlood();
            }

            return play.Goblin.SecondsToTake(new LootOnFloor(plate.Item, plate.Tile));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(PerkIds.BloodInTheWater)]
    public void AFallenHero_MakesSprintingSilentForAWhile(int perk)
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.SNEAK, perk == 0 ? [] : [perk]);
        Sprint();
        Assert.True(play.Goblin.Presence.NoiseRadiusM > 0);

        play.Squads[0].Hurt(play.Squads[0].Heroes[3], 9999);
        Assert.Equal(0, play.Goblin.FrenzySeconds);
        FallInAFight();
        Sprint();
        Assert.Equal(perk == 0, play.Goblin.Presence.NoiseRadiusM > 0);
        if (perk == 0)
        {
            return;
        }

        // The cursed lute cannot be silenced.
        Carry(campaign.Run!, Lute);
        Assert.Equal(10, play.Goblin.Presence.NoiseRadiusM);
        campaign.Run!.LiftCurse("c0");
        play.Goblin.Run(9.9, GoblinInput.Wait);
        Sprint();
        Assert.True(play.Goblin.Presence.NoiseRadiusM > 0);

        void Sprint() => play.Goblin.Step(Samples.Tick, new GoblinInput(1, 0, Stance.SPRINT));

        // Every blow in a fight takes 25 health or more, so one of them ends a hero with 1 left.
        void FallInAFight()
        {
            var fallen = play.Squads[0].Heroes.Count(hero => hero.Fallen);
            foreach (var hero in play.Squads[0].Heroes.Where(hero => !hero.Fallen))
            {
                play.Squads[0].Hurt(hero, hero.Health - 1);
            }

            for (var i = 0; i < 80 && play.Squads[0].Heroes.Count(hero => hero.Fallen) == fallen; i++)
            {
                play.Step(Samples.Tick, GoblinInput.Wait);
            }

            Assert.True(play.Squads[0].Heroes.Count(hero => hero.Fallen) > fallen);
        }
    }

    [Fact]
    public void CrouchingStill_IsWhatTheShadowPerkNeeds()
    {
        var (_, play) = Start(Samples.Floor(), GoblinVariantId.SNEAK, 3);
        Assert.Equal(1, play.Goblin.Presence.ShadowSightMult);
        play.Goblin.Step(Samples.Tick, new GoblinInput(1, 0, Stance.CROUCH));
        Assert.Equal(1, play.Goblin.Presence.ShadowSightMult);
        play.Goblin.Step(Samples.Tick, GoblinInput.Wait);
        Assert.Equal(0.35, play.Goblin.Presence.ShadowSightMult);
    }

    [Fact]
    public void PlayingDead_LastsWhileLyingStill_AndNeedsAPause()
    {
        Assert.False(Start(Samples.Floor(), GoblinVariantId.SNEAK).Play.Goblin.PlayDead());
        var loot = new PlacedLoot(new ItemInstance("near", Dagger), 0, new GridPoint(4, 5), false);
        var goblin = Start(Samples.Floor(loot: loot), GoblinVariantId.SNEAK, PerkIds.PlayPossum).Play.Goblin;

        Assert.True(goblin.PlayDead());
        goblin.Run(20, new GoblinInput(0, 0, Stance.WALK));
        Assert.True(goblin.PlayingDead && goblin.Crouched && goblin.Presence.PlayingDead);
        Assert.False(goblin.PlayDead());

        goblin.Step(Samples.Tick, new GoblinInput(1, 0, Stance.WALK));
        Assert.False(goblin.PlayingDead);
        Assert.False(goblin.PlayDead());
        goblin.Run(24.9);
        Assert.True(goblin.PlayDead());

        Assert.True(goblin.PickUp("near", SackArea.MAIN, new GridPoint(0, 0), 0));
        Assert.False(goblin.PlayingDead);
    }

    [Fact]
    public void Velvet_StealsTheBestThing_FromABusyHero_Once()
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.SNEAK, PerkIds.VelvetFingers);
        var hero = Laden(play);
        Assert.Null(play.Tricks.StealTarget);
        Assert.False(play.Tricks.Steal());

        SneakUpOn(play, hero);
        Assert.Same(hero, play.Tricks.StealTarget);
        Assert.True(play.Tricks.Steal());
        Assert.Equal(GoblinTask.STEAL, play.Goblin.Task);
        play.Goblin.Run(0.9);
        Assert.Equal(2, hero.Carried.Count);
        play.Goblin.Run(0.1);

        Assert.Equal("best", play.Tricks.Stolen!.InstanceId);
        Assert.Equal("cheap", Assert.Single(hero.Carried).InstanceId);
        Assert.Equal("best", Assert.Single(campaign.Run!.Sack.Items).Instance.InstanceId);
        Assert.Null(play.Tricks.StealTarget);
        Assert.False(campaign.Run.SpottedHere);

        // Neither the hero nor the goblin has it twice after a load.
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, Busy(), Samples.Catalog, Samples.Balance, Tax);
        Assert.Equal("cheap", Assert.Single(again.Squads[0].Heroes.SelectMany(other => other.Carried)).InstanceId);
        Assert.Equal("best", Assert.Single(loaded.Run!.Sack.Items).Instance.InstanceId);
        Assert.Equal(1, again.Squads[0].Heroes.Count(other => other.Robbed));
    }

    [Theory]
    [InlineData("falls")]
    [InlineData("notices")]
    [InlineData("robbed")]
    public void Velvet_TakesNothing_WhenSomethingChangesInThatSecond(string what)
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.SNEAK, PerkIds.VelvetFingers);
        var hero = Laden(play);
        SneakUpOn(play, hero);
        Assert.True(play.Tricks.Steal());
        play.Goblin.Run(0.5);
        switch (what)
        {
            case "falls":
                play.Squads[0].Hurt(hero, 9999);
                break;
            case "notices":
                play.Squads[0].Hear(play.Goblin.Position, 0.5 + hero.Position.DistanceTo(play.Goblin.Position));
                break;
            default:
                play.Squads[0].Rob(hero, hero.Carried[0]);
                break;
        }

        play.Goblin.Run(1);
        Assert.Null(play.Goblin.Task);
        Assert.Null(play.Tricks.Stolen);
        Assert.Empty(campaign.Run!.Sack.Items);
    }

    [Fact]
    public void Velvet_WithAFullSack_LeavesTheThingAtTheGoblinsFeet()
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.SNEAK, PerkIds.VelvetFingers);
        var run = campaign.Run!;
        for (var i = 0; run.Sack.FindPlace(new ItemInstance($"d{i}", Dagger)) is { } place; i++)
        {
            Assert.Equal(SackResult.OK, run.Take(new ItemInstance($"d{i}", Dagger), place.Area, place.Origin, place.Rotation));
        }

        SneakUpOn(play, Laden(play));
        Assert.True(play.Tricks.Steal());
        play.Goblin.Run(1);

        Assert.Equal(new DroppedItem(new ItemInstance("best", "020"), play.Goblin.Position.Tile), Assert.Single(run.Dropped));
    }

    [Fact]
    public void ASnuffDart_PutsTheMagesLightOut_WithinSevenMetres()
    {
        Assert.Null(Start(Busy(), GoblinVariantId.SNEAK).Play.Tricks.LightTarget);
        var (_, play) = Start(Busy(), GoblinVariantId.SNEAK, PerkIds.SnuffDart);
        var mage = play.Squads[0].Heroes.Single(hero => hero.Def.CarriesLight);
        Assert.Null(play.Tricks.SnuffLight());

        Assert.True(play.Goblin.WalkTo(new WorldPoint(45, 10)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(mage.Position.X - 7.4, 10), Stance.CROUCH));
        Assert.Null(play.Tricks.LightTarget);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(mage.Position.X - 6, 10), Stance.CROUCH));

        Assert.Same(mage, play.Tricks.SnuffLight());
        Assert.True(mage.LightOut);
        Assert.Null(play.Tricks.SnuffLight());
        Assert.False(play.Squads[0].IsHunting);

        // The light is back after 8 s, but the next pebble takes 12.
        play.Goblin.Run(11.9);
        play.Squads[0].Step(8.1, null);
        Assert.Same(mage, play.Tricks.LightTarget);
        Assert.Null(play.Tricks.SnuffLight());
        play.Goblin.Run(0.1);
        Assert.Same(mage, play.Tricks.SnuffLight());
    }

    [Fact]
    public void AShoulderCharge_KnocksAHeroDown_AndTheirLootLoose()
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.HOARDER, PerkIds.ShoulderCharge);
        var run = campaign.Run!;
        Laden(play);
        Heavy(run);
        Assert.InRange(play.Goblin.Load.Ratio, 1, 1.2);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(50, 10)));
        var last = play.Squads[0].Heroes[^1];
        while (!play.Squads[0].Heroes.Any(hero => hero.Staggered) && play.Goblin.Position.X < 75)
        {
            play.Step(Samples.Tick, new GoblinInput(1, 0, Stance.SPRINT));
        }

        Assert.True(last.Staggered);
        Assert.InRange(play.Goblin.Position.DistanceTo(last.Position), 0, 2);
        Assert.Equal(HeroState.GOBLIN_HUNT, play.Squads[0].StateOf(last));
        Assert.Equal("best", Assert.Single(run.Dropped).Item.InstanceId);
        Assert.Equal("cheap", Assert.Single(last.Carried).InstanceId);
        Assert.True(run.SpottedHere);
        Assert.InRange(play.Goblin.ChargeSeconds, 24.8, 25);
        Assert.True(run.FloorNow!.Squads[0].Heroes[^1].StaggeredSeconds > 2.5);
    }

    [Theory]
    [InlineData(false, true, 2)] // light
    [InlineData(true, false, 2)] // without the perk
    [InlineData(true, true, 1)] // too short a run-up
    public void AShoulderCharge_NeedsAHeavyGoblin_AndARunUp(bool heavy, bool perk, double seconds)
    {
        var (campaign, play) = Start(Samples.Floor(), GoblinVariantId.HOARDER, perk ? [PerkIds.ShoulderCharge] : []);
        if (heavy)
        {
            Heavy(campaign.Run!);
        }

        Assert.True(play.Goblin.WalkTo(new WorldPoint(22, 10)));
        play.Goblin.Run(seconds, new GoblinInput(1, 0, Stance.SPRINT));
        Assert.Equal(Stance.SPRINT, play.Goblin.Stance);
        Assert.False(play.Goblin.CanRunOver);
        play.Goblin.Run(2 - seconds, new GoblinInput(1, 0, Stance.SPRINT));
        Assert.Equal(heavy && perk, play.Goblin.CanRunOver);
    }

    [Fact]
    public void ShatteredThings_CanBeCrushedIntoDust_WhichSlowsHeroes()
    {
        var (campaign, play) = Start(Busy(), GoblinVariantId.ALCHEMIST, PerkIds.VolatileRecycling);
        var run = campaign.Run!;
        run.Take(new ItemInstance("whole", Dagger), SackArea.MAIN, new GridPoint(0, 0), 0);
        run.Take(new ItemInstance("broken", Dagger) { Condition = ConditionTier.SHATTERED }, SackArea.MAIN, new GridPoint(1, 0), 0);
        var last = play.Squads[0].Heroes[^1];
        Assert.True(play.Goblin.WalkTo(new WorldPoint(45, 10)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(last.Position.X - 1, 10), Stance.CROUCH));

        Assert.False(play.Tricks.Crush("whole"));
        Assert.False(play.Tricks.Crush("nothing"));
        Assert.True(play.Tricks.Crush("broken"));
        play.Goblin.Run(1);
        Assert.Equal("whole", Assert.Single(run.Sack.Items).Instance.InstanceId);
        Assert.Equal(new DustPatch(play.Goblin.Position, 30), Assert.Single(play.Tricks.Dust));

        play.Tricks.Step(0.1);
        Assert.Equal(5, last.SlowSeconds);
        Assert.Equal(0, play.Squads[0].Heroes[0].SlowSeconds);

        play.Tricks.Step(20);
        play.Step(Samples.Tick, GoblinInput.Wait);
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, Busy(), Samples.Catalog, Samples.Balance, Tax);
        Assert.InRange(Assert.Single(again.Tricks.Dust).SecondsLeft, 9, 30);
        again.Tricks.Step(30);
        Assert.Empty(again.Tricks.Dust);
    }

    [Fact]
    public void OrcsFedWithStew_GuardTwiceAsLong()
    {
        Assert.Equal((BribeResult.OK, 40, "c1 c2"), Guard([], Ribs, Shroom, Dagger));
        Assert.Equal((BribeResult.OK, 80, "c2"), Guard(["c1"], Ribs, Shroom, Dagger));
        Assert.Equal((BribeResult.NO_USE, 0, "c0 c1 c2"), Guard(["c2"], Ribs, Shroom, Dagger));
        Assert.Equal((BribeResult.NO_USE, 0, "c0 c1 c2"), Guard(["c1"], Ribs, Shroom, Dagger, perk: false));

        static (BribeResult, int, string) Guard(
            string[] cookedWith, string meal, string herb, string other, bool perk = true)
        {
            var floor = Samples.Floor();
            floor = floor with
            {
                Population = floor.Population with
                {
                    Denizens = [new PlacedDenizen(DenizenId.ORC_BRUISER, 0, new GridPoint(5, 4))],
                },
            };
            var (campaign, play) = Start(floor, GoblinVariantId.ALCHEMIST, perk ? [PerkIds.BribeStew] : []);
            Carry(campaign.Run!, meal, herb, other);
            var result = play.Bribe(play.Monsters[0], MonsterDeal.GUARD, BribePayment.With("c0"), cookedWith);
            var left = string.Join(' ', campaign.Run!.Sack.Items.Select(item => item.Instance.InstanceId));

            // How long they guard, also when the game is loaded in between.
            campaign = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
            play = new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, Tax);
            var seconds = 0;
            for (; play.Monsters[0].Mood == MonsterMood.GUARDING; seconds++)
            {
                play.Step(1, GoblinInput.Wait);
            }

            return (result, seconds, left);
        }
    }

    [Fact]
    public void AVentGremlin_SeesTheWholeRoomFromTheEndOfAVent()
    {
        Assert.Equal((false, false), Peek());
        Assert.Equal((false, true), Peek(PerkIds.VentGremlin));

        static (bool Third, bool Second) Peek(params int[] perks)
        {
            var floor = Samples.Floor();
            var (campaign, play) = Start(floor, GoblinVariantId.PRY_RAT, perks);
            Assert.True(play.Goblin.WalkTo(new WorldPoint(17, 3)));
            return (SeesFrom(27), SeesFrom(28));

            // The corner of room 1 that nobody can see from inside the vent.
            bool SeesFrom(int tile)
            {
                Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(tile, 1)), Stance.CROUCH));
                var sight = new GoblinSight(play.Goblin, campaign.Run!, floor, Samples.Balance);
                var corner = new GridPoint(30, 9);
                Assert.Equal(sight.InSight.Contains(corner), sight.CanSee(WorldPoint.MiddleOf(corner)));
                Assert.Equal(sight.InSight.Contains(corner), sight.Explored.Contains(corner));
                return sight.InSight.Contains(corner);
            }
        }
    }

    [Fact]
    public void TheVulturesNose_SmellsBodiesThroughWalls_AndTheBestLootBesideThem()
    {
        var floor = Samples.Floor(loot:
        [
            new PlacedLoot(new ItemInstance("cheap", Dagger), 0, new GridPoint(1, 9), false),
            new PlacedLoot(new ItemInstance("best", "020"), 0, new GridPoint(0, 8), false),
            new PlacedLoot(new ItemInstance("apart", "046"), 0, new GridPoint(2, 6), false),
        ]);
        floor = floor with
        {
            Contents = floor.Contents with
            {
                Mess =
                [
                    new FightMess(FightMessKind.BODY, 0, new GridPoint(1, 8)),
                    new FightMess(FightMessKind.BODY, 0, new GridPoint(8, 1)),
                    new FightMess(FightMessKind.SCORCH_MARK, 0, new GridPoint(5, 5)),
                    new FightMess(FightMessKind.BODY, 1, new GridPoint(35, 5)),
                ],
            },
        };
        Assert.Empty(Start(floor, GoblinVariantId.SNEAK).Play.Tricks.Bodies);
        var (campaign, play) = Start(floor, GoblinVariantId.SNEAK, PerkIds.VulturesNose);
        Assert.Equal(
            [new BodyScent(new GridPoint(1, 8), Samples.Catalog.Items["020"].Tier), new BodyScent(new GridPoint(8, 1), null)],
            play.Tricks.Bodies);

        // Heroes who fell smell too, through the wall of a tunnel.
        campaign.Run!.HeroTakes(new ItemInstance("best", "020"));
        Assert.Equal(Samples.Catalog.Items[Dagger].Tier, play.Tricks.Bodies[0].Best);
        var vanguard = play.Squads[0].Heroes[0];
        play.Squads[0].Hurt(vanguard, 9999);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(17, 3)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(vanguard.Position.X - 12, 3), Stance.CROUCH));
        Assert.Contains(play.Tricks.Bodies, body => body.Tile == vanguard.Position.Tile);
    }

    private static void Carry(Run run, params string[] defIds)
    {
        var x = 0;
        for (var i = 0; i < defIds.Length; i++)
        {
            Assert.Equal(SackResult.OK, run.Take(new ItemInstance($"c{i}", defIds[i]), SackArea.MAIN, new GridPoint(x, 0), 0));
            x += Samples.Catalog.Items[defIds[i]].Footprint.Width;
        }
    }

    /// <summary>19.3 kg of the 18 that a Hoarder can carry with ease.</summary>
    private static void Heavy(Run run)
    {
        Carry(run, Breastplate, "039");
        Assert.Equal(SackResult.OK, run.Take(new ItemInstance("h", "014"), SackArea.MAIN, new GridPoint(4, 0), 0));
    }

    /// <summary>Gives the last hero in line two things to carry.</summary>
    private static Hero Laden(FloorPlay play)
    {
        var hero = play.Squads[0].Heroes[^1];
        play.Step(Samples.Tick, GoblinInput.Wait); // the fight begins
        hero.Loot.AddRange([new ItemInstance("cheap", Dagger), new ItemInstance("best", "020")]);
        return hero;
    }

    /// <summary>Moves only the goblin, to right behind a hero.</summary>
    private static void SneakUpOn(FloorPlay play, Hero hero)
    {
        Assert.True(play.Goblin.WalkTo(new WorldPoint(45, 10)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(hero.Position.X - 1.5, 10), Stance.CROUCH));
    }

    /// <summary>Monsters keep the heroes in the second room for half a minute.</summary>
    private static RunFloor Busy()
    {
        var floor = Samples.Floor();
        return floor with
        {
            Population = floor.Population with
            {
                Denizens = [new PlacedDenizen(DenizenId.ORC_BRUISER, 1, new GridPoint(38, 5))],
            },
        };
    }

    private static (Campaign Campaign, FloorPlay Play) Start(RunFloor floor, GoblinVariantId goblin, params int[] perks)
    {
        var campaign = new Campaign(
            new CampaignState(0, 0, 0, 1, [], null) { Perks = perks }, Samples.Catalog, Samples.Balance);
        campaign.Equip(goblin, perks);
        campaign.StartRun(goblin, 1, floor.Dungeon.Seed);
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, Tax));
    }
}
