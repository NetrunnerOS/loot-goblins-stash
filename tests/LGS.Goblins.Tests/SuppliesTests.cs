using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>
/// Supplies on the small floor. Room 0 is at x 0 to 20 m, room 1 at 60 to 80 m, a corridor joins them at y 8 to 12 m,
/// and the squad starts in the middle of room 1. The goblin starts at (9, 9).
/// </summary>
public sealed class SuppliesTests
{
    private const string Dagger = "002";
    private const string Hourglass = "068";
    private static readonly WorldPoint Post = new(17, 17);

    [Fact]
    public void AThrow_LandsWhereItIsAimed_UpTo8MetresAway_AndBeforeWalls()
    {
        var (_, play) = Start();
        Assert.Equal(new WorldPoint(12, 9), play.Supplies.LandingSpot(new WorldPoint(12, 9)));
        Assert.Equal(new WorldPoint(17, 9), play.Supplies.LandingSpot(new WorldPoint(50, 9)));
        Assert.Equal(play.Goblin.Position, play.Supplies.LandingSpot(play.Goblin.Position));

        // The room ends at y 0.
        var wall = play.Supplies.LandingSpot(new WorldPoint(9, -20));
        Assert.Equal(9, wall.X, 6);
        Assert.InRange(wall.Y, 1, 1.1);
        Go(play, 9, 3);
        Assert.InRange(play.Supplies.LandingSpot(new WorldPoint(9, -20)).Y, 0, 0.1);
        Assert.Throws<ArgumentOutOfRangeException>(() => play.Supplies.Use("c0", new WorldPoint(double.NaN, 0)));
    }

    [Fact]
    public void OneSupplyASecond_EvenWhileRunning()
    {
        var (campaign, play) = Start(SupplyIds.SmokeBomb, SupplyIds.SmokeBomb, Dagger);
        Assert.False(play.Supplies.Use("c2", Post));
        Assert.False(play.Supplies.Use("missing", Post));
        play.Step(Samples.Tick, new GoblinInput(1, 0, Stance.SPRINT));

        Assert.True(play.Supplies.Use("c0", Post));
        Assert.Equal(1, play.Goblin.UseSeconds);
        Assert.False(play.Supplies.Use("c1", Post));
        Wait(play, 0.9);
        Assert.False(play.Supplies.Use("c1", Post));
        Wait(play, 0.1);
        Assert.True(play.Supplies.Use("c1", Post));
        Assert.Equal(["c2"], campaign.Run!.Sack.Items.Select(item => item.Instance.InstanceId));
        Assert.False(campaign.Run.SpottedHere);
    }

    [Fact]
    public void Throwing_DropsATask()
    {
        var (campaign, play) = Start(SupplyIds.SmokeBomb, SupplyIds.ElixirOfHaste);
        Assert.True(play.Goblin.Consume("c1"));
        Assert.True(play.Supplies.Use("c0", Post));

        Assert.Null(play.Goblin.Task);
        Wait(play, 2);
        Assert.Equal(0, campaign.Run!.Food.HasteSeconds);
    }

    [Fact]
    public void Smoke_HidesTheGoblinFromEveryoneBehindIt_For9Seconds()
    {
        var (_, play) = Start(SupplyIds.SmokeBomb);
        Assert.True(play.Supplies.Use("c0", new WorldPoint(14, 9)));

        var goblin = play.Goblin.Presence;
        Assert.True(goblin.IsHiddenFrom(new WorldPoint(30, 9)));
        Assert.True(goblin.IsHiddenFrom(new WorldPoint(14, 9)));
        Assert.True(goblin.IsHiddenFrom(new WorldPoint(9, 17)) == false);
        Assert.False(goblin.IsHiddenFrom(new WorldPoint(3, 9)));

        // Inside the cloud nobody sees the goblin at all.
        Go(play, 14, 9);
        Assert.True(play.Goblin.Presence.IsHiddenFrom(new WorldPoint(14, 2)));
        Wait(play, 9);
        Assert.Empty(play.Supplies.Hazards);
        Assert.False(play.Goblin.Presence.IsHiddenFrom(new WorldPoint(30, 9)));
    }

