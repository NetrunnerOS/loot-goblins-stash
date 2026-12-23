using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

public sealed class GoblinOnFloorTests
{
    private static readonly GoblinInput Right = new(1, 0, Stance.WALK);

    [Theory]
    [InlineData(Stance.CROUCH, 1.8)] // 1.5 for other goblins
    [InlineData(Stance.WALK, 3.0)]
    [InlineData(Stance.SPRINT, 4.8)]
    public void Speeds_MatchTheRules(Stance stance, double metresPerSecond)
    {
        // A load between Nimble and Standard: 4.5 to 9 kg for the Sneak.
        var (_, goblin) = Samples.Start(Samples.Floor(), carried: ["099", "099", "099"]);
        Assert.Equal(LoadTier.STANDARD, goblin.Load.Tier);
        var start = goblin.Position;

        goblin.Run(1, new GoblinInput(3, 0, stance));

        Assert.Equal(metresPerSecond, goblin.Position.X - start.X, 6);
        Assert.Equal(stance, goblin.Stance);
    }

    [Fact]
    public void Walls_StopTheGoblin_AndItSlidesAlongThem()
    {
        var (_, goblin) = Samples.Start(Samples.Floor());

        goblin.Run(10, new GoblinInput(-1, -0.2, Stance.WALK));
        Assert.Equal(0.6, goblin.Position.X, 6);
        Assert.InRange(goblin.Position.Y, 0.6, 5);

        goblin.Run(10, new GoblinInput(-1, -1, Stance.WALK));
        Assert.Equal((0.6, 0.6), (Math.Round(goblin.Position.X, 6), Math.Round(goblin.Position.Y, 6)));
    }

    [Fact]
    public void AGoblinPushedSlantwiseAgainstAWall_KeepsItsWalkingSpeed()
    {
        // One arrow key walks slantwise to every wall.
        var (_, goblin) = Samples.Start(Samples.Floor(), carried: ["099", "099", "099"]);
        Assert.True(goblin.WalkTo(new WorldPoint(1, 18)));
        goblin.Run(1, new GoblinInput(-1, 0, Stance.WALK));
        var start = goblin.Position;

        goblin.Run(2, new GoblinInput(-1, -1, Stance.WALK));

        Assert.Equal(0.6, goblin.Position.X, 6);
        Assert.Equal(6, start.Y - goblin.Position.Y, 6);
    }

    [Theory]
    [InlineData(-0.9)]
    [InlineData(0.9)]
    public void AGoblinPushedAtAWallJustBesideAnOpening_GoesIn(double beside)
    {
        // The vent runs along row 1, so its middle is at 3 m.
        var (_, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(new WorldPoint(16, 3 + beside)));
        for (var i = 0; i < 100 && Math.Abs(goblin.Position.Y - 3 - beside) > 1e-9; i++)
        {
            goblin.Step(0.001, new GoblinInput(0, 3 + beside - goblin.Position.Y, Stance.WALK));
        }

        goblin.Run(4, Right);

        Assert.InRange(goblin.Position.X, 21, 30);
        Assert.InRange(goblin.Position.Y, 2.6, 3.4);
    }

    [Fact]
    public void AGoblinPushedAtAWallFarFromAnOpening_StaysPut()
    {
        var (_, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(new WorldPoint(16, 5.5)));
        var y = goblin.Position.Y;

        goblin.Run(4, Right);

        Assert.Equal(20 - 0.6, goblin.Position.X, 6);
        Assert.Equal(y, goblin.Position.Y, 6);
    }

    [Fact]
    public void Walls_NeverMakeAGoblinFaster()
    {
        var map = Samples.Start(Samples.Floor()).Goblin.Map;
        var random = new RandomStream(1, "walls");
        var position = new WorldPoint(9, 9);
        for (var i = 0; i < 20_000; i++)
        {
            var angle = random.NextDouble() * Math.Tau;
            var metres = random.NextDouble() * 1.5;
            for (var j = 0; j < 5; j++)
            {
                var next = map.Move(position, Math.Cos(angle) * metres, Math.Sin(angle) * metres);
                Assert.InRange(position.DistanceTo(next), 0, metres + 1e-9);
                Assert.True(map.Fits(next));
                position = next;
            }
        }
    }

