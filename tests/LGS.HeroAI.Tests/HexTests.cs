using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.HeroAI.Tests;

/// <summary>What gold teeth, an effigy hex and a glowing lantern do to a squad.</summary>
public sealed class HexTests
{
    [Fact]
    public void ABaitedHero_NeitherMovesNorHits_ButStillKnowsTheGoblin()
    {
        var squad = Hunting(out var goblin);
        var (baited, free) = (squad.Heroes[1], squad.Heroes[0]);
        var before = baited.Position;
        squad.Bait(baited, 4);
        squad.Bait(baited, 1); // a shorter one changes nothing

        var hits = Collect(squad, 3.9, goblin);
        Assert.True(baited.Baited);
        Assert.Equal(before, baited.Position);
        Assert.Contains(hits, hit => hit.By == free.Def.Id);
        Assert.DoesNotContain(hits, hit => hit.By == baited.Def.Id);

        hits = Collect(squad, 2, goblin);
        Assert.False(baited.Baited);
        Assert.Equal(HeroState.GOBLIN_HUNT, squad.StateOf(baited));
        Assert.Contains(hits, hit => hit.By == baited.Def.Id);
    }

    [Fact]
    public void ABaitedHero_CatchesUpWithTheLine()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        squad.Bait(squad.Heroes[2], 4);
        squad.Run(4);
        Assert.True(squad.Heroes[1].Position.DistanceTo(squad.Heroes[2].Position) > 5);
        squad.Run(12);
        Assert.InRange(squad.Heroes[1].Position.DistanceTo(squad.Heroes[2].Position), 0, 2.5);
    }

    [Fact]
    public void RagingHeroes_HitEachOther_AndNotTheGoblin_For6Seconds()
    {
        var squad = Hunting(out var goblin);
        squad.Enrage(6);
        Assert.All(squad.Heroes, hero => Assert.True(hero.Raging));

        // Everyone hits once every 2 seconds, at half damage: 15 + 12.5 + 10 + 7.5, each rounded.
        Assert.Empty(Collect(squad, 1.9, goblin));
        Assert.Equal(15 + 13 + 10 + 8, squad.Heroes.Sum(hero => hero.MaxHealth - hero.Health));
        Assert.Empty(Collect(squad, 4, goblin));
        Assert.All(squad.Heroes, hero => Assert.Equal(!hero.Fallen, hero.Raging));
        Assert.NotEqual(HeroState.PANIC, squad.Activity);

        Collect(squad, 0.2, goblin);
        Assert.All(squad.Heroes, hero => Assert.False(hero.Raging));

        // They have lost the goblin meanwhile and look for it. One that stays beside them is soon hunted again.
        Assert.All(squad.Heroes.Where(hero => !hero.Fallen), hero => Assert.Equal(HeroState.INVESTIGATE, hero.Alert));
        Assert.NotEmpty(Collect(squad, 5, goblin));
    }

    [Fact]
    public void ABrawl_StopsTheLine_WhichWalksOnTogether()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        var before = squad.ProgressM;
        squad.Enrage(6);
        squad.Run(5.9);
        Assert.Equal(before, squad.ProgressM);
        Assert.Contains(squad.Heroes, hero => hero.Health < hero.MaxHealth);

        // Shouts and noises don't get through to them either.
        Assert.Equal(0, squad.Hear(squad.Heroes[0].Position, 20));
        Assert.Equal(0, squad.Lure(squad.Heroes[0].Position));
        Assert.All(squad.Heroes, hero => Assert.Null(hero.Alert));

        squad.Run(60);
        Assert.Equal(squad.RouteLengthM, squad.ProgressM);
        Assert.All(squad.Heroes, hero => Assert.NotNull(hero.OnRoute));
    }

    [Fact]
    public void AHeroAlone_HasNobodyToHit()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        foreach (var other in squad.Heroes.Skip(1))
        {
            other.Health = 0;
        }

        squad.Enrage(6);
        squad.Run(6);
        Assert.Equal(squad.Heroes[0].MaxHealth, squad.Heroes[0].Health);
        var before = squad.ProgressM;
        squad.Run(5);
        Assert.True(squad.ProgressM > before);
    }

    [Fact]
    public void ALure_DrawsEveryoneNotHunting_HoweverFar()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        var hunter = squad.Heroes[3];
        hunter.Meter = 100;
        hunter.Alert = HeroState.GOBLIN_HUNT;
        hunter.LastKnown = hunter.Position;
        var spot = new WorldPoint(50, 6);
        Assert.Equal(3, squad.Lure(spot));

        Assert.All(squad.Heroes.Take(3), hero => Assert.Equal((HeroState.INVESTIGATE, spot), (hero.Alert, hero.LastKnown)));
        Assert.Equal((HeroState.GOBLIN_HUNT, hunter.Position), (hunter.Alert, hunter.LastKnown));

        // They really go there, look around and come back to the line.
        squad.Run(12);
        Assert.InRange(squad.Heroes[0].Position.DistanceTo(spot), 0, 5);
        squad.Run(60);
        Assert.Equal(squad.RouteLengthM, squad.ProgressM);
    }

    [Fact]
    public void AGlowInTheDark_IsNoticedSooner()
    {
        Assert.InRange(Meter(glow: 0.5) / Meter(glow: 0), 2.3, 2.6);

        static double Meter(double glow)
        {
            var squad = Samples.Squad(tuning: Samples.WithTuning(("detection.decayPerSecond", 0)));
            var hero = squad.Heroes[0];
            squad.PutOutLight(squad.Get(HeroClassId.MAGE), 60);
            squad.Run(0.5, Samples.Standing(hero.Position.X + 12, hero.Position.Y) with { Glow = glow });
            return hero.Meter;
        }
    }

    [Fact]
    public void Panic_EndsBaitAndRage_AndStartsNoNewOne()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        squad.Bait(squad.Heroes[0], 60);
        squad.Enrage(60);
        squad.Heroes[1].Health = 1;
        for (var i = 0; i < 600 && squad.Activity != HeroState.PANIC; i++)
        {
            squad.Run(Samples.Tick);
        }

        Assert.Equal(HeroState.PANIC, squad.Activity);
        squad.Enrage(6);
        Assert.All(squad.Heroes, hero => Assert.False(hero.Baited || hero.Raging));
        squad.Run(60);
        Assert.True(squad.IsOver);
    }

    [Fact]
    public void ASavedBrawl_GoesOnTheSame()
    {
        var squad = Samples.Squad();
        squad.Run(5);
        squad.Enrage(6);
        squad.Bait(squad.Heroes[1], 4);
        squad.Run(2);
        var loaded = new HeroSquad(Samples.Straight, Samples.Catalog.Heroes, squad.Snapshot(), Samples.Balance);
        Assert.Equal(squad.Heroes.Select(hero => (hero.Raging, hero.Baited)), loaded.Heroes.Select(hero => (hero.Raging, hero.Baited)));
        squad.Run(20);
        loaded.Run(20);
        Assert.Equal(squad.Heroes.Select(hero => hero.Health), loaded.Heroes.Select(hero => hero.Health));
        Assert.Equal(squad.ProgressM, loaded.ProgressM, 6);
    }

    /// <summary>All four stand around a goblin that they hunt, close enough to hit it and each other.</summary>
    private static HeroSquad Hunting(out GoblinPresence goblin)
    {
        var squad = Samples.Squad();
        squad.Run(5);
        goblin = Samples.Standing(20, 6);
        WorldPoint[] spots = [new(19, 6), new(21, 6), new(20, 7), new(20, 5)];
        foreach (var (hero, spot) in squad.Heroes.Zip(spots))
        {
            (hero.Position, hero.Meter, hero.Alert, hero.LastKnown) = (spot, 100, HeroState.GOBLIN_HUNT, goblin.Position);
            hero.OnRoute = null;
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
