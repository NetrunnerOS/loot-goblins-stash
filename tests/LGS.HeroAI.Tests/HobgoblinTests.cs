using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.HeroAI.Tests;

public sealed class HobgoblinTests
{
    private static readonly WorldPoint Middle = new(30, 6);

    [Fact]
    public void AKnockedOutHero_LiesStill_WhileTheOthersWalkOn()
    {
        var squad = Walking();
        var cleric = squad.Get(HeroClassId.CLERIC);
        var spot = cleric.Position;

        Assert.True(squad.CanKnockOut(cleric, Behind(cleric), false));
        squad.KnockOut(cleric, Behind(cleric), 12);
        var progress = squad.ProgressM;
        squad.Run(11.9);

        Assert.True(cleric.KnockedOut);
        Assert.Equal(spot, cleric.Position);
        Assert.True(squad.ProgressM > progress + 10);
        Assert.False(squad.IsHunting);
    }

    [Fact]
    public void TheyWakeSuspicious_LookAround_AndJoinTheOthersAgain()
    {
        var squad = Walking();
        var cleric = squad.Get(HeroClassId.CLERIC);
        var spot = cleric.Position;
        squad.KnockOut(cleric, Behind(cleric), 12);
        squad.Run(12);

        Assert.False(cleric.KnockedOut);
        Assert.Equal((HeroState.INVESTIGATE, 70), (squad.StateOf(cleric), cleric.Meter));
        squad.Run(5);
        Assert.Equal(0, spot.DistanceTo(cleric.Position), 6);
        squad.Run(60);
        Assert.Equal(squad.Activity, squad.StateOf(cleric));
        Assert.True(cleric.Position.X > spot.X + 10);
    }

    [Fact]
    public void NobodyFallsForItTwice()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var cleric = squad.Get(HeroClassId.CLERIC);
        squad.KnockOut(cleric, Behind(cleric), 12);
        Assert.False(squad.CanKnockOut(cleric, Behind(cleric), true));

