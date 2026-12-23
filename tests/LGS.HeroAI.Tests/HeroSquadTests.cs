using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.HeroAI.Tests;

public sealed class HeroSquadTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(12)]
    public void WithNoGoblin_TheSquadWalksTheWholeRouteInLine(int floor)
    {
        for (var seed = 0; seed < 25; seed++)
        {
            var dungeon = Samples.Generate(floor, seed);
            var squad = Samples.Squad(dungeon);
            squad.Run((squad.RouteLengthM / 2.1) + 1);

            Assert.Equal(squad.RouteLengthM, squad.ProgressM);
            Assert.Equal(new HeroMap(dungeon).Route[^1], squad.Heroes[0].Position);
            Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.EXTRACT, squad.StateOf(hero)));
            Assert.True(squad.IsOver);
            Assert.All(
                squad.Heroes.Zip(squad.Heroes.Skip(1)),
                pair => Assert.InRange(pair.First.Position.DistanceTo(pair.Second.Position), 1.4, 2.0001));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public void MeetingAGoblin_HeroesStayOnOpenFloorAndFinishTheRoute(int floor)
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var dungeon = Samples.Generate(floor, seed);
            var map = new HeroMap(dungeon);
            var squad = Samples.Squad(dungeon, level: 5);
            var spot = map.Route[map.Route.Count / 2];
            var hunted = 0.0;
            for (var time = 0.0; squad.ProgressM < squad.RouteLengthM; time += Samples.Tick)
            {
                Assert.True(time < 400, $"Floor {floor}, seed {seed}: the squad got stuck.");
                var before = squad.Heroes.Select(hero => hero.Position).ToArray();
                squad.Step(Samples.Tick, hunted < 3 ? Samples.Standing(spot.X, spot.Y) : null);
                hunted += squad.Heroes.Any(hero => squad.StateOf(hero) == HeroState.GOBLIN_HUNT) ? Samples.Tick : 0;
                Assert.All(squad.Heroes.Zip(before), pair =>
                {
                    Assert.True(map.CanSee(pair.Second, pair.First.Position), "A hero walked through a wall.");
                    Assert.InRange(
                        pair.First.Position.DistanceTo(pair.Second),
                        0,
                        (pair.First.ChaseMetresPerSecond * Samples.Tick) + 1e-6);
                });
            }

            Assert.True(hunted >= 3);
        }
    }

    [Fact]
    public void ANoise_DrawsOnlyTheHeroWhoHeardIt_AndTheyRejoinTheLine()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        Assert.Equal(20.5, squad.Heroes[0].Position.X, 6);

        squad.Step(Samples.Tick, new GoblinPresence(new WorldPoint(26, 6), Visibility: 0, NoiseRadiusM: 6));
        Assert.Equal(HeroState.INVESTIGATE, squad.State(HeroClassId.VANGUARD));
        Assert.Equal(45, squad.Get(HeroClassId.VANGUARD).Meter);
        Assert.All(squad.Heroes.Skip(1), hero => Assert.Equal(HeroState.DELVE, squad.StateOf(hero)));

        // About 3 s to walk there, then 10 s of looking around, while the others carry on.
        squad.Run(12);
        Assert.Equal(HeroState.INVESTIGATE, squad.State(HeroClassId.VANGUARD));
        Assert.Equal(new WorldPoint(26, 6), squad.Get(HeroClassId.VANGUARD).Position);
        Assert.True(squad.Get(HeroClassId.ROGUE).Position.X > 40);

        // The others have reached the end by now, and wait there.
        squad.Run(2);
        Assert.Equal(HeroState.EXTRACT, squad.State(HeroClassId.VANGUARD));
        squad.Run(10);
        Assert.Equal(50, squad.Get(HeroClassId.VANGUARD).Position.X, 6);
        Assert.Equal(48, squad.Get(HeroClassId.ROGUE).Position.X, 6);
    }

    [Fact]
    public void AHuntingHero_ShoutsSoOthersComeLooking_ButOnlyHuntOnceTheyNotice()
    {
        // Only the Vanguard can see: the rest are blinded.
        var squad = Samples.Squad();
        foreach (var hero in squad.Heroes.Skip(1))
        {
            hero.BlindSeconds = 1000;
        }

        var goblin = Samples.Standing(14, 6);
        while (squad.State(HeroClassId.VANGUARD) != HeroState.GOBLIN_HUNT)
        {
            squad.Step(Samples.Tick, goblin);
        }

        Assert.All(squad.Heroes.Skip(1), hero =>
        {
            Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(hero));
            Assert.Equal(70, hero.Meter);
            Assert.Equal(goblin.Position, hero.LastKnown);
        });
        squad.Run(3, goblin);
        Assert.All(squad.Heroes.Skip(1), hero => Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(hero)));

        foreach (var hero in squad.Heroes)
        {
            hero.BlindSeconds = 0;
        }

        // Long enough for heroes searching with their backs turned to look round.
        squad.Run(10, goblin);
        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(hero)));
    }

    [Theory]
    [InlineData(20, 6, 34.9, 6, true)] // 14.9 m in the open.
    [InlineData(20, 6, 35.1, 6, false)]
    [InlineData(16, 10, 23, 6, true)] // 8.1 m, around the corner of the corridor.
    [InlineData(16, 10, 24, 6, false)] // 8.9 m.
    public void AShout_CarriesLessFarThroughWalls(double x, double y, double otherX, double otherY, bool heard)
    {
        var squad = Samples.Squad();
        var shouter = squad.Get(HeroClassId.VANGUARD);
        shouter.Position = new WorldPoint(x, y);
        shouter.FacingDegrees = 180;
        shouter.Meter = 99.9;
        foreach (var hero in squad.Heroes.Skip(1))
        {
            hero.Position = new WorldPoint(otherX, otherY);
            hero.BlindSeconds = 1000;
        }

        squad.Step(Samples.Tick, new GoblinPresence(new WorldPoint(x - 1, y), Visibility: 1, NoiseRadiusM: 0));

        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(shouter));
        Assert.Equal(
            heard ? HeroState.INVESTIGATE : HeroState.DELVE,
            squad.State(HeroClassId.ROGUE));
    }

    [Fact]
    public void StayingOutOfSight_LosesTheHuntersAfterFiveSeconds()
    {
        var squad = Samples.Squad();
        while (squad.Heroes.Any(hero => squad.StateOf(hero) != HeroState.GOBLIN_HUNT))
        {
            squad.Step(Samples.Tick, Samples.Standing(16, 6));
        }

        squad.Run(4.8);
        Assert.Contains(squad.Heroes, hero => squad.StateOf(hero) == HeroState.GOBLIN_HUNT);
        squad.Run(0.4);
        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(hero)));
        squad.Run(10.2);
        Assert.All(squad.Heroes, hero => Assert.Equal(HeroState.DELVE, squad.StateOf(hero)));
        squad.Run(30);
        Assert.Equal(squad.RouteLengthM, squad.ProgressM);
    }

    [Fact]
    public void PlayingDead_FoolsEveryoneButARogueWhoIsClose()
    {
        var squad = Samples.Squad();
        var rogue = squad.Get(HeroClassId.ROGUE);
        squad.Step(Samples.Tick, Samples.Standing(rogue.Position.X + 4.5, 6, playingDead: true));
        Assert.All(squad.Heroes, hero => Assert.Equal(0, hero.Meter));

        squad.Step(Samples.Tick, Samples.Standing(rogue.Position.X + 3, 6, playingDead: true));
        Assert.All(squad.Heroes, hero => Assert.Equal(hero == rogue, hero.Meter > 0));
    }

    [Fact]
    public void PlayingDead_DoesNotFoolAHunter()
    {
        var squad = Samples.Squad();
        while (!squad.IsHunting)
        {
            squad.Step(Samples.Tick, Samples.Standing(16, 6));
        }

        var hunter = squad.Heroes.First(hero => squad.StateOf(hero) == HeroState.GOBLIN_HUNT);
        squad.Run(8, Samples.Standing(16, 6, playingDead: true));

        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(hunter));
    }

    [Theory]
    [InlineData(18, 1)] // bright
    [InlineData(24, 0.35)] // dim
    [InlineData(28, 0.35)] // dark
    public void Shadows_HelpOnlyOutsideBrightLight(double x, double mult)
    {
        // Nothing fades, so that the share can be measured.
        var tuning = Samples.WithTuning(("detection.decayPerSecond", 0));
        var plain = Samples.Squad(tuning: tuning);
        var hidden = Samples.Squad(tuning: tuning);
        plain.Step(Samples.Tick, Samples.Standing(x, 6));
        hidden.Step(Samples.Tick, Samples.Standing(x, 6) with { ShadowSightMult = 0.35 });

        Assert.True(plain.Heroes[0].Meter > 0);
        Assert.Equal(mult, hidden.Heroes[0].Meter / plain.Heroes[0].Meter, 6);
    }

    [Fact]
    public void ASlowedHero_FallsBehind_AlsoAfterALoad()
    {
        var squad = Samples.Squad();
        var mage = squad.Get(HeroClassId.MAGE);
        squad.Run(3);
        var gap = squad.ProgressM - mage.OnRoute;
        squad.Slow(mage, 3);
        squad = new HeroSquad(Samples.Straight, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance);
        mage = squad.Get(HeroClassId.MAGE);
        Assert.Equal(3, mage.SlowSeconds);

        // The line waits for nobody it is not held up with.
        squad.Run(2);
        Assert.InRange(mage.SlowSeconds, 0.99, 1.01);
        var before = mage.Position;
        squad.Run(0.1);
        Assert.InRange(before.DistanceTo(mage.Position), 0, mage.ChaseMetresPerSecond * 0.1 * 0.61);
        squad.Run(5);
        Assert.Equal(0, mage.SlowSeconds);
        Assert.Equal(gap!.Value, squad.ProgressM - mage.OnRoute!.Value, 6);
    }

    [Fact]
    public void ALightPutOut_ComesBackByItself()
    {
        var squad = Samples.Squad();
        var mage = squad.Get(HeroClassId.MAGE);
        squad.PutOutLight(mage, 8);

        squad.Run(7.8);
        Assert.Equal(TileLight.DARK, squad.LightAt(mage.Position));
        squad.Run(0.3);
        Assert.Equal(TileLight.TORCHLIT, squad.LightAt(mage.Position));
    }

    [Fact]
    public void BlindingTheMage_TurnsTheirLightOut()
    {
        var squad = Samples.Squad();
        Assert.Equal(TileLight.TORCHLIT, squad.LightAt(new WorldPoint(19, 6)));
        Assert.Equal(TileLight.DIM, squad.LightAt(new WorldPoint(25, 6)));
        Assert.Equal(TileLight.DARK, squad.LightAt(new WorldPoint(27, 6)));

        squad.Blind(squad.Get(HeroClassId.MAGE), 3.5);
        Assert.Equal(TileLight.DARK, squad.LightAt(new WorldPoint(11, 6)));
    }

    [Theory]
    [InlineData(2.5, TileLight.DARK)]
    [InlineData(4, TileLight.TORCHLIT)]
    public void ACursedBook_PutsOutATorchNearby_UntilTheMageLightsItAgain(double metres, TileLight light)
    {
        var squad = Samples.Squad();
        var mage = squad.Get(HeroClassId.MAGE).Position;
        var goblin = new GoblinPresence(new WorldPoint(mage.X + metres, mage.Y), 0, 0) { PutsOutLightM = 3 };

        squad.Step(0.01, goblin);
        Assert.Equal(light, squad.LightAt(mage));

        // It stays dark when the squad is saved and loaded.
        Assert.Equal(light == TileLight.DARK, squad.Snapshot().Heroes.Any(hero => hero.LightOutSeconds > 0));
        for (var i = 0; i < 101; i++)
        {
            squad.Step(Samples.Tick, null);
        }

        Assert.Equal(TileLight.TORCHLIT, squad.LightAt(squad.Get(HeroClassId.MAGE).Position));
    }

    [Theory]
    [InlineData(1.0, false)]
    [InlineData(1.25, true)]
    public void TheRogue_CatchesOnlyAGreedyGoblin(double loadRatio, bool gains)
    {
        var squad = Samples.Squad();
        var sprint = new MovementRules(Samples.Balance).Sprint(new LoadRules(Samples.Balance).Evaluate(loadRatio, 1));
        var rogue = squad.Get(HeroClassId.ROGUE);
        rogue.Meter = 100;
        var x = 18.0;
        for (var i = 0; i < 60; i++)
        {
            x += sprint * Samples.Tick;
            squad.Step(Samples.Tick, Samples.Standing(x, 6));
        }

        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(rogue));
        Assert.Equal(gains, x - rogue.Position.X < 8);
    }

    [Fact]
    public void TheSameSteps_GiveTheSameResult()
    {
        Assert.Equal(Walk(), Walk());

        static string Walk()
        {
            var dungeon = Samples.Generate(4, 11);
            var squad = Samples.Squad(dungeon, level: 2);
            var route = new HeroMap(dungeon).Route;
            squad.Run(60, Samples.Standing(route[route.Count / 3].X, route[route.Count / 3].Y));
            return string.Join(';', squad.Heroes.Select(hero => $"{hero.Position} {hero.Meter:R} {squad.StateOf(hero)}"));
        }
    }

    [Fact]
    public void Walls_BlockSight()
    {
        var map = new HeroMap(Samples.Straight);

        Assert.True(map.CanSee(new WorldPoint(4, 6), new WorldPoint(56, 6)));
        Assert.False(map.CanSee(new WorldPoint(12, 3), new WorldPoint(18, 3))); // The pillar.
        Assert.False(map.CanSee(new WorldPoint(18, 1), new WorldPoint(42, 1))); // Rock between the rooms.
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void BadSteps_Throw(double seconds) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Samples.Squad().Step(seconds, null));
    [Fact]
    public void ABlindedHero_SeesAgainAfterAWhile()
    {
        var squad = Samples.Squad();
        foreach (var hero in squad.Heroes)
        {
            squad.Blind(hero, 3.5);
        }

        Assert.Equal(TileLight.DARK, squad.LightAt(squad.Get(HeroClassId.MAGE).Position));
        squad.Run(3.4, Samples.Standing(14, 6));
        Assert.All(squad.Heroes, hero => Assert.Equal((true, 0), (hero.Blinded, hero.Meter)));
        squad.Run(0.5, Samples.Standing(squad.Heroes[0].Position.X + 3, 6));
        Assert.All(squad.Heroes, hero => Assert.False(hero.Blinded));
        Assert.True(squad.Get(HeroClassId.VANGUARD).Meter > 0);
    }

    [Fact]
    public void Smoke_StopsSight_ButNotHearing()
    {
        var squad = Samples.Squad();
        var hidden = Samples.Standing(14, 6) with { IsHiddenFrom = eye => eye.X < 14 };
        squad.Run(1, hidden);
        Assert.All(squad.Heroes, hero => Assert.Equal(0, hero.Meter));

        squad.Step(Samples.Tick, hidden with { NoiseRadiusM = 6 });
        Assert.Contains(squad.Heroes, hero => hero.Alert == HeroState.INVESTIGATE);
    }

    [Fact]
    public void HuntingHeroes_LoseAGoblinBehindSmoke()
    {
        var squad = Samples.Squad();
        while (squad.State(HeroClassId.VANGUARD) != HeroState.GOBLIN_HUNT)
        {
            squad.Step(Samples.Tick, Samples.Standing(18, 6));
        }

        Assert.Empty(Hits(squad, Samples.Standing(18, 6) with { IsHiddenFrom = _ => true }, 9));
        Assert.All(squad.Heroes, hero => Assert.NotEqual(HeroState.GOBLIN_HUNT, squad.StateOf(hero)));

        static List<HeroHit> Hits(HeroSquad squad, GoblinPresence goblin, double seconds)
        {
            var hits = new List<HeroHit>();
            for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
            {
                hits.AddRange(squad.Step(Samples.Tick, goblin));
            }

            return hits;
        }
    }

    [Fact]
    public void AHeldHero_StaysWhereTheyAre_AndCatchesUpLater()
    {
        var squad = Samples.Squad();
        squad.Run(3);
        var rogue = squad.Get(HeroClassId.ROGUE);
        var (before, line) = (rogue.Position, squad.ProgressM);
        squad.Hold(rogue, 5);
        squad.Run(4.9);

        Assert.True(rogue.Stuck);
        Assert.Equal(before, rogue.Position);
        Assert.True(squad.ProgressM > line + 5);
        squad.Run(30);
        Assert.False(rogue.Stuck);
        Assert.Equal(48, rogue.Position.X, 6);
    }

    [Fact]
    public void AHeldHunter_CannotFollow_ButStillHitsWhoIsInReach()
    {
        var squad = Samples.Squad();
        while (squad.State(HeroClassId.VANGUARD) != HeroState.GOBLIN_HUNT)
        {
            squad.Step(Samples.Tick, Samples.Standing(18, 6));
        }

        var vanguard = squad.Get(HeroClassId.VANGUARD);
        squad.Hold(vanguard, 5);
        var before = vanguard.Position;
        squad.Run(2, Samples.Standing(before.X + 6, 6));
        Assert.Equal(before, vanguard.Position);

        Assert.Contains(squad.Step(Samples.Tick, Samples.Standing(before.X + 1, 6)), hit => hit.By == HeroClassId.VANGUARD);
    }

    [Fact]
    public void ATrippedHero_LiesThere_AndDoesNotKnowWhy()
    {
        var squad = Samples.Squad();
        squad.Run(3);
        var rogue = squad.Get(HeroClassId.ROGUE);
        var before = rogue.Position;
        Assert.False(squad.IsRunning(rogue));
        squad.Trip(rogue, 2);
        squad.Run(1.9);

        Assert.Equal(before, rogue.Position);
        Assert.Null(rogue.Alert);
        squad.Run(1);
        Assert.NotEqual(before, rogue.Position);
    }

}
