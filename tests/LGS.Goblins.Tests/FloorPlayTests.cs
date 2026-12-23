using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

public sealed class FloorPlayTests
{
    private static readonly TaxStatus Tax = new();

    [Fact]
    public void TheHeroesWentInFirst()
    {
        var (_, play) = Start();

        Assert.Equal(new WorldPoint(70, 10), play.Squads.Single().Heroes[0].Position);
        Assert.False(play.Squads[0].IsHunting);
    }

    [Fact]
    public void AGoblinThatStaysInReach_IsSpotted_AndCaughtAtZeroHealth()
    {
        var (campaign, play) = Start();
        campaign.Run!.Take(new ItemInstance("a", "002"), SackArea.MAIN, new GridPoint(0, 0), 0);
        StartAHunt(campaign, play);
        Assert.True(campaign.Run.Spotted);

        for (var i = 0; i < 300 && play.Caught is null; i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }

        Assert.Equal(RunEnd.CAUGHT, play.Caught!.End);
        Assert.Single(play.Caught.Lost);
        Assert.Null(campaign.Run);
        Assert.Throws<InvalidOperationException>(() => play.Step(Samples.Tick, GoblinInput.Wait));
    }

    [Fact]
    public void Reloading_DoesNotShakeOffAChase()
    {
        var (campaign, play) = Start();
        StartAHunt(campaign, play);
        while (campaign.Run!.Hp == 100)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }

        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, Busy(), Samples.Catalog, Samples.Balance, Tax);

        Assert.Equal(play.Goblin.Position, again.Goblin.Position);
        Assert.Equal(play.Goblin.Stamina, again.Goblin.Stamina);
        Assert.True(again.Squads[0].IsHunting);
        Assert.Equal(campaign.Run.Hp, loaded.Run!.Hp);
    }

    [Fact]
    public void Reloading_PutsAnUnnoticedGoblinAtTheEntrance_ButKeepsTheHeroesProgress()
    {
        var floor = Samples.Generator.Generate(Samples.Catalog.ThemeOf(1)!, 3)[0];
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 3);
        var play = new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, Tax);
        var entrance = play.Goblin.Position;
        var before = play.Squads[0].ProgressM;
        for (var i = 0; i < 51; i++)
        {
            play.Step(Samples.Tick, i < 5 ? new GoblinInput(1, 0, Stance.CROUCH) : GoblinInput.Wait);
        }

        Assert.NotEqual(entrance, play.Goblin.Position);
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, Tax);
        Assert.Equal(entrance, again.Goblin.Position);
        Assert.InRange(again.Seconds, 4.9, 5.2);
        Assert.InRange(again.Squads[0].ProgressM, before, before + 12);
    }

    [Fact]
    public void AStab_CountsAsBeingSpotted_AndHasAPause()
    {
        var (campaign, play) = Start();
        SneakUp(play);
        Assert.Null(new GoblinOnFloor(campaign, Busy(), Samples.Catalog, Samples.Balance).Stab(play.Squads));

        var struck = play.Stab();

        Assert.NotNull(struck);
        Assert.True(campaign.Run!.Spotted);
        Assert.NotNull(campaign.Run.FloorNow!.Hunted);
        Assert.Null(play.Stab());
        for (var i = 0; i < 14; i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }

        Assert.Null(play.Stab());
        play.Step(Samples.Tick, GoblinInput.Wait);
        Assert.NotNull(play.Stab());
    }

    [Fact]
    public void TheHobgoblin_HasNoShiv()
    {
        var (_, play) = Start(GoblinVariantId.HOBGOBLIN);
        SneakUp(play);

        Assert.Null(play.Stab());
    }

    [Fact]
    public void TheBell_SendsHeroesToLook()
    {
        var floor = Busy();
        floor = floor with { Population = floor.Population with { WayHome = new(1, new GridPoint(31, 4)) } };
        var (_, play) = Start(floor: floor);
        Assert.False(play.CallDumbwaiter());
        Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(30, 4))));

        Assert.True(play.CallDumbwaiter());
        Assert.Contains(play.Squads[0].Heroes, hero => play.Squads[0].StateOf(hero) == HeroState.INVESTIGATE);
    }

    [Fact]
    public void Heroes_TakeTheBestItem_WhichTheGoblinCanNoLongerPickUp()
    {
        var floor = Samples.Floor(loot:
        [
            new PlacedLoot(new ItemInstance("ring", "046"), 1, new GridPoint(36, 6), false),
            new PlacedLoot(new ItemInstance("dagger", "002"), 1, new GridPoint(32, 6), false),
        ]);
        var (campaign, play) = Start(floor: floor);
        Assert.True(play.Goblin.WalkTo(new WorldPoint(40, 10)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(72, 12)));
        Assert.True(play.Goblin.PickUp("ring", SackArea.MAIN, new GridPoint(0, 0), 0));
        while (!campaign.Run!.Taken.Contains("ring"))
        {
            foreach (var squad in play.Squads)
            {
                squad.Step(Samples.Tick, null);
            }
        }

        play.Goblin.Run(1.2);
        Assert.Null(play.Goblin.LastPickUp);
        Assert.Empty(campaign.Run.Sack.Items);
        Assert.Equal("ring", play.Squads[0].Heroes.SelectMany(hero => hero.Carried).Single().InstanceId);
        Assert.DoesNotContain("dagger", campaign.Run.Taken);
    }

    [Fact]
    public void BeatenMonsters_LootAndTheClock_SurviveAReload()
    {
        var floor = Busy(new PlacedLoot(new ItemInstance("ring", "046"), 1, new GridPoint(36, 6), false));
        var (campaign, play) = Start(floor: floor);
        Wait(play, 45);

        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, Tax);

        Assert.InRange(again.Seconds, 39.9, 45.1);
        Assert.Equal(MonsterMood.BEATEN, again.Monsters.Single().Mood);
        Assert.Contains("ring", loaded.Run!.Taken);
        Assert.Single(again.Squads[0].Heroes.SelectMany(hero => hero.Carried));
    }

    [Fact]
    public void Overtime_SendsAStrongerSquad_WhichLaterAlwaysKnowsWhereTheGoblinIs()
    {
        var (campaign, play) = Start();

        // In the tunnel, out of everyone's reach.
        Assert.True(play.Goblin.WalkTo(new WorldPoint(17, 3)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(40, 3), Stance.CROUCH));
        Wait(play, 299.9);
        Assert.Single(play.Squads);
        Assert.True(play.Squads[0].IsOver);

        Wait(play, 0.2);
        Assert.Equal(2, play.Squads.Count);
        Assert.Equal(play.Squads[0].Level + 1, play.Squads[1].Level);
        Wait(play, 179);
        Assert.False(play.Squads[1].IsHunting);
        Wait(play, 1);
        Assert.All(play.Squads[1].Heroes, hero => Assert.Equal(HeroState.GOBLIN_HUNT, play.Squads[1].StateOf(hero)));
        Wait(play, 30);
        Assert.Equal(100, campaign.Run!.Hp);
    }

    private static void Wait(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }
    }

    /// <summary>Monsters keep the heroes in the second room for half a minute.</summary>
    private static RunFloor Busy(params PlacedLoot[] loot)
    {
        var floor = Samples.Floor(loot: loot);
        return floor with
        {
            Population = floor.Population with
            {
                Denizens = [new PlacedDenizen(DenizenId.ORC_BRUISER, 1, new GridPoint(38, 5))],
            },
        };
    }

    private static (Campaign Campaign, FloorPlay Play) Start(
        GoblinVariantId goblin = GoblinVariantId.SNEAK, RunFloor? floor = null)
    {
        floor ??= Busy();
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        campaign.StartRun(goblin, 1, floor.Dungeon.Seed);
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, Tax));
    }

    /// <summary>Moves only the goblin, to right behind the last hero.</summary>
    private static void SneakUp(FloorPlay play)
    {
        Assert.True(play.Goblin.WalkTo(new WorldPoint(45, 10)));
        Assert.True(play.Goblin.WalkTo(new WorldPoint(play.Squads[0].Heroes[^1].Position.X - 1.2, 10), Stance.CROUCH));
    }

    private static void StartAHunt(Campaign campaign, FloorPlay play)
    {
        SneakUp(play);
        for (var i = 0; i < 100 && !play.Squads[0].IsHunting; i++)
        {
            play.Step(Samples.Tick, new GoblinInput(i % 2 == 0 ? 1 : -1, 0, Stance.WALK));
        }

        Assert.True(play.Squads[0].IsHunting);
        Assert.NotNull(campaign.Run);
    }

    [Fact]
    public void WalkingOverLooseCogs_TakesThemAlong_EvenWhenTheGoblinIsThenCaught()
    {
        var floor = Samples.Floor();
        floor = floor with { Contents = floor.Contents with { Cogs = new CogPile("floor1.cogs", 3, new GridPoint(7, 4)) } };
        var (campaign, play) = Stage.Start(floor);
        var pile = WorldPoint.MiddleOf(new GridPoint(7, 4));
        var found = 0;
        for (var i = 0; i < 60; i++)
        {
            Assert.True(campaign.Cogs == 0 || found == 3);
            play.Step(Samples.Tick, new GoblinInput(pile.X - play.Goblin.Position.X, pile.Y - play.Goblin.Position.Y, Stance.WALK));
            found += play.FoundCogs;
        }

        Assert.Equal((3, 3), (found, campaign.Cogs));
        Assert.Empty(campaign.Run!.Sack.Items);

        // They stay gone after loading, and stay in the count whatever happens next.
        (campaign, play) = Stage.Reload(campaign, floor);
        play.Step(Samples.Tick, GoblinInput.Wait);
        Assert.Equal((0, 3), (play.FoundCogs, campaign.Cogs));
        campaign.GetCaught(new TaxStatus());
        Assert.Equal(3, campaign.Cogs);
    }
}