        squad.Run(13);
        Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(cleric));
        Assert.False(squad.CanKnockOut(cleric, Behind(cleric), true));
    }

    [Fact]
    public void AKnockedOutHero_NoticesNothing_ButWakesToAGoblinInTheirFace()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var cleric = squad.Get(HeroClassId.CLERIC);
        var goblin = Samples.Standing(cleric.Position.X + 1, cleric.Position.Y) with { NoiseRadiusM = 20 };
        squad.KnockOut(cleric, goblin.Position, 12);

        for (var i = 0; i < 119; i++)
        {
            Assert.Empty(squad.Step(Samples.Tick, goblin, known: true));
            squad.Hear(goblin.Position, 30);
            Assert.True(cleric.KnockedOut);
            Assert.False(squad.IsHunting);
        }

        squad.Run(3, goblin);
        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(cleric));
    }

    [Fact]
    public void OnlyThoseWhoDoNotHunt_CanBeKnockedOut()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var cleric = squad.Get(HeroClassId.CLERIC);
        var near = Behind(cleric);
        squad.Hear(near, 5);
        Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(cleric));
        Assert.True(squad.CanKnockOut(cleric, near, false));

        Hunt(cleric, near);
        Assert.False(squad.CanKnockOut(cleric, near, true));
        cleric.OffBalanceSeconds = 1;
        Assert.True(squad.CanKnockOut(cleric, near, false));
    }

    [Fact]
    public void Reach_IsTwoAndAHalfMetres_AndNotThroughWalls()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var cleric = squad.Get(HeroClassId.CLERIC);

        Assert.True(squad.CanKnockOut(cleric, new WorldPoint(cleric.Position.X - 2.4, cleric.Position.Y), false));
        Assert.False(squad.CanKnockOut(cleric, new WorldPoint(cleric.Position.X - 2.6, cleric.Position.Y), false));
        cleric.Position = new WorldPoint(30, 4.2);
        Assert.False(squad.CanKnockOut(cleric, new WorldPoint(30, 3.8), false));
    }

    [Fact]
    public void TheVanguard_OnlyGoesDownToAHeavyWeapon()
    {
        var squad = Alone(HeroClassId.VANGUARD);
        var vanguard = squad.Get(HeroClassId.VANGUARD);

        Assert.False(squad.CanKnockOut(vanguard, Behind(vanguard), fellsVanguard: false));
        Assert.True(squad.CanKnockOut(vanguard, Behind(vanguard), fellsVanguard: true));
    }

    [Fact]
    public void TheThump_IsHeardFourMetresAway()
    {
        var squad = Walking();
        var (cleric, mage, rogue) = (squad.Get(HeroClassId.CLERIC), squad.Get(HeroClassId.MAGE), squad.Get(HeroClassId.ROGUE));
        mage.Position = new WorldPoint(Behind(cleric).X + 3.9, cleric.Position.Y);
        rogue.Position = new WorldPoint(Behind(cleric).X + 4.5, cleric.Position.Y);

        squad.KnockOut(cleric, Behind(cleric), 12);

        Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(mage));
        Assert.Equal(HeroState.DELVE, squad.StateOf(rogue));
    }

    [Fact]
    public void TheMagesLight_GoesOutWithThem()
    {
        var squad = Walking();
        var mage = squad.Get(HeroClassId.MAGE);
        Assert.Equal(TileLight.TORCHLIT, squad.LightAt(mage.Position));

        squad.KnockOut(mage, mage.Position, 12);

        Assert.Equal(TileLight.DARK, squad.LightAt(mage.Position));
    }

    [Fact]
    public void WhenTheOthersPanic_AKnockedOutHeroRunsOnlyAfterWaking()
    {
        var squad = Walking();
        var cleric = squad.Get(HeroClassId.CLERIC);
        var spot = cleric.Position;
        squad.KnockOut(cleric, Behind(cleric), 12);
        squad.Hurt(squad.Get(HeroClassId.ROGUE), 1000);
        squad.Hurt(squad.Get(HeroClassId.MAGE), 1000);
        Assert.Equal(HeroState.PANIC, squad.Activity);

        squad.Run(11.9);
        Assert.Equal(spot, cleric.Position);
        Assert.False(cleric.Gone);
        squad.Run(30);
        Assert.True(squad.IsOver);
    }

    [Fact]
    public void AKnockedOutHero_CanStillFall()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var cleric = squad.Get(HeroClassId.CLERIC);
        squad.KnockOut(cleric, Behind(cleric), 12);
        squad.Hurt(cleric, 1000);

        Assert.True(cleric.Fallen);
        Assert.False(cleric.KnockedOut);
    }

    [Fact]
    public void TheSquad_DoesNotLeaveAnyoneBehind()
    {
        var squad = Samples.Squad();
        squad.Run(10);
        var cleric = squad.Get(HeroClassId.CLERIC);
        squad.KnockOut(cleric, Behind(cleric), 26);
        squad.Run(25);
        Assert.DoesNotContain(squad.Heroes, hero => hero.Gone);

        squad.Run(60);
        Assert.All(squad.Heroes, hero => Assert.True(hero.Gone));
    }

    [Fact]
    public void AgainstAGoblinThatParries_AHeroRaisesTheWeaponFirst()
    {
        var (squad, cleric, goblin) = Fight(HeroClassId.CLERIC, _ => false);

        Assert.Empty(squad.Step(Samples.Tick, goblin));
        Assert.Equal(0.6, cleric.RaiseSeconds!.Value, 6);
        Assert.Empty(Collect(squad, 0.5, goblin));
        Assert.Equal(0.1, cleric.RaiseSeconds!.Value, 6);
        Assert.Equal(new HeroHit(HeroClassId.CLERIC, 15), Assert.Single(squad.Step(Samples.Tick, goblin)));
        Assert.Null(cleric.RaiseSeconds);

        // From one blow to the next it takes as long as against anyone else.
        Assert.Empty(Collect(squad, 1.9, goblin));
        Assert.Single(Collect(squad, 0.2, goblin));
    }

    [Fact]
    public void ABlow_MissesAGoblinThatIsOutOfReach()
    {
        var (squad, cleric, goblin) = Fight(HeroClassId.CLERIC, _ => throw new InvalidOperationException("Nothing to parry."));
        squad.Run(0.5, goblin);
        Assert.NotNull(cleric.RaiseSeconds);

        Assert.Empty(Collect(squad, 0.4, goblin with { Position = new WorldPoint(cleric.Position.X + 8, cleric.Position.Y) }));
    }

    [Fact]
    public void AParry_StopsTheBlow_AndOpensTheHeroUp()
    {
        var (squad, cleric, goblin) = Fight(HeroClassId.CLERIC, _ => true);

        Assert.Empty(Collect(squad, 0.7, goblin));
        Assert.True(cleric is { OffBalance: true, Staggered: true });
        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(cleric));
        Assert.True(squad.CanKnockOut(cleric, goblin.Position, false));

        squad.Run(2.4, goblin);
        Assert.True(cleric.OffBalance);
        squad.Run(0.2, goblin);
        Assert.False(cleric.OffBalance);
        Assert.False(squad.CanKnockOut(cleric, goblin.Position, false));
    }

    [Fact]
    public void AParry_OnlyCostsTheVanguardHisBlow()
    {
        var parried = 0;
        var (squad, vanguard, goblin) = Fight(HeroClassId.VANGUARD, _ => parried++ == 0);

        Assert.Empty(Collect(squad, 0.7, goblin));
        Assert.False(vanguard.OffBalance || vanguard.Staggered);
        Assert.Single(Collect(squad, 2, goblin));
    }

    [Fact]
    public void AStagger_LowersARaisedWeapon()
    {
        var (squad, cleric, goblin) = Fight(HeroClassId.CLERIC, _ => false);
        squad.Run(0.5, goblin);
        squad.Trip(cleric, 0.3);

        Assert.Empty(Collect(squad, 0.8, goblin));
        Assert.Single(Collect(squad, 0.3, goblin));
    }

    [Fact]
    public void BothMoves_AreSaved()
    {
        var (squad, cleric, goblin) = Fight(HeroClassId.CLERIC, _ => true);
        squad.Run(0.3, goblin);
        Assert.Equal(cleric.RaiseSeconds, Reload(squad).Get(HeroClassId.CLERIC).RaiseSeconds);

        squad.Run(0.5, goblin);
        Assert.True(Reload(squad).Get(HeroClassId.CLERIC) is { OffBalance: true, WasKnockedOut: false });

        squad.KnockOut(cleric, goblin.Position, 12);
        var loaded = Reload(squad).Get(HeroClassId.CLERIC);
        Assert.Equal((12, true), (loaded.KnockedOutSeconds, loaded.WasKnockedOut));
    }

    private static HeroSquad Reload(HeroSquad squad) =>
        new(Samples.Straight, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance);

    private static HeroSquad Walking()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        return squad;
    }

    /// <summary>One hero in the corridor, on the way to the second room. The others have fallen.</summary>
    private static HeroSquad Alone(HeroClassId id)
    {
        var squad = Samples.Squad();
        foreach (var hero in squad.Heroes)
        {
            hero.Position = Middle;
            hero.OnRoute = 20;
            hero.FacingDegrees = 0;
            hero.Health = hero.Def.Id == id ? hero.Health : 0;
        }

        return squad;
    }

    private static (HeroSquad Squad, Hero Hero, GoblinPresence Goblin) Fight(HeroClassId id, Func<Hero, bool> parries)
    {
        var squad = Alone(id);
        var hero = squad.Get(id);
        var goblin = Samples.Standing(hero.Position.X + 1.5, hero.Position.Y) with { Parries = parries };
        Hunt(hero, goblin.Position);
        return (squad, hero, goblin);
    }

    private static void Hunt(Hero hero, WorldPoint goblin)
    {
        hero.Meter = 100;
        hero.Alert = HeroState.GOBLIN_HUNT;
        hero.LastKnown = goblin;
        hero.OnRoute = null;
    }

    private static WorldPoint Behind(Hero hero) => new(hero.Position.X - 1, hero.Position.Y);

    private static List<HeroHit> Collect(HeroSquad squad, double seconds, GoblinPresence goblin)
    {
        var hits = new List<HeroHit>();
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            hits.AddRange(squad.Step(Samples.Tick, goblin));
        }

        return hits;
    }
}