    [Fact]
    public void ALongSprint_EndsInAWalk_UntilStaminaIsBackAt30()
    {
        var (_, goblin) = Samples.Start(Samples.Floor(), carried: ["099", "099", "099"]);
        Assert.True(goblin.WalkTo(new WorldPoint(2, 10)));
        var sprint = new GoblinInput(1, 0, Stance.SPRINT);

        goblin.Run(7.9, sprint);
        Assert.Equal(Stance.SPRINT, goblin.Stance);
        goblin.Run(0.3, sprint);
        Assert.Equal(Stance.WALK, goblin.Stance);
        Assert.True(goblin.Stamina.WornOut);

        // One second of pause, then 10 a second at rest.
        goblin.Run(3.5);
        Assert.True(goblin.Stamina.WornOut);
        goblin.Run(0.5);
        Assert.False(goblin.Stamina.WornOut);
    }

    [Fact]
    public void Vents_KeepAGoblinLow_AndKeepTheHobgoblinOut()
    {
        var (_, sneak) = Samples.Start(Samples.Floor());
        Assert.True(sneak.WalkTo(new WorldPoint(19, 3)));
        var start = sneak.Position.X;
        sneak.Run(5, new GoblinInput(1, 0, Stance.SPRINT));

        // A nimble Sneak crawls at 105% of 1.8 m/s, apart from the last step out of the room.
        Assert.InRange(sneak.Position.X - start, 9.4, 11);
        Assert.Equal(Stance.CROUCH, sneak.Stance);
        Assert.Equal(100, sneak.Stamina.Value, 0);
        Assert.Equal(0.4, sneak.Presence.Visibility);
        sneak.Run(1);
        Assert.Equal(0.4, sneak.Presence.Visibility);

        var (_, hobgoblin) = Samples.Start(Samples.Floor(), GoblinVariantId.HOBGOBLIN);
        Assert.False(hobgoblin.WalkTo(new WorldPoint(25, 3)));
        Assert.Equal(20 - 1.6, hobgoblin.Position.X, 6);

        (_, hobgoblin) = Samples.Start(Samples.Floor(tunnel: PassageKind.CULVERT), GoblinVariantId.HOBGOBLIN);
        Assert.True(hobgoblin.WalkTo(new WorldPoint(18, 4)));
        Assert.True(hobgoblin.WalkTo(new WorldPoint(40, 4)));
        Assert.Equal(Stance.WALK, hobgoblin.Stance);
    }

    [Theory]
    [InlineData(HiddenPassageKind.CANAL, 1.575, Stance.WALK)]
    [InlineData(HiddenPassageKind.RAFTERS, 1.89, Stance.CROUCH)]
    public void CanalsAndRafters_AreOpen_ButSlow(HiddenPassageKind kind, double metresPerSecond, Stance stance)
    {
        var (_, goblin) = Samples.Start(Samples.Floor(kind));
        Assert.True(goblin.PassageOpen);
        Assert.True(goblin.WalkTo(new WorldPoint(18, 18)));
        Assert.True(goblin.PassageSpotted);
        Assert.Empty(goblin.WaysToOpen());
        Assert.True(goblin.WalkTo(new WorldPoint(22, 18)));

        var start = goblin.Position.X;
        goblin.Run(2, Right);

        Assert.Equal(2 * metresPerSecond, goblin.Position.X - start, 6);
        Assert.Equal(stance, goblin.Stance);
    }

    [Fact]
    public void AHiddenPassage_IsSpottedWithin4Metres_ButNotThroughRock()
    {
        var floor = Samples.Floor(HiddenPassageKind.CRACKED_WALL);
        var (_, goblin) = Samples.Start(floor);
        Assert.False(goblin.PassageSpotted);

        // The nearest tile of the mouth is (10, 8), with its middle at (21, 17).
        Assert.True(goblin.WalkTo(new WorldPoint(16, 17)));
        Assert.False(goblin.PassageSpotted);
        goblin.Run(0.6, Right);
        Assert.True(goblin.PassageSpotted);

        // In the corridor, the mouth is 5 m away through rock at (21, 12) and nearer than that nowhere.
        (_, goblin) = Samples.Start(Samples.Floor(HiddenPassageKind.CRACKED_WALL));
        Assert.True(goblin.WalkTo(new WorldPoint(17, 10)));
        Assert.True(goblin.WalkTo(new WorldPoint(22, 11)));
        Assert.False(goblin.PassageSpotted);
    }

