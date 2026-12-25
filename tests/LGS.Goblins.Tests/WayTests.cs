using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>What the squad and the mood of the chosen way do while the goblin is on the floor.</summary>
public sealed class WayTests
{
    private static readonly TaxStatus Tax = new();
    private static readonly double Walk = Samples.Balance.Value("movement.walkMetresPerSecond");

    [Fact]
    public void TheSquadOfTheWay_IsOnTheFloor()
    {
        var level = Start(SquadId.USUAL_FOUR).Play.Squads[0].Level;
        foreach (var def in WayRules.Squads)
        {
            var (campaign, play) = Start(def.Id);
            var squad = play.Squads.Single();

            Assert.Equal(def.Id, squad.Squad);
            Assert.Equal(level + (def.Id switch { SquadId.VETERANS => 2, SquadId.CANDLE_CLUB => 1, _ => 0 }), squad.Level);
            Assert.Equal(new WorldPoint(70, 10), squad.Heroes[0].Position);

            Stage.Wait(play, 6);
            var again = Reload(campaign, MoodId.CALM);
            Assert.Equal(def.Id, again.Squads.Single().Squad);
            Assert.Equal(squad.Level, again.Squads[0].Level);
        }
    }

    [Fact]
    public void HeroesOfOneClass_HaveDifferentNames()
    {
        var names = MonstersOnFloor.HeroesUp(Start(SquadId.ROOKIES).Play.Squads).Select(entry => entry.Name).ToArray();

        Assert.Equal(["hero0.VANGUARD", "hero0.ROGUE", "hero0.MAGE", "hero0.CLERIC", "hero0.ROGUE2", "hero0.VANGUARD2"], names);
        var knives = Start(SquadId.QUIET_KNIVES).Play.Squads;
        knives[0].Hurt(knives[0].Heroes[0], 9999);
        Assert.Equal(["hero0.ROGUE2", "hero0.ROGUE3"], MonstersOnFloor.HeroesUp(knives).Select(entry => entry.Name));
    }

    [Fact]
    public void AShortCandle_BringsTheSearchersSooner()
    {
        var play = Start(SquadId.TIN_LIDS, MoodId.SHORT_CANDLE).Play;
        Assert.Equal(150, play.OvertimeAt);
        Assert.Equal(300, Start(SquadId.USUAL_FOUR).Play.OvertimeAt);

        Hide(play, 149);
        Assert.Single(play.Squads);
        Hide(play, 2);
        Assert.True(play.Overtime);
        Assert.False(play.Known);
        Assert.Equal((SquadId.USUAL_FOUR, true), (play.Squads[1].Squad, play.Squads[1].Searching));
    }

    [Fact]
    public void WithTwoParties_AnotherSquadComesInBehind()
    {
        var (campaign, play) = Start(SquadId.TIN_LIDS, MoodId.TWO_PARTIES);
        Hide(play, 59);
        Assert.Single(play.Squads);
        Hide(play, 2);

        var second = play.Squads[1];
        Assert.Equal((SquadId.USUAL_FOUR, false, play.Squads[0].Level), (second.Squad, second.Searching, second.Level));
        Assert.True(second.Heroes[0].Position.X < 40);

        // Only one, also after a load, and the searchers still come later.
        var again = Reload(campaign, MoodId.TWO_PARTIES);
        Hide(again, 5);
        Assert.Equal(2, again.Squads.Count);
        Hide(again, 240);
        Assert.Equal([false, false, true], again.Squads.Select(squad => squad.Searching));
    }

    [Fact]
    public void AnEcho_CarriesTheGoblinsNoiseFurther()
    {
        var plain = Start(SquadId.USUAL_FOUR).Play;
        var echo = Start(SquadId.USUAL_FOUR, MoodId.ECHO).Play;
        foreach (var play in new[] { plain, echo })
        {
            play.Step(Samples.Tick, new GoblinInput(1, 0, Stance.SPRINT));
        }

        Assert.True(plain.Goblin.Presence.NoiseRadiusM > 0);
        Assert.Equal(plain.Goblin.Presence.NoiseRadiusM * 1.25, echo.Goblin.Presence.NoiseRadiusM, 9);

        var bell = plain.Goblin.CallDumbwaiter();
        Assert.Null(bell); // too far away
        Assert.Equal(Bell(MoodId.CALM) * 1.25, Bell(MoodId.ECHO), 9);

        static double Bell(MoodId mood)
        {
            var goblin = Start(SquadId.USUAL_FOUR, mood).Play.Goblin;
            Assert.True(goblin.WalkTo(new WorldPoint(4, 9)));
            return goblin.CallDumbwaiter()!.RadiusM;
        }
    }