    [Fact]
    public void AFlash_BlindsHeroesInFront_ButNotBehind()
    {
        var play = Hunted(SupplyIds.FlashEgg, SupplyIds.FlashEgg);
        var heroes = play.Squads[0].Heroes;
        Assert.True(play.Supplies.Use("c0", new WorldPoint(0, 10)));
        Assert.All(heroes, hero => Assert.False(hero.Blinded));

        Wait(play, 1);
        var near = heroes.ToLookup(hero => play.Goblin.Position.DistanceTo(hero.Position) <= 6);
        Assert.True(play.Supplies.Use("c1", new WorldPoint(80, 10)));
        Assert.True(near[true].Count() > 1);
        Assert.All(near[true], hero => Assert.True(hero.Blinded));
        Assert.All(near[false], hero => Assert.False(hero.Blinded));
        Wait(play, 3.5);
        Assert.All(heroes, hero => Assert.False(hero.Blinded));
    }

    [Fact]
    public void ADecoy_DrawsHeroesWhereItLands()
    {
        // They stand at x 64 to 70.
        var play = AtTheEnd(Samples.Floor(), new WorldPoint(52, 10), HeroState.DELVE, SupplyIds.DecoyCracker);
        var spot = play.Supplies.LandingSpot(new WorldPoint(59, 11));
        Assert.Equal(new WorldPoint(59, 11), spot);
        Assert.True(play.Supplies.Use("c0", spot));

        Assert.All(play.Squads[0].Heroes, hero => Assert.Equal((HeroState.INVESTIGATE, spot), (hero.Alert, hero.LastKnown)));
    }

    [Fact]
    public void Grease_TripsRunningHeroesOnce_ButNotTheVanguard()
    {
        var play = Hunted(SupplyIds.BatGrease);
        var heroes = play.Squads[0].Heroes;
        Assert.True(play.Supplies.Use("c0", new WorldPoint(46, 10)));
        play.Step(Samples.Tick, GoblinInput.Wait);

        Assert.Equal(["hero0.ROGUE", "hero0.MAGE", "hero0.CLERIC"], Assert.Single(play.Supplies.Hazards).Caught);
        Assert.All(heroes, hero => Assert.Equal(hero.Def.Id == HeroClassId.VANGUARD ? 0 : 1.9, hero.StaggeredSeconds, 6));

        // They get up in the middle of it and run on.
        Wait(play, 2.2);
        Assert.All(heroes, hero => Assert.Equal(0, hero.StaggeredSeconds));
    }

    [Fact]
    public void Tar_HoldsEveryHeroOnce_AlsoTheVanguard()
    {
        var play = Hunted(SupplyIds.TarBladder);
        Assert.True(play.Supplies.Use("c0", new WorldPoint(46, 10)));
        var before = play.Squads[0].Heroes.Select(hero => hero.Position).ToArray();
        Flee(play, 4.9);
        Assert.Equal(before, play.Squads[0].Heroes.Select(hero => hero.Position));
        Assert.All(play.Squads[0].Heroes, hero => Assert.True(hero.Stuck));

        Flee(play, 1);
        Assert.All(play.Squads[0].Heroes, hero => Assert.False(hero.Stuck));
        Assert.NotEqual(before, play.Squads[0].Heroes.Select(hero => hero.Position));
        Assert.Equal(54.1, Assert.Single(play.Supplies.Hazards).SecondsLeft!.Value, 6);
    }

    [Fact]
    public void AWire_LiesAtTheGoblinsFeet_AndTripsTheFirstWhoIsNotTheVanguard()
    {
        var play = Hunted(SupplyIds.PianoWire);
        Assert.True(play.Supplies.Use("c0", Post));
        var wire = Assert.Single(play.Supplies.Hazards);
        Assert.Equal((HazardKind.WIRE, play.Goblin.Position, null), (wire.Kind, wire.At, wire.SecondsLeft));

        for (var i = 0; i < 100 && play.Supplies.Hazards.Count > 0; i++)
        {
            play.Step(Samples.Tick, new GoblinInput(-1, 0, Stance.WALK));
        }

        Assert.Empty(play.Supplies.Hazards);
        var tripped = Assert.Single(play.Squads[0].Heroes, hero => hero.StaggeredSeconds > 0);
        Assert.NotEqual(HeroClassId.VANGUARD, tripped.Def.Id);
        Assert.InRange(tripped.Position.DistanceTo(wire.At), 0, 1.6);
    }