    [Theory]
    [InlineData(HiddenPassageKind.CRACKED_WALL, GoblinVariantId.SNEAK, null, OpeningMethod.SMASH, 4.0, 20.0)]
    [InlineData(HiddenPassageKind.BOLTED_SHORTCUT, GoblinVariantId.SNEAK, "099", OpeningMethod.PRY_BAR, 6.0, 5.0)]
    [InlineData(HiddenPassageKind.BOLTED_SHORTCUT, GoblinVariantId.SNEAK, "081", OpeningMethod.ACID, 2.0, 0.0)]
    [InlineData(HiddenPassageKind.BOLTED_SHORTCUT, GoblinVariantId.PRY_RAT, null, OpeningMethod.BARE_HANDS, 3.0, 5.0)]
    public void Opening_TakesTimeAndNoise_AndLasts(
        HiddenPassageKind kind, GoblinVariantId variant, string? tool, OpeningMethod method, double seconds, double noiseM)
    {
        var floor = Samples.Floor(kind);
        var (campaign, goblin) = Samples.Start(floor, variant, tool is null ? [] : [tool]);
        Assert.False(goblin.Open(method));
        Assert.True(goblin.WalkTo(new WorldPoint(18.6, 17)));
        Assert.Equal([method], goblin.WaysToOpen());
        Assert.False(goblin.WalkTo(new WorldPoint(22, 17)));

        // Moving cancels it.
        Assert.True(goblin.Open(method));
        goblin.Run(seconds / 2);
        Assert.Equal(noiseM, goblin.Presence.NoiseRadiusM);
        Assert.Equal(0.5, goblin.TaskProgress, 6);
        goblin.Run(0.1, new GoblinInput(-1, 0, Stance.CROUCH));
        Assert.Null(goblin.Task);

        Assert.True(goblin.Open(method));
        goblin.Run(seconds - 0.1);
        Assert.False(goblin.PassageOpen);
        goblin.Run(0.1);
        Assert.True(goblin.PassageOpen);
        Assert.Equal(0, goblin.Presence.NoiseRadiusM);
        Assert.Equal(tool == "099" ? 1 : 0, campaign.Run!.Sack.Items.Count);
        Assert.True(goblin.WalkTo(new WorldPoint(30, 18)));

        // It is still open after loading a save, and closed on the next floor.
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        Assert.True(new GoblinOnFloor(loaded, floor, Samples.Catalog, Samples.Balance).PassageOpen);
        loaded.Leave(FloorExit.DOWN, new TaxStatus());
        Assert.False(loaded.Run!.PassageOpen);
    }

    [Fact]
    public void ABoltedShortcut_NeedsATool()
    {
        var (_, goblin) = Samples.Start(Samples.Floor(HiddenPassageKind.BOLTED_SHORTCUT));
        Assert.True(goblin.WalkTo(new WorldPoint(18.6, 17)));
        Assert.True(goblin.PassageSpotted);
        Assert.Empty(goblin.WaysToOpen());
    }

