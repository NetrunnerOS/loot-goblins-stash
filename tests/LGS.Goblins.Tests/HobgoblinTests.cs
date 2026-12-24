using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

public sealed class HobgoblinTests
{
    private const string Dagger = "002";
    private const string OakBuckler = "003";
    private const string SunMace = "006";
    private const string Rapier = "009";
    private const string Stilettos = "011";
    private const string MithrilBuckler = "018";
    private const string SapCudgel = "107";
    private const string Coins = "041";

    [Theory]
    [InlineData(null, 12)]
    [InlineData(SunMace, 18)]
    [InlineData(SapCudgel, 26)]
    public void OneBlow_KnocksOutAHeroWhoLooksAway(string? weapon, double seconds)
    {
        var (campaign, play) = Behind(HeroClassId.CLERIC, Held(weapon));
        var cleric = Get(play, HeroClassId.CLERIC);

        Assert.Equal(new StrikeCheck(StrikeResult.KNOCK_OUT, cleric), play.Moves.Check());
        Assert.True(play.Moves.Strike());

        Assert.Equal(seconds, cleric.KnockedOutSeconds);
        Assert.False(campaign.Run!.SpottedHere);
        Assert.Equal(100, play.Goblin.Stamina.Value);
        var saved = campaign.ToState().Run!.FloorNow!.Squads[0].Heroes.Single(hero => hero.Class == HeroClassId.CLERIC);
        Assert.Equal((seconds, true), (saved.KnockedOutSeconds, saved.WasKnockedOut));
    }

    [Fact]
    public void ItWorksOnceForEachHero_AndNotTwiceInARow()
    {
        var (_, play) = Behind(HeroClassId.CLERIC);
        play.Moves.Strike();

        // The Mage was four metres away, heard the thump, and is walking up.
        Assert.False(play.Moves.Strike());
        Stage.Wait(play, 1);
        Assert.Equal(StrikeResult.TOO_SOON, play.Moves.Check().Result);

        var (_, later) = Load(new WorldPoint(62, 10), Only(HeroClassId.CLERIC, new WorldPoint(64, 10)) with { WasKnockedOut = true });
        Assert.Equal(StrikeResult.ONLY_ONCE, later.Moves.Check().Result);
        Assert.False(later.Moves.Strike());
    }

    [Fact]
    public void TheVanguard_NeedsTheCudgel()
    {
        var vanguard = Only(HeroClassId.VANGUARD, new WorldPoint(64, 10));

        Assert.Equal(StrikeResult.NEEDS_CUDGEL, Load(new WorldPoint(62, 10), vanguard).Play.Moves.Check().Result);
        Assert.Equal(StrikeResult.NEEDS_CUDGEL, Load(new WorldPoint(62, 10), vanguard, SunMace).Play.Moves.Check().Result);
        Assert.True(Load(new WorldPoint(62, 10), vanguard, SapCudgel).Play.Moves.Strike());
    }

    [Fact]
    public void OtherGoblins_CannotDoEither()
    {
        var play = Stage.Load(Samples.Floor(), new WorldPoint(62, 10), Stage.Line()).Play;

        Assert.Equal(StrikeResult.NOT_THIS_GOBLIN, play.Moves.Check().Result);
        Assert.False(play.Moves.Strike());
        Assert.Null(play.Goblin.Presence.Parries);
        Assert.NotNull(Behind(HeroClassId.CLERIC).Play.Goblin.Presence.Parries);
    }

    [Fact]
    public void WithNobodyAround_NothingHappens()
    {
        var (_, play) = Load(new WorldPoint(9, 9), Only(HeroClassId.CLERIC, new WorldPoint(64, 10)));

        Assert.Equal(new StrikeCheck(StrikeResult.NOBODY), play.Moves.Check());
        Assert.False(play.Moves.Strike());
        Assert.Equal(100, play.Goblin.Stamina.Value);
    }