    [Fact]
    public void AStench_TakesTheGoblinsBreath_ButATonicStillHelps()
    {
        var (campaign, play) = Start(SupplyIds.StenchGourd, SupplyIds.StaminaTonic);
        while (play.Goblin.Stamina.Value > 0)
        {
            play.Step(Samples.Tick, new GoblinInput(0, play.Goblin.Position.Y > 10 ? -1 : 1, Stance.SPRINT));
        }

        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
        Wait(play, 5);
        Assert.True(play.Goblin.InStench);
        Assert.Equal(0, play.Goblin.Stamina.Value);

        Assert.True(play.Goblin.Consume("c1"));
        Wait(play, 9.5);
        Assert.Equal(50, play.Goblin.Stamina.Value, 6);
        Wait(play, 6);
        Assert.False(play.Goblin.InStench);
        Assert.True(play.Goblin.Stamina.Value > 50);
        Assert.NotNull(campaign.Run);
    }

    [Fact]
    public void AStenchInTheCamp_DrivesHeroesOut()
    {
        var floor = Samples.Floor();
        var camp = floor.Dungeon.Rooms[1] with { Archetype = RoomArchetypeId.CAMP_ALCOVE };
        floor = floor with { Dungeon = floor.Dungeon with { Rooms = [floor.Dungeon.Rooms[0], camp] } };
        var play = AtTheEnd(floor, new WorldPoint(52, 10), HeroState.CAMP_RECOVERY, SupplyIds.StenchGourd);
        Assert.Equal(1, play.Squads[0].CampingIn);

        // It lands in front of the door, and still reaches inside.
        Assert.True(play.Supplies.Use("c0", new WorldPoint(59, 10)));
        Go(play, 40, 10, Stance.SPRINT);
        Assert.True(play.Squads[0].CampStinks);
        Wait(play, 5);
        Assert.All(play.Squads[0].Heroes, hero => Assert.False(camp.Contains(hero.Position.Tile) && hero.Position.X > 60));

        Wait(play, 15);
        Assert.False(play.Squads[0].CampStinks);
    }

    [Fact]
    public void HolyWater_StunsSkeletonsFor10Seconds()
    {
        var (campaign, play) = Start(Floor(DenizenId.SKELETON_CREW), SupplyIds.HolyWater, SupplyIds.HolyWater);
        Go(play, 10, 16);
        Assert.True(play.Supplies.Use("c0", Post));
        var crew = play.Monsters.Single();
        Assert.True(crew.Stunned);

        // They do not mind the goblin next to them until it wears off.
        Go(play, 16, 16);
        Assert.Equal(MonsterMood.CALM, crew.Mood);
        for (var i = 0; i < 100 && crew.Stunned; i++)
        {
            Wait(play, 0.1);
        }

        Wait(play, 0.3);
        Assert.Equal(MonsterMood.ANGRY, crew.Mood);

        Assert.True(play.Supplies.Use("c1", crew.Position));
        var (health, at) = (campaign.Run!.Hp, crew.Position);
        Wait(play, 9.8);
        Assert.Equal((health, at), (campaign.Run.Hp, crew.Position));
    }

    [Fact]
    public void HolyWater_DoesNothingToOrcs_ButTarHoldsAngryOnes()
    {
        var (_, play) = Start(Floor(DenizenId.ORC_BRUISER), SupplyIds.HolyWater, SupplyIds.TarBladder, SupplyIds.FlashEgg);
        var orcs = play.Monsters.Single();
        Go(play, 14, 16);
        Assert.True(play.Supplies.Use("c0", orcs.Position));
        Assert.False(orcs.Stunned);
        Wait(play, 1);
        Assert.True(play.Supplies.Use("c1", orcs.Position));
        Wait(play, 0.2);
        Assert.False(orcs.Stunned);

        Wait(play, 5);
        Assert.Equal(MonsterMood.ANGRY, orcs.Mood);
        Assert.True(orcs.Stunned);
        Assert.Equal(["monster0"], play.Supplies.Hazards.Single().Caught);
        Wait(play, 5);
        Assert.False(orcs.Stunned);

        Assert.True(play.Supplies.Use("c2", orcs.Position));
        Assert.True(orcs.Stunned);
    }