    [Fact]
    public void PickingUp_TakesASecond_AndMovingCancelsIt()
    {
        var near = new PlacedLoot(new ItemInstance("near", "001"), 0, new GridPoint(5, 4), Bonus: false);
        var big = new PlacedLoot(new ItemInstance("big", "001"), 0, new GridPoint(4, 5), Bonus: false);
        var far = new PlacedLoot(new ItemInstance("far", "001"), 0, new GridPoint(8, 4), Bonus: false);
        var (campaign, goblin) = Samples.Start(Samples.Floor(loot: [near, big, far]));
        var run = campaign.Run!;
        var corner = new GridPoint(0, 0);
        Assert.Equal(["near", "big"], goblin.LootInReach.Select(loot => loot.Item.InstanceId));
        Assert.False(goblin.PickUp("far", SackArea.MAIN, corner, 0));

        Assert.True(goblin.PickUp("near", SackArea.MAIN, corner, 0));
        goblin.Run(0.9);
        Assert.Empty(run.Sack.Items);
        goblin.Run(0.1, new GoblinInput(0, 1, Stance.CROUCH));
        goblin.Run(2);
        Assert.Empty(run.Sack.Items);

        Assert.True(goblin.PickUp("near", SackArea.MAIN, corner, 0));
        goblin.Run(1);
        Assert.Equal(SackResult.OK, goblin.LastPickUp);
        Assert.Contains("near", run.Taken);

        // Something is in the way, so it stays on the floor.
        Assert.True(goblin.PickUp("big", SackArea.MAIN, corner, 0));
        goblin.Run(1);
        Assert.Equal(SackResult.OVERLAP, goblin.LastPickUp);
        Assert.Equal(["big"], goblin.LootInReach.Select(loot => loot.Item.InstanceId));

        run.Drop("near", new GridPoint(4, 4));
        Assert.Equal(["big", "near"], goblin.LootInReach.Select(loot => loot.Item.InstanceId));
    }

    [Theory]
    [InlineData("034", 5, 4.5)] // the Fluted Breastplate, next to the body
    [InlineData("034", 7, 1)] // too far from it
    [InlineData("035", 5, 1)] // a mask that comes off in 1 s
    [InlineData("001", 5, 1)] // a sword
    public void ArmourNextToABody_TakesItsOwnTimeToGrab(string item, int x, double seconds)
    {
        var (campaign, goblin) = StartByABody(item, x);
        Assert.Equal(seconds, goblin.SecondsToTake(goblin.LootInReach.Single()));

        Assert.True(goblin.PickUp("loot", SackArea.MAIN, new GridPoint(0, 0), 0));
        goblin.Run(seconds - 0.1);
        Assert.Empty(campaign.Run!.Sack.Items);
        goblin.Run(0.1);
        Assert.Single(campaign.Run.Sack.Items);

        // Once taken off the body, it is as quick as anything else.
        campaign.Run.Drop("loot", new GridPoint(5, 5));
        Assert.Equal(1, goblin.SecondsToTake(goblin.LootInReach.Single()));
    }

    [Theory]
    [InlineData("034", 2.25)]
    [InlineData("027", 1)] // 1.5 s, and never quicker than a normal pick-up
    public void AHookKnife_HalvesThatTime(string item, double seconds)
    {
        var (_, goblin) = StartByABody(item, 5, carried: "101");
        Assert.Equal(seconds, goblin.SecondsToTake(goblin.LootInReach.Single()));
    }

    [Fact]
    public void Coins_CanBeAddedToAStackInTheSack()
    {
        var coins = new PlacedLoot(new ItemInstance("b", "041") { StackUnits = 120 }, 0, new GridPoint(5, 4), Bonus: false);
        var (campaign, goblin) = Samples.Start(Samples.Floor(loot: [coins]));
        campaign.Run!.Take(new ItemInstance("a", "041") { StackUnits = 100 }, SackArea.MAIN, new GridPoint(0, 0), 0);

        Assert.True(goblin.PickUpOnto("b", "a"));
        goblin.Run(1);

        Assert.Equal(150, Assert.Single(campaign.Run.Sack.Items).Instance.StackUnits);
        Assert.Equal(70, Assert.Single(goblin.LootInReach).Item.StackUnits);
    }