    [Fact]
    public void SomeoneWhoIsOut_CanBeRobbed_TheBestFirst()
    {
        ItemInstance[] loot = [new("cheap", Dagger), new("coins", Coins) { StackUnits = 5 }, new("dear", MithrilBuckler)];
        var (campaign, play) = Load(
            new WorldPoint(62, 10), Only(HeroClassId.CLERIC, new WorldPoint(64, 10)) with { Carried = loot });
        Assert.False(play.Tricks.Steal());
        play.Moves.Strike();

        Assert.True(play.Tricks.Steal());
        Stage.Wait(play, 0.9);
        Assert.Empty(campaign.Run!.Sack.Items);
        Stage.Wait(play, 0.1);

        Assert.Equal("dear", play.Tricks.Stolen!.InstanceId);
        Assert.Equal(SackArea.SHIELD_HAND, Assert.Single(campaign.Run.Sack.Items).Area);
        while (play.Tricks.Steal())
        {
            Stage.Wait(play, 1);
        }

        Assert.Equal(3, campaign.Run.Sack.Items.Count);
        Assert.Empty(Get(play, HeroClassId.CLERIC).Carried);
    }

    [Fact]
    public void AHeroWhoComesTo_CannotBeRobbedAnyMore()
    {
        var (campaign, play) = Load(new WorldPoint(62, 10), Only(HeroClassId.CLERIC, new WorldPoint(64, 10)) with
        {
            KnockedOutSeconds = 0.5, WasKnockedOut = true, Alert = HeroState.INVESTIGATE, LastKnown = new WorldPoint(64, 10),
            Carried = [new("a", Dagger)],
        });

        Assert.True(play.Tricks.Steal());
        Stage.Wait(play, 1);

        Assert.Empty(campaign.Run!.Sack.Items);
        Assert.Null(play.Tricks.StealTarget);
    }

    [Theory]
    [InlineData(null, 0.4, 0.5)]
    [InlineData(OakBuckler, 0.6, null)]
    [InlineData(MithrilBuckler, 0.6, null)]
    public void AParry_StopsABlowThatLandsInTime(string? shield, double inTime, double? tooEarly)
    {
        var (campaign, play) = Facing(HeroClassId.CLERIC, inTime, Held(shield));
        var cleric = Get(play, HeroClassId.CLERIC);
        Assert.True(play.Moves.IsInTime(cleric));
        Assert.Equal(new StrikeCheck(StrikeResult.PARRY, cleric), play.Moves.Check());

        Assert.True(play.Moves.Strike());
        Assert.Equal(80, play.Goblin.Stamina.Value, 6);
        Hero? parried = null;
        for (var i = 0; i < 7; i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
            parried ??= play.Moves.JustParried;
        }

        Assert.Same(cleric, parried);
        Assert.Null(play.Moves.JustParried);
        Assert.False(play.Moves.Parrying);
        Assert.Equal(165, campaign.Run!.Hp);
        Assert.Equal((true, cleric.MaxHealth), (cleric.OffBalance, cleric.Health));

        if (tooEarly is { } early)
        {
            (campaign, play) = Facing(HeroClassId.CLERIC, early, Held(shield));
            Assert.False(play.Moves.IsInTime(Get(play, HeroClassId.CLERIC)));
            Assert.True(play.Moves.Strike());
            Stage.Wait(play, 0.7);
            Assert.Equal(150, campaign.Run!.Hp);
        }
    }

    [Fact]
    public void AParry_StopsOneBlow_ThenOpensAKnockOut()
    {
        var (campaign, play) = Load(
            Stage.Corridor,
            Raised(HeroClassId.ROGUE, new WorldPoint(41.5, 10), 0.2),
            Raised(HeroClassId.CLERIC, new WorldPoint(38.5, 10), 0.3));
        play.Moves.Strike();
        Stage.Wait(play, 0.3);

        Assert.Equal(150, campaign.Run!.Hp);
        Assert.Equal(new StrikeCheck(StrikeResult.KNOCK_OUT, Get(play, HeroClassId.ROGUE)), play.Moves.Check());
        Assert.True(play.Moves.Strike());
        Assert.True(Get(play, HeroClassId.ROGUE).KnockedOut);
        Assert.Equal(StrikeResult.TOO_SOON, play.Moves.Check().Result);
    }

    [Fact]
    public void ABlowThatIsAboutToLand_ComesBeforeAKnockOut()
    {
        var open = Raised(HeroClassId.ROGUE, new WorldPoint(41.5, 10), null) with { StaggeredSeconds = 2, OffBalanceSeconds = 2 };

        var (_, soon) = Load(Stage.Corridor, open, Raised(HeroClassId.CLERIC, new WorldPoint(38.5, 10), 0.4));
        Assert.Equal(new StrikeCheck(StrikeResult.PARRY, Get(soon, HeroClassId.CLERIC)), soon.Moves.Check());

        var (_, later) = Load(Stage.Corridor, open, Raised(HeroClassId.CLERIC, new WorldPoint(38.5, 10), 0.5));
        Assert.Equal(new StrikeCheck(StrikeResult.KNOCK_OUT, Get(later, HeroClassId.ROGUE)), later.Moves.Check());
    }

