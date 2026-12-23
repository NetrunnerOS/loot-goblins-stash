using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;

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
        var again = new FloorPlay(loaded, Samples.Floor(), Samples.Catalog, Samples.Balance, Tax);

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
        Assert.InRange(again.Squads[0].ProgressM, before + 5, before + 12);
    }

    [Fact]
    public void AStab_CountsAsBeingSpotted_AndHasAPause()
    {
        var (campaign, play) = Start();
        SneakUp(play);
        Assert.Null(new GoblinOnFloor(campaign, Samples.Floor(), Samples.Catalog, Samples.Balance).Stab(play.Squads));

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
        var floor = Samples.Floor();
        floor = floor with { Population = floor.Population with { WayHome = new(1, new GridPoint(31, 4)) } };
        var (_, play) = Start(floor: floor);
        Assert.False(play.CallDumbwaiter());
        Assert.True(play.Goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(30, 4))));

        Assert.True(play.CallDumbwaiter());
        Assert.Contains(play.Squads[0].Heroes, hero => play.Squads[0].StateOf(hero) == HeroState.INVESTIGATE);
    }

    private static (Campaign Campaign, FloorPlay Play) Start(
        GoblinVariantId goblin = GoblinVariantId.SNEAK, ProcGen.RunFloor? floor = null)
    {
        floor ??= Samples.Floor();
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
}
