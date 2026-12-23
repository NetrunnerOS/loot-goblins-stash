using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>What cursed items do to the goblin that carries them.</summary>
public sealed class CurseTests
{
    private const string Idol = "063";
    private const string Skull = "064";
    private const string Kris = "065";
    private const string Coin = "067";
    private const string Hourglass = "068";
    private const string Goblet = "070";
    private const string Lute = "072";
    private const string Abacus = "073";
    private const string Grimoire = "074";
    private const string Shackle = "075";
    private const string Crown = "076";
    private const string Pouch = "041";
    private const string Token = "095"; // Skeletons leave its carrier alone.

    [Fact]
    public void TheIdol_GrowsUpToEightKilos_AndKeepsItWhenDropped()
    {
        var (campaign, play) = Start(Item(Idol));
        var run = campaign.Run!;
        Assert.Equal(2, run.Sack.CarriedKg, 6);
        Wait(play, 120);
        Assert.Equal(3, run.Sack.CarriedKg, 6);

        Assert.Equal(SackResult.OK, run.Drop("c0", new GridPoint(4, 4)));
        run.StepCurses(600);
        Assert.Equal(SackResult.OK, TakeBack(run));
        Assert.Equal(3, run.Sack.CarriedKg, 6);

        run.StepCurses(3600);
        Assert.Equal(10, run.Sack.CarriedKg, 6);
    }

    [Fact]
    public void TheSkull_RattlesEvery25Seconds()
    {
        var (_, play) = Start(Item(Skull));

        Assert.Equal([25, 50, 75], Happenings(play, 80, CurseHappening.NOISE, 8));
    }

    [Fact]
    public void TheCoin_ScreamsOnce_EvenWhenPickedUpAgain()
    {
        var (campaign, play) = Start(Item(Coin));

        Assert.Equal([0.1], Happenings(play, 10, CurseHappening.NOISE, 14));
        Assert.Equal(SackResult.OK, campaign.Run!.Drop("c0", new GridPoint(4, 4)));
        Assert.Equal(SackResult.OK, TakeBack(campaign.Run));
        Assert.Empty(Happenings(play, 10, CurseHappening.NOISE, 14));
    }

    [Fact]
    public void TheCrown_TakesOneHealthEvery15Seconds_AndCanGetTheGoblinCaught()
    {
        var (campaign, play) = Start(Item(Crown));
        var hp = campaign.Run!.Hp;
        Wait(play, 31);
        Assert.Equal(hp - 2, campaign.Run.Hp);

        campaign.Hurt(campaign.Run.Hp - 1, new TaxStatus());
        Wait(play, 15);
        Assert.Equal(RunEnd.CAUGHT, play.Caught?.End);
    }

    [Fact]
    public void ALiftedCurse_DoesNothing()
    {
        var lifted = new CurseState(false, []);
        var (_, play) = Start(Item(Skull) with { CurseState = lifted }, Item(Crown) with { CurseState = lifted });
        for (var i = 0; i < 600; i++)
        {
            play.Step(Samples.Tick, default);
            Assert.Empty(play.Curses);
        }
    }

    [Fact]
    public void TheHourglass_HurtsUnlessFlippedInTime()
    {
        var (campaign, play) = Start(Item(Hourglass));
        var run = campaign.Run!;
        var hp = run.Hp;
        Wait(play, 50);
        Assert.Equal(SackResult.OK, play.Flip("c0"));
        Assert.Equal(180, Assert.Single(run.Sack.Items).Placement.Rotation);
        Wait(play, 59);
        Assert.Equal(hp, run.Hp);
        Assert.Equal(1, SecondsLeft(run)!.Value, 6);

        Wait(play, 2);
        Assert.Equal(hp - 10, run.Hp);
        Assert.Equal(59, SecondsLeft(run)!.Value, 6);
    }