    [Theory]
    [InlineData(Dagger, 10)]
    [InlineData(Stilettos, 20)]
    [InlineData(Rapier, 25)]
    [InlineData(SunMace, 0)]
    public void ABlade_CutsWhoeverItParries(string weapon, int damage)
    {
        foreach (var id in new[] { HeroClassId.CLERIC, HeroClassId.VANGUARD })
        {
            var (_, play) = Facing(id, 0.2, weapon);
            play.Moves.Strike();
            Stage.Wait(play, 0.2);

            var hero = Get(play, id);
            Assert.Equal(hero.MaxHealth - damage, hero.Health);
            Assert.Equal(id != HeroClassId.VANGUARD, hero.OffBalance);
        }
    }

    [Fact]
    public void ABladeCanBeTheEndOfAHero()
    {
        var (campaign, play) = Load(Stage.Corridor, Raised(HeroClassId.CLERIC, new WorldPoint(41.5, 10), 0.2, health: 5), Dagger);
        play.Moves.Strike();
        Stage.Wait(play, 1);

        Assert.True(Get(play, HeroClassId.CLERIC) is { Fallen: true, OffBalance: false });
        Assert.Equal(165, campaign.Run!.Hp);
    }

    [Theory]
    [InlineData(null, 140, 0)]
    [InlineData(OakBuckler, 165, 0)]
    [InlineData(MithrilBuckler, 165, 25)]
    public void ABolt_TakesAShield(string? shield, int health, int damage)
    {
        var (campaign, play) = Load(Stage.Corridor, Raised(HeroClassId.MAGE, new WorldPoint(45, 10), 0.2), [Dagger, .. Held(shield)]);
        var mage = Get(play, HeroClassId.MAGE);
        Assert.Equal(shield is null ? StrikeResult.NEEDS_SHIELD : StrikeResult.PARRY, play.Moves.Check().Result);

        Assert.Equal(shield is not null, play.Moves.Strike());
        Stage.Wait(play, 0.2);

        Assert.Equal((health, mage.MaxHealth - damage), (campaign.Run!.Hp, mage.Health));
    }

    [Fact]
    public void AParry_TakesStamina_AndAPause()
    {
        var (_, play) = Facing(HeroClassId.CLERIC, 0.5);
        play.Moves.Strike();
        Assert.Equal(StrikeResult.TOO_SOON, play.Moves.Check().Result);
        Assert.False(play.Moves.Strike());
        Assert.Equal(80, play.Goblin.Stamina.Value, 6);

        var tired = Stage.Hunters(20).Heroes[0] with { Position = new WorldPoint(41.5, 10) };
        var (_, worn) = Load(Stage.Corridor, new Stamina(19, 0, false), [Squad(tired)]);
        Assert.Equal(StrikeResult.TOO_TIRED, worn.Moves.Check().Result);
        Assert.False(worn.Moves.Strike());
        Assert.Equal(19, worn.Goblin.Stamina.Value);
    }

    [Fact]
    public void ARaisedWeapon_IsStillUpAfterLoading()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Facing(HeroClassId.CLERIC, 0.5);
        play.Step(Samples.Tick, GoblinInput.Wait);
        campaign.Run!.KeepFloor(new FloorState([.. play.Squads.Select(squad => squad.Snapshot())], new HuntedGoblin(play.Goblin.Position, play.Goblin.Stamina)));

        var loaded = Stage.Reload(campaign, floor).Play;