    [Fact]
    public void AngryMonsters_LoseAGoblinInSmoke()
    {
        var (campaign, play) = Start(Floor(DenizenId.SKELETON_CREW), SupplyIds.SmokeBomb);
        Go(play, 13, 15);
        var crew = play.Monsters.Single();
        Assert.Equal(MonsterMood.ANGRY, crew.Mood);

        Assert.True(play.Supplies.Use("c0", play.Goblin.Position));
        var health = campaign.Run!.Hp;
        Wait(play, 5.2);
        Assert.Equal((MonsterMood.CALM, health), (crew.Mood, campaign.Run.Hp));
    }

    [Fact]
    public void LiquidShadow_HidesTheGoblin_ExceptInBrightLight()
    {
        var (_, play) = Start(SupplyIds.LiquidShadow);
        Drink(play, "c0");
        Assert.Equal(0, play.Goblin.Presence.ShadowSightMult);
        Wait(play, 7);
        Assert.Equal(1, play.Goblin.Presence.ShadowSightMult);
    }

    [Fact]
    public void Haste_MakesItFaster_AndACaveShroomMakesItWorkFaster()
    {
        var loot = new PlacedLoot(new ItemInstance("loot", Dagger), 0, new GridPoint(4, 4), Bonus: false);
        var (_, play) = Start(Samples.Floor(loot: loot), SupplyIds.ElixirOfHaste, SupplyIds.CaveShroom);
        var plain = Metres();
        Drink(play, "c0");
        Assert.Equal(1.35, Metres() / plain, 6);

        Go(play, 9, 9);
        Assert.Equal(1, play.Goblin.SecondsToTake(Assert.Single(play.Goblin.LootInReach)));
        Drink(play, "c1");
        Assert.Equal(0.5, play.Goblin.SecondsToTake(Assert.Single(play.Goblin.LootInReach)));

        double Metres()
        {
            var before = play.Goblin.Position;
            play.Goblin.Run(1, new GoblinInput(1, 0, Stance.WALK));
            return play.Goblin.Position.DistanceTo(before);
        }
    }

    [Fact]
    public void ADraught_TakesOneStillSecond_ThenHeals()
    {
        var (campaign, play) = Start(SupplyIds.HealingDraught);
        campaign.Hurt(50, new TaxStatus());
        Drink(play, "c0");
        Assert.Equal(50, campaign.Run!.Hp);
        Wait(play, 4);
        Assert.Equal(75, campaign.Run.Hp);
    }

    [Fact]
    public void WrapsAndHolyWater_WorkAtOnce_ButOnlyWhereTheyHelp()
    {
        var (campaign, play) = Start(SupplyIds.MuffleWax, SupplyIds.HolyWater, Dagger, Hourglass);
        Assert.False(play.Supplies.CanUseOn("c1", "c2"));
        Assert.False(play.Supplies.UseOn("c1", "c2"));
        Assert.True(play.Supplies.UseOn("c0", "c2"));
        Assert.False(play.Supplies.UseOn("c1", "c3"));
        Wait(play, 1);
        Assert.True(play.Supplies.UseOn("c1", "c3"));

        var items = campaign.Run!.Sack.Items.ToDictionary(item => item.Instance.InstanceId, item => item.Instance);
        Assert.Equal(ItemWrap.MUFFLE_WAX, items["c2"].Wrap);
        Assert.Equal(60, items["c3"].CurseState!.AsleepSeconds);
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void WhatLiesOnTheFloor_SurvivesALoad()
    {
        var floor = Samples.Floor();
        var (campaign, play) = Start(floor, SupplyIds.StenchGourd, SupplyIds.PianoWire);
        play.Supplies.Use("c0", play.Goblin.Position);
        Wait(play, 1);
        play.Supplies.Use("c1", play.Goblin.Position);

        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        var again = new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, new TaxStatus());
        Assert.Equal([(HazardKind.STENCH, 19), (HazardKind.WIRE, null)], again.Supplies.Hazards.Select(
            hazard => (hazard.Kind, hazard.SecondsLeft)));
        Assert.True(again.Goblin.InStench);
    }