    [Fact]
    public void TheKris_BitesOnlyWhenItReallyMoves()
    {
        var (campaign, play) = Start(Item(Kris), Item(Skull));
        var run = campaign.Run!;
        var hp = run.Hp;

        Assert.Equal(SackResult.OK, play.Rearrange("c0", SackArea.MAIN, new GridPoint(0, 0), 0));
        Assert.Equal(SackResult.OVERLAP, play.Rearrange("c0", SackArea.MAIN, new GridPoint(1, 0), 0));
        Assert.Equal(SackResult.OK, play.Rearrange("c1", SackArea.MAIN, new GridPoint(4, 0), 0));
        Assert.Equal(hp, run.Hp);

        Assert.Equal(SackResult.OK, play.Rearrange("c0", SackArea.MAIN, new GridPoint(0, 0), 90));
        Assert.Equal(hp - 3, run.Hp);
        campaign.Hurt(run.Hp - 3, new TaxStatus());
        Assert.Equal(SackResult.OK, play.Rearrange("c0", SackArea.MAIN, new GridPoint(0, 1), 90));
        Assert.Equal(RunEnd.CAUGHT, play.Caught?.End);
        Assert.Throws<InvalidOperationException>(() => play.Flip("c0"));
    }

    [Theory]
    [InlineData(1, 0, 12, 10)] // Beside it.
    [InlineData(1, 2, 17, 0)] // Only the corners touch.
    [InlineData(3, 0, 17, 0)] // Apart.
    public void TheGoblet_EatsFromAPouchThatTouchesIt(int x, int y, int left, int bonus)
    {
        var (campaign, play) = Start(Item(Goblet));
        var run = campaign.Run!;
        var coins = new ItemInstance("coins", Pouch) { StackUnits = 17 };
        Assert.Equal(SackResult.OK, run.Take(coins, SackArea.MAIN, new GridPoint(x, y), 0));
        var values = new ValuationRules(Samples.Balance);
        var worth = Worth();
        Wait(play, 61);

        Assert.Equal(left, run.Sack.Items.Single(item => item.Def.Id == Pouch).Instance.StackUnits);
        Assert.Equal(worth + bonus, Worth(), 6);

        double Worth() => values.GrossGP(run.Sack.Items.Where(item => item.Def.Id == Goblet)
            .Select(item => new LootItem(item.Def, item.Instance)).Single());
    }

    [Fact]
    public void TheGoblet_EmptiesAPouch_AndLeavesAnythingLessThanAMeal()
    {
        var (campaign, play) = Start(Item(Goblet));
        var run = campaign.Run!;
        run.Take(new ItemInstance("a", Pouch) { StackUnits = 10 }, SackArea.MAIN, new GridPoint(1, 0), 0);
        run.Take(new ItemInstance("b", Pouch) { StackUnits = 4 }, SackArea.MAIN, new GridPoint(0, 2), 0);
        Wait(play, 250);

        Assert.Equal(["b", "c0"], run.Sack.Items.Select(item => item.Instance.InstanceId).Order());
        Assert.Equal(20, run.Sack.Items.Single(item => item.Def.Id == Goblet).Instance.BonusGP);
    }

    [Fact]
    public void TheLute_IsHeardTenMetresAway_OnlyWhenSprinting()
    {
        var (_, play) = Start(Item(Lute));
        var (_, plain) = Start(Item(Lute) with { CurseState = new CurseState(false, []) });
        foreach (var each in new[] { play, plain })
        {
            each.Step(Samples.Tick, new GoblinInput(1, 0, Stance.WALK));
        }

        Assert.Equal(plain.Goblin.Presence.NoiseRadiusM, play.Goblin.Presence.NoiseRadiusM);
        foreach (var each in new[] { play, plain })
        {
            each.Step(Samples.Tick, new GoblinInput(1, 0, Stance.SPRINT));
        }

        Assert.True(plain.Goblin.Presence.NoiseRadiusM < 10);
        Assert.Equal(10, play.Goblin.Presence.NoiseRadiusM);
    }