        Assert.Equal(0.4, Get(loaded, HeroClassId.CLERIC).RaiseSeconds!.Value, 6);
        Assert.True(loaded.Moves.Strike());
        Stage.Wait(loaded, 0.5);
        Assert.True(Get(loaded, HeroClassId.CLERIC).OffBalance);
    }

    [Fact]
    public void AWeaponFromTheFloor_GoesInHisHand_AndIsHeardThere()
    {
        var floor = Samples.Floor(loot: new PlacedLoot(new ItemInstance("mace", SunMace), 0, new GridPoint(4, 4), false));
        var (campaign, goblin) = Samples.Start(floor, GoblinVariantId.HOBGOBLIN);
        goblin.Step(Samples.Tick, new GoblinInput(1, 0, Stance.WALK));
        var quiet = goblin.Presence.NoiseRadiusM;
        var place = campaign.Run!.Sack.FindPlace(new ItemInstance("mace", SunMace))!;

        Assert.True(goblin.PickUp("mace", place.Area, place.Origin, place.Rotation));
        goblin.Run(1.5);
        goblin.Step(Samples.Tick, new GoblinInput(1, 0, Stance.WALK));

        Assert.Equal(SackArea.WEAPON_HAND, Assert.Single(campaign.Run.Sack.Items).Area);
        Assert.True(goblin.Presence.NoiseRadiusM > quiet);
    }

    [Fact]
    public void ASecondSquad_HearsTheThumpToo()
    {
        var other = Squad(Only(HeroClassId.CLERIC, new WorldPoint(62, 13)) with { OnRoute = 60 });
        var (_, play) = Load(new WorldPoint(62, 10), new Stamina(100, 5, false),
            [Squad(Only(HeroClassId.CLERIC, new WorldPoint(64, 10))), other with { Searching = true }]);
        play.Moves.Strike();

        Assert.Contains(play.Squads[1].Heroes, hero => play.Squads[1].StateOf(hero) == HeroState.INVESTIGATE);
    }

    private static string[] Held(string? defId) => defId is null ? [] : [defId];

    private static Hero Get(FloorPlay play, HeroClassId id) => play.Squads[0].Heroes.Single(hero => hero.Def.Id == id);

    /// <summary>The whole squad, looking away, with him two metres behind the last of them.</summary>
    private static (Campaign Campaign, FloorPlay Play) Behind(HeroClassId last, params string[] held)
    {
        var line = Stage.Line();
        var at = line.Heroes.Single(hero => hero.Class == last).Position;
        return Load(new WorldPoint(at.X - 2, at.Y), new Stamina(100, 5, false), [line], held);
    }

    private static (Campaign Campaign, FloorPlay Play) Facing(HeroClassId id, double raised, params string[] held) =>
        Load(Stage.Corridor, Raised(id, new WorldPoint(41.5, 10), raised), held);

    private static HeroSnapshot Only(HeroClassId id, WorldPoint at) =>
        new(id, 200, at, 0, 0) { OnRoute = at.X - 10 };

    /// <summary>A hunter whose blow lands after this many seconds.</summary>
    private static HeroSnapshot Raised(HeroClassId id, WorldPoint at, double? seconds, int health = 200) => new(id, health, at, 180, 100)
    {
        Alert = HeroState.GOBLIN_HUNT, LastKnown = Stage.Corridor, RaiseSeconds = seconds,
    };

    private static SquadSnapshot Squad(params HeroSnapshot[] heroes) => new(1, 50, [.. Enum.GetValues<HeroClassId>().Select(id =>
        Array.Find(heroes, hero => hero.Class == id) ?? new HeroSnapshot(id, 0, new WorldPoint(70, 10), 0, 0))])
    {
        NextRoom = 1,
    };

    private static (Campaign Campaign, FloorPlay Play) Load(WorldPoint goblin, HeroSnapshot hero, params string[] held) =>
        Load(goblin, new Stamina(100, 5, false), [Squad(hero)], held);

    private static (Campaign Campaign, FloorPlay Play) Load(WorldPoint goblin, HeroSnapshot first, HeroSnapshot second) =>
        Load(goblin, new Stamina(100, 5, false), [Squad(first, second)]);

    private static (Campaign Campaign, FloorPlay Play) Load(
        WorldPoint goblin, Stamina stamina, IReadOnlyList<SquadSnapshot> squads, params string[] held)
    {
        var floor = Samples.Floor();
        var campaign = Samples.NewGame();
        var run = campaign.StartRun(GoblinVariantId.HOBGOBLIN, 1, floor.Dungeon.Seed);
        foreach (var (id, index) in held.Select((id, index) => (id, index)))
        {
            var item = new ItemInstance($"h{index}", id);
            var place = run.Sack.FindPlace(item)!;
            Assert.Equal(SackResult.OK, run.Take(item, place.Area, place.Origin, place.Rotation));
        }

        run.KeepFloor(new FloorState(squads, new HuntedGoblin(goblin, stamina)));
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
