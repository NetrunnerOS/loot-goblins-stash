using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.HeroAI.Tests;

public sealed class CombatTests
{
    [Theory]
    [InlineData(HeroClassId.VANGUARD, 1, 30)]
    [InlineData(HeroClassId.MAGE, 1, 25)]
    [InlineData(HeroClassId.ROGUE, 1, 20)]
    [InlineData(HeroClassId.CLERIC, 1, 15)]
    [InlineData(HeroClassId.VANGUARD, 5, 48)]
    public void AHunterInReach_HitsEveryTwoSeconds(HeroClassId id, int level, int damage)
    {
        var squad = Alone(id, level);
        var hero = squad.Get(id);
        hero.Meter = 100;
        var goblin = Samples.Standing(hero.Position.X + 1, hero.Position.Y);
        hero.LastKnown = goblin.Position;

        var hits = Collect(squad, 5.95, goblin);

        Assert.Equal(3, hits.Count);
        Assert.All(hits, hit => Assert.Equal(new HeroHit(id, damage), hit));
    }

    [Fact]
    public void OnlyTheMage_HitsFromAfar()
    {
        Assert.NotEmpty(FirstSecondAt(HeroClassId.MAGE, 6));
        Assert.Empty(FirstSecondAt(HeroClassId.MAGE, 9));
        Assert.Empty(FirstSecondAt(HeroClassId.CLERIC, 6));

        static List<HeroHit> FirstSecondAt(HeroClassId id, double metres)
        {
            var squad = Alone(id);
            var hero = squad.Get(id);
            hero.Meter = 100;
            hero.LastKnown = new WorldPoint(hero.Position.X + metres, hero.Position.Y);
            return Collect(squad, 0.5, Samples.Standing(hero.LastKnown.Value.X, hero.LastKnown.Value.Y));
        }
    }

    [Fact]
    public void AHeroWhoOnlySuspects_DoesNotHit_AndABlindOneCannot()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var hero = squad.Get(HeroClassId.CLERIC);
        var goblin = Samples.Standing(hero.Position.X + 1, hero.Position.Y);
        squad.Hear(goblin.Position, 5);
        Assert.Empty(Collect(squad, 0.5, goblin));