    [Fact]
    public void EverySupplyThatCanBeUsed_IsKnown()
    {
        Assert.Equal(
            ["079", "080", "082", "083", "084", "086", "089", "098"],
            Samples.Catalog.Items.Keys.Where(Supplies.IsThrown).Order());
        Assert.Equal(["084", "090", "105"], Samples.Catalog.Items.Keys.Where(Supplies.IsPutOn).Order());
        Assert.Equal(["077", "078", "085", "087", "088", "091", "092"], Samples.Catalog.Items.Keys.Where(FoodRules.IsFood).Order());
    }

    private static void Drink(FloorPlay play, string id)
    {
        Assert.True(play.Goblin.Consume(id));
        Wait(play, 1);
    }

    /// <summary>
    /// The goblin stands in the corridor at (40, 10), and hunting heroes come at it from x 44, 45, 46 and 47.
    /// </summary>
    private static FloorPlay Hunted(params string[] carried)
    {
        var goblin = new WorldPoint(40, 10);
        return Load(Samples.Floor(), goblin, new SquadSnapshot(1, 60, [.. Enum.GetValues<HeroClassId>().Select((id, i) =>
            new HeroSnapshot(id, 50, new WorldPoint(44 + i, 10), 180, 100) { Alert = HeroState.GOBLIN_HUNT, LastKnown = goblin })])
        {
            NextRoom = 1,
        }, carried);
    }

    /// <summary>The heroes stand in line in the second room, hurt, the first of them in the middle.</summary>
    private static FloorPlay AtTheEnd(RunFloor floor, WorldPoint goblin, HeroState activity, params string[] carried) =>
        Load(floor, goblin, new SquadSnapshot(1, 60, [.. Enum.GetValues<HeroClassId>().Select((id, i) =>
            new HeroSnapshot(id, 10, new WorldPoint(70 - (2 * i), 10), 0, 0) { OnRoute = 60 - (2 * i) })])
        {
            Activity = activity, NextRoom = 1,
        }, carried);

    private static FloorPlay Load(RunFloor floor, WorldPoint goblin, SquadSnapshot squad, string[] carried)
    {
        var (campaign, _) = Start(floor, carried);
        campaign.Run!.KeepFloor(new FloorState([squad], new HuntedGoblin(goblin, new Stamina(100, 5, false))));
        return new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus());
    }

    private static void Flee(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, new GoblinInput(-1, 0, Stance.WALK));
        }
    }

    private static void Wait(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }
    }

    private static void Go(FloorPlay play, double x, double y, Stance stance = Stance.WALK)
    {
        for (var i = 0; i < 1000; i++)
        {
            var from = play.Goblin.Position;
            if (from.DistanceTo(new WorldPoint(x, y)) < 0.3)
            {
                return;
            }

            play.Step(Samples.Tick / 2, new GoblinInput(x - from.X, y - from.Y, stance));
        }

        Assert.Fail($"Cannot get to ({x}, {y}).");
    }

    /// <summary>One group of monsters at (17, 17).</summary>
    private static RunFloor Floor(DenizenId id)
    {
        var floor = Samples.Floor();
        return floor with
        {
            Population = floor.Population with { Denizens = [new PlacedDenizen(id, 0, new GridPoint(8, 8))] },
        };
    }

    private static (Campaign Campaign, FloorPlay Play) Start(params string[] carried) => Start(Samples.Floor(), carried);

    private static (Campaign Campaign, FloorPlay Play) Start(RunFloor floor, params string[] carried)
    {
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, floor.Dungeon.Seed);
        for (var i = 0; i < carried.Length; i++)
        {
            var item = new ItemInstance($"c{i}", carried[i]);
            var place = run.Sack.FindPlace(item)!;
            Assert.Equal(SackResult.OK, run.Take(item, place.Area, place.Origin, place.Rotation));
        }

        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