    [Theory]
    [InlineData(MonsterMood.CALM, Token)]
    [InlineData(MonsterMood.ANGRY, Token, Abacus)]
    public void TheAbacus_TurnsSkeletonsOnTheGoblin_UntilTheyAreBribed(MonsterMood mood, params string[] carried)
    {
        var floor = Samples.Floor();
        floor = floor with
        {
            Population = floor.Population with { Denizens = [new PlacedDenizen(DenizenId.SKELETON_CREW, 0, new GridPoint(6, 6))] },
        };
        var (_, play) = Start(floor, [.. carried.Select(Item)]);
        Wait(play, 1);
        var crew = Assert.Single(play.Monsters);
        Assert.Equal(mood, crew.Mood);

        Assert.Equal(BribeResult.OK, play.Bribe(crew, MonsterDeal.IGNORE, BribePayment.With("c0")));
        Wait(play, 5);
        Assert.NotEqual(MonsterMood.ANGRY, crew.Mood);
    }

    [Fact]
    public void TheGrimoire_TellsHeroesHowFarItDarkens()
    {
        Assert.Equal(3, Start(Item(Grimoire)).Play.Goblin.Presence.PutsOutLightM);
        Assert.Equal(0, Start(Item(Skull)).Play.Goblin.Presence.PutsOutLightM);
    }

    [Fact]
    public void TheShackle_KeepsTheGoblinOutOfVents_ButLetsItCrawlOut()
    {
        var mouth = new WorldPoint(19, 3);
        var inside = new WorldPoint(25, 3);
        var (campaign, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(mouth));
        Assert.True(goblin.WalkTo(inside));
        Assert.Equal(SackResult.OK, campaign.Run!.Take(Item(Shackle), SackArea.MAIN, new GridPoint(0, 0), 0));
        Assert.True(goblin.KeptOutOfVents);

        Assert.True(goblin.WalkTo(mouth));
        Assert.True(goblin.WalkTo(new WorldPoint(17, 3)));
        Assert.False(goblin.WalkTo(inside));
    }

    [Fact]
    public void Clocks_AreSavedWithTheirItems()
    {
        var (campaign, play) = Start(Item(Hourglass), Item(Goblet));
        Wait(play, 20);
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);

        Assert.Equal(40, SecondsLeft(loaded.Run!)!.Value, 6);
    }

    private static SackResult TakeBack(Run run) =>
        run.Take(Assert.Single(run.Dropped).Item, SackArea.MAIN, new GridPoint(0, 0), 0);

    private static double? SecondsLeft(Run run) =>
        run.Sack.Items.Select(item => CurseRules.SecondsToFlip(item.Def, item.Instance)).Min();

    /// <summary>The moments, in seconds from now, when a curse did one kind of thing.</summary>
    private static List<double> Happenings(FloorPlay play, double seconds, CurseHappening what, double amount)
    {
        var times = new List<double>();
        for (var i = 1; i <= Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, default);
            foreach (var curse in play.Curses)
            {
                Assert.Equal((what, amount), (curse.What, curse.Amount));
                times.Add(Math.Round(i * Samples.Tick, 1));
            }
        }

        return times;
    }

    private static void Wait(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick) && play.Caught is null; i++)
        {
            play.Step(Samples.Tick, default);
        }
    }

    private static ItemInstance Item(string id) => new("", id);

    private static (Campaign Campaign, FloorPlay Play) Start(params ItemInstance[] carried) => Start(Samples.Floor(), carried);

    /// <summary>Packs each item in the first spot where it fits, as c0, c1 and so on. The floor has no heroes nearby.</summary>
    private static (Campaign Campaign, FloorPlay Play) Start(RunFloor floor, ItemInstance[] carried)
    {
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, floor.Dungeon.Seed);
        for (var i = 0; i < carried.Length; i++)
        {
            var place = run.Sack.FindPlace(carried[i])!;
            Assert.Equal(
                SackResult.OK, run.Take(carried[i] with { InstanceId = $"c{i}" }, SackArea.MAIN, place.Origin, place.Rotation));
        }

        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