    [Fact]
    public void Water_SlowsTheGoblinInCorridors_ButNotInTunnels()
    {
        var play = Start(SquadId.USUAL_FOUR, MoodId.FLOODED).Play;
        var dry = Start(SquadId.USUAL_FOUR).Play;

        Assert.Equal(Speed(dry, new WorldPoint(25, 9)), Speed(play, new WorldPoint(25, 9)) * 2, 0.1);
        Assert.Equal(Speed(dry, new WorldPoint(25, 3)), Speed(play, new WorldPoint(25, 3)), 0.1);
        Assert.Equal(Ground.FLOODED, play.Goblin.Map.GroundAt(new WorldPoint(25, 9)));
        Assert.Equal(Ground.FLOOR, play.Goblin.Map.GroundAt(new WorldPoint(9, 9)));

        static double Speed(FloorPlay play, WorldPoint spot)
        {
            var floor = play.Goblin;
            Assert.True(floor.WalkTo(new WorldPoint(15, spot.Y)));
            Assert.True(floor.WalkTo(spot));
            var from = floor.Position;
            floor.Run(1, new GoblinInput(1, 0, Stance.WALK));
            return from.DistanceTo(floor.Position);
        }
    }

    [Fact]
    public void Water_SlowsAngryMonstersToo()
    {
        Assert.Equal(Metres(MoodId.CALM) / 2, Metres(MoodId.FLOODED), 0.3);

        // An angry group follows the goblin along the corridor.
        static double Metres(MoodId mood)
        {
            var floor = Stage.Floor(DenizenId.ORC_BRUISER);
            var monster = new MonsterSnapshot(MonsterMood.ANGRY, new WorldPoint(25, 10), false);
            var squad = Stage.Line() with { Squad = SquadId.USUAL_FOUR };
            var state = new FloorState([squad], new HuntedGoblin(new WorldPoint(37, 10), new Stamina(100, 5, false))) { Monsters = [monster] };
            var (_, play) = Load(floor, SquadId.USUAL_FOUR, mood, state);
            Stage.Wait(play, 1.5);
            return play.Monsters[0].Position.X - 25;
        }
    }

    [Fact]
    public void ABrokenDumbwaiter_NeitherRingsNorTakesAnyoneHome()
    {
        var (campaign, play) = Start(SquadId.USUAL_FOUR, MoodId.NO_WAY_HOME);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(4, 9)));

        Assert.False(play.CallDumbwaiter());
        Stage.Wait(play, 5);
        Assert.False(play.Goblin.DumbwaiterCalled);
        Assert.False(play.Goblin.CanLeave(FloorExit.HOME));
        Assert.NotNull(campaign.Run);
    }

    [Fact]
    public void TheHound_FollowsAfterAMinute_ButOnlyABlowCountsAsBeingSpotted()
    {
        var (campaign, play) = Start(SquadId.HOUND, tricks: TrickId.NOBODY_HOME);
        Hide(play, 58);
        Assert.False(play.Squads[0].IsHunting);
        Hide(play, 4);
        Assert.True(play.Squads[0].IsHunting);
        Assert.False(campaign.Run!.Spotted);

        // He is saved on the trail, and the goblin where it is.
        var saved = campaign.ToState().Run!.FloorNow!;
        Assert.NotNull(saved.Hunted);

        // He comes closer, slower than a walk.
        var from = play.Squads[0].Heroes[0].Position;
        Hide(play, 3);
        Assert.InRange(from.DistanceTo(play.Squads[0].Heroes[0].Position) / 3, 0.5, Walk - 0.5);
        for (var i = 0; i < 3000 && campaign.Run?.Hp == 100; i++)
        {
            Assert.False(campaign.Run.Spotted);
            play.Step(Samples.Tick, GoblinInput.Wait);
        }

        Assert.True(campaign.Run?.Spotted);
        Assert.True(play.Squads[0].IsHunting);
    }

    /// <summary>Time passes for everyone, but nobody finds the goblin.</summary>
    private static void Hide(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }
    }

    private static (Campaign Campaign, FloorPlay Play) Start(SquadId squad, MoodId mood = MoodId.CALM, params TrickId[] tricks) =>
        Load(Samples.Floor(), squad, mood, null, tricks);

    private static (Campaign Campaign, FloorPlay Play) Load(
        RunFloor floor, SquadId squad, MoodId mood, FloorState? state, params TrickId[] tricks)
    {
        floor = floor with { Dungeon = floor.Dungeon with { Mood = mood } };
        var campaign = Samples.NewGame();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, floor.Dungeon.Seed);
        var game = campaign.ToState();
        campaign = new Campaign(
            game with { Run = game.Run! with { Ways = [new Way(squad, mood)], Tricks = tricks, PicksLeft = 0, FloorNow = state } },
            Samples.Catalog,
            Samples.Balance);
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, Tax));
    }

    private static FloorPlay Reload(Campaign campaign, MoodId mood) => new(
        new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance), Floor(mood), Samples.Catalog, Samples.Balance, Tax);

    private static RunFloor Floor(MoodId mood)
    {
        var floor = Samples.Floor();
        return floor with { Dungeon = floor.Dungeon with { Mood = mood } };
    }
}