    [Fact]
    public void TheDumbwaiter_Rings_ComesAfter8Seconds_AndWaits()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor());
        Assert.Null(goblin.CallDumbwaiter());
        Assert.True(goblin.WalkTo(new WorldPoint(5, 9)));

        var bell = goblin.CallDumbwaiter();
        Assert.Equal(new FloorNoise(new WorldPoint(3, 9), 20), bell);
        Assert.Null(goblin.CallDumbwaiter());
        Assert.True(goblin.WalkTo(new WorldPoint(15, 9)));
        goblin.Run(10);
        Assert.True(goblin.DumbwaiterHere);
        Assert.False(goblin.CanLeave(FloorExit.HOME));
        Assert.Throws<InvalidOperationException>(() => goblin.Leave(FloorExit.HOME, new TaxStatus()));

        Assert.True(goblin.WalkTo(new WorldPoint(5, 9)));
        Assert.Equal(RunEnd.WENT_HOME, goblin.Leave(FloorExit.HOME, new TaxStatus())!.End);
        Assert.Null(campaign.Run);
    }

    [Fact]
    public void TheDumbwaiter_IsNotThereEarly()
    {
        var (_, goblin) = Samples.Start(Samples.Floor());
        Assert.True(goblin.WalkTo(new WorldPoint(5, 9)));
        goblin.CallDumbwaiter();
        goblin.Run(7.9);
        Assert.False(goblin.CanLeave(FloorExit.HOME));
        goblin.Run(0.1);
        Assert.True(goblin.CanLeave(FloorExit.HOME));
    }

    [Fact]
    public void Stairs_WorkAtOnce()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor());
        Assert.False(goblin.CanLeave(FloorExit.DOWN));
        Assert.True(goblin.WalkTo(new WorldPoint(75, 9)));
        Assert.True(goblin.CanLeave(FloorExit.DOWN));
        Assert.Null(goblin.Leave(FloorExit.DOWN, new TaxStatus()));
        Assert.Equal(2, campaign.Run!.Floor);
    }

    [Fact]
    public void AnOverloadedSack_IsCheckedEvery15Metres_AndTearsLoudly()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: ["099", "099", "099", "099"]);
        Assert.Equal(LoadTier.HEAVY, goblin.Load.Tier);
        FloorNoise?[] Pace(double seconds) =>
        [
            .. Enumerable.Range(0, (int)(seconds * 10))
                .Select(i => goblin.Step(Samples.Tick, new GoblinInput(i / 20 % 2 == 0 ? 1 : -1, 0, Stance.WALK))),
        ];

        // Heavy is safe, however far it goes.
        Assert.All(Pace(100), Assert.Null);
        Assert.Equal(0, campaign.ToState().Run!.TearChecks);

        campaign.Run!.Take(new ItemInstance("bar", "099"), SackArea.MAIN, new GridPoint(4, 0), 0);
        campaign.Run.Take(new ItemInstance("gauntlets", "031"), SackArea.MAIN, new GridPoint(0, 3), 0);
        Assert.Equal(LoadTier.SEAM_STRAIN, goblin.Load.Tier);

        // Standing still is safe too.
        goblin.Run(60);
        Assert.Equal(0, campaign.ToState().Run!.TearChecks);

        // Every item here touches the edge, so the first tear spills one at the goblin's feet.
        FloorNoise? crash = null;
        for (var i = 0; crash is null && i < 6000; i++)
        {
            crash = goblin.Step(Samples.Tick, new GoblinInput(i / 20 % 2 == 0 ? 1 : -1, 0, Stance.WALK));
        }

        Assert.Equal(new FloorNoise(goblin.Position, 15), crash);
        Assert.Equal(0.8, campaign.Run.SackDurability, 9);
        Assert.InRange(goblin.LastTear!.Spilled.Count, 1, 2);
        Assert.Equal(6 - goblin.LastTear.Spilled.Count, campaign.Run.Sack.Items.Count);
        var spilled = goblin.LastTear.Spilled[0].InstanceId;
        Assert.Equal(goblin.Position.Tile, goblin.LootInReach.Single(loot => loot.Item.InstanceId == spilled).Tile);

        // It fits back into the space it left.
        var place = (from x in Enumerable.Range(0, 5) from y in Enumerable.Range(0, 4) from turn in new[] { 0, 90 }
                     select (new GridPoint(x, y), turn)).ToArray();
        Assert.Contains(place, spot =>
        {
            Assert.True(goblin.PickUp(spilled, SackArea.MAIN, spot.Item1, spot.turn));
            goblin.Run(1);
            return goblin.LastPickUp == SackResult.OK;
        });
    }

    [Fact]
    public void MendingTheSack_TakesFiveStillSeconds_AndTheKit()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: ["100"]);
        Assert.False(goblin.MendSack());

        // The first tear also spills the only kit.
        while (campaign.Run!.SackDurability == campaign.Run.Perks.NewSack)
        {
            campaign.Run.CheckSeam(new SeamTearRules(Samples.Balance), 1.6, new GridPoint(0, 0));
        }

        Assert.False(goblin.MendSack());
        campaign.Run.Take(new ItemInstance("kit", "100"), SackArea.MAIN, new GridPoint(2, 2), 0);
        Assert.True(goblin.MendSack());
        Assert.Equal(GoblinTask.MEND_SACK, goblin.Task);
        goblin.Run(3);
        goblin.Run(0.1, Right);
        goblin.Run(3);
        Assert.Equal(0.8, campaign.Run.SackDurability, 9);

        Assert.True(goblin.MendSack());
        goblin.Run(4.9);
        Assert.Equal(0.8, campaign.Run.SackDurability, 9);
        goblin.Run(0.1);
        Assert.Equal(campaign.Run.Perks.NewSack, campaign.Run.SackDurability);
        Assert.DoesNotContain(campaign.Run.Sack.Items, item => item.Def.Id == "100");
        Assert.False(goblin.MendSack());
    }

    [Fact]
    public void ChewingMoss_TakesOneStillSecond_AndCuresPoison()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: ["091", "077"]);
        Assert.False(goblin.Consume("c0"));
        campaign.Run!.Poison(10);
        Assert.False(goblin.Consume("c1"));
        Assert.False(goblin.Consume("nothing"));

        Assert.True(goblin.Consume("c0"));
        Assert.Equal(GoblinTask.CONSUME, goblin.Task);
        goblin.Run(0.9);
        goblin.Run(0.1, Right);
        goblin.Run(1);
        Assert.Equal(10, campaign.Run.PoisonSeconds);

        Assert.True(goblin.Consume("c0"));
        goblin.Run(1);
        Assert.Equal(0, campaign.Run.PoisonSeconds);
        Assert.Equal(["c1"], campaign.Run.Sack.Items.Select(item => item.Instance.InstanceId));
    }

    [Fact]
    public void MossDroppedWhileChewing_CuresNothing()
    {
        var (campaign, goblin) = Samples.Start(Samples.Floor(), carried: ["091"]);
        campaign.Run!.Poison(10);
        Assert.True(goblin.Consume("c0"));
        campaign.Run.Drop("c0", new GridPoint(4, 4));
        goblin.Run(1);
        Assert.Equal(10, campaign.Run.PoisonSeconds);
    }

    /// <summary>A body at (5, 4) and an item on row 5. The goblin stands at (5, 5) or next to it.</summary>
    /// <summary>A Hoarder, because the Sneak strips bodies faster than others.</summary>
    private static (Campaign Campaign, GoblinOnFloor Goblin) StartByABody(string item, int x, params string[] carried)
    {
        var floor = Samples.Floor();
        floor = floor with
        {
            Contents = new DungeonContents(
                [new PlacedLoot(new ItemInstance("loot", item), 0, new GridPoint(x, 5), Bonus: false)],
                [new FightMess(FightMessKind.BODY, 0, new GridPoint(5, 4))]),
        };
        var (campaign, goblin) = Samples.Start(floor, GoblinVariantId.HOARDER, carried);
        Assert.True(goblin.WalkTo(WorldPoint.MiddleOf(new GridPoint(6, 5))));
        return (campaign, goblin);
    }

    [Fact]
    public void TheWrongFloor_IsRefused()
    {
        var (campaign, _) = Samples.Start(Samples.Floor());
        var other = Samples.Generator.Generate(Samples.Catalog.ThemeOf(1)!, 1)[1];
        Assert.Throws<ArgumentException>(() => new GoblinOnFloor(campaign, other, Samples.Catalog, Samples.Balance));
        Assert.Throws<ArgumentException>(() => new GoblinOnFloor(
            new Campaign(Samples.Catalog, Samples.Balance), Samples.Floor(), Samples.Catalog, Samples.Balance));
    }
}