        hero.Meter = 100;
        hero.BlindSeconds = 1000;
        Assert.Empty(Collect(squad, 1, goblin));
    }

    [Fact]
    public void AGoblinInACorner_IsNotSafe()
    {
        var squad = Alone(HeroClassId.VANGUARD);
        var hero = squad.Get(HeroClassId.VANGUARD);
        var goblin = Samples.Standing(0.6, 0.6);
        hero.Position = new WorldPoint(6, 6);
        hero.Meter = 100;
        hero.LastKnown = goblin.Position;

        Assert.NotEmpty(Collect(squad, 4, goblin));
    }

    [Fact]
    public void AStab_HurtsMoreByStealth_AndMakesTheHeroHunt()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        var cleric = squad.Get(HeroClassId.CLERIC);
        var behind = new WorldPoint(cleric.Position.X - 1, cleric.Position.Y);

        Assert.Same(cleric, squad.Stab(behind));
        Assert.Equal(cleric.MaxHealth - 16, cleric.Health);
        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(cleric));
        Assert.True(cleric.Staggered);
        Assert.All(squad.Heroes.SkipLast(1), hero => Assert.Equal(HeroState.INVESTIGATE, squad.StateOf(hero)));

        squad.Stab(behind);
        Assert.Equal(cleric.MaxHealth - 24, cleric.Health);
        Assert.Null(squad.Stab(new WorldPoint(cleric.Position.X - 2.1, cleric.Position.Y)));
    }

    [Fact]
    public void AStagger_StopsAHeroForASecond_ButOnlyOnceInTen()
    {
        var squad = Alone(HeroClassId.CLERIC);
        var hero = squad.Get(HeroClassId.CLERIC);
        var start = hero.Position;
        var goblin = Samples.Standing(start.X + 1.5, start.Y);
        var away = Samples.Standing(start.X + 12, start.Y);

        squad.Stab(goblin.Position);
        Assert.Empty(Collect(squad, 1, goblin));
        Assert.Equal(start, hero.Position);
        Assert.NotEmpty(Collect(squad, 0.2, goblin));

        squad.Stab(hero.Position);
        Assert.False(hero.Staggered);
        squad.Run(9, away);
        squad.Stab(hero.Position);
        Assert.True(hero.Staggered);
    }

    [Fact]
    public void AVanguard_IsNeverStaggered()
    {
        var squad = Alone(HeroClassId.VANGUARD);
        Assert.False(squad.Stab(squad.Get(HeroClassId.VANGUARD).Position)!.Staggered);
    }

    [Fact]
    public void AFallenHero_DoesNothingMore_AndTheOthersWalkOn()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        var mage = squad.Get(HeroClassId.MAGE);
        mage.Health = 10;
        var spot = mage.Position;
        Assert.Same(mage, squad.Stab(spot));

        Assert.True(mage.Fallen);
        Assert.False(squad.IsHunting);
        Assert.Equal(TileLight.DARK, squad.LightAt(spot));
        Assert.NotSame(mage, squad.Stab(spot));

        squad.Run(60);
        Assert.Equal(spot, mage.Position);
        Assert.Equal(squad.RouteLengthM, squad.ProgressM);
    }

    [Theory]
    [InlineData(HeroClassId.VANGUARD)]
    [InlineData(HeroClassId.ROGUE)]
    [InlineData(HeroClassId.MAGE)]
    [InlineData(HeroClassId.CLERIC)]
    public void AStraightFight_IsLostByEverySmallGoblin(HeroClassId id)
    {
        foreach (var goblin in Samples.Catalog.GoblinVariants.Values.Where(def => def.Id != GoblinVariantId.HOBGOBLIN))
        {
            var squad = Alone(id);
            var hero = squad.Get(id);
            var spot = Samples.Standing(hero.Position.X + 1, hero.Position.Y);
            hero.FacingDegrees = 180;
            var health = goblin.HpMax;
            for (var tick = 0; health > 0; tick++)
            {
                if (tick % 15 == 0)
                {
                    squad.Stab(spot.Position);
                }

                Assert.False(hero.Fallen, $"{goblin.Id} beat a healthy {id}.");
                health -= squad.Step(Samples.Tick, spot).Sum(hit => hit.Damage);
            }
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(9)]
    [InlineData(20)]
    public void ASavedSquad_CarriesOnTheSame(double seconds)
    {
        var dungeon = Samples.Generate(3, 7);
        var squad = Samples.Squad(dungeon, level: 2);
        squad.Run(20);
        var ahead = squad.Heroes[0].Position;
        squad.Hear(ahead, 8);
        squad.Run(seconds, seconds < 10 ? Samples.Standing(ahead.X, ahead.Y) : null);
        squad.Stab(squad.Heroes[3].Position);
        squad.Heroes[1].Health = 0;

        var loaded = new HeroSquad(dungeon, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance);
        AssertSame();
        squad.Run(60);
        loaded.Run(60);
        AssertSame();

        void AssertSame()
        {
            Assert.Equal(squad.ProgressM, loaded.ProgressM, 6);
            Assert.All(squad.Heroes.Zip(loaded.Heroes), pair =>
            {
                Assert.Equal(pair.First.Health, pair.Second.Health);
                Assert.Equal(squad.StateOf(pair.First), loaded.StateOf(pair.Second));
                Assert.InRange(pair.First.Position.DistanceTo(pair.Second.Position), 0, 0.01);
            });
        }
    }

    /// <summary>One hero left standing, 5 seconds into the route.</summary>
    private static HeroSquad Alone(HeroClassId id, int level = 1)
    {
        var squad = Samples.Squad(level: level);
        squad.Run(5);
        foreach (var hero in squad.Heroes.Where(hero => hero.Def.Id != id))
        {
            hero.Health = 0;
        }

        return squad;
    }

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
