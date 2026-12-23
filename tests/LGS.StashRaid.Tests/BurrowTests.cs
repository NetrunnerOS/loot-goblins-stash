using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.StashRaid.Tests;

public sealed class BurrowTests
{
    private static readonly WorldPoint Bend = new(20, 4);
    private static readonly WorldPoint VaultMouth = new(54, 4);
    private static readonly WorldPoint HoardMouth = new(84, 4);

    [Theory]
    [InlineData(GoblinVariantId.SNEAK)]
    [InlineData(GoblinVariantId.HOARDER)]
    [InlineData(GoblinVariantId.ALCHEMIST)]
    [InlineData(GoblinVariantId.PRY_RAT)]
    [InlineData(GoblinVariantId.HOBGOBLIN)]
    public void EveryGoblin_FitsInTheTunnels_AndReachesEveryRopeAndZone(GoblinVariantId goblin)
    {
        var raid = Samples.Raid(Samples.Due(), new RaidSetup(goblin));
        Assert.Equal(Burrow.Places[0], raid.AtRope);
        raid.Walk(Stance.WALK, new WorldPoint(20, 15));
        Assert.True(Burrow.IsIn(Burrow.MudChute, raid.Goblin.Position));

        raid = Samples.Raid(Samples.Due(), new RaidSetup(goblin));
        raid.Walk(Stance.SPRINT, Bend, Under(Burrow.Places[1]));
        Assert.Equal(Burrow.Places[1], raid.AtRope);
        raid.Walk(Stance.WALK, VaultMouth, new WorldPoint(54, 10));
        Assert.True(Burrow.IsIn(RaiderSquad.FalseVault, raid.Goblin.Position));

        raid = Samples.Raid(Samples.Due(), new RaidSetup(goblin));
        raid.Walk(Stance.SPRINT, Bend, Under(Burrow.Places[2]));
        Assert.Equal(Burrow.Places[2], raid.AtRope);
        raid.Walk(Stance.WALK, HoardMouth, new WorldPoint(84, 10));
        Assert.True(Burrow.IsIn(RaiderSquad.TrueHoard, raid.Goblin.Position));

        raid = Samples.Raid(Samples.Built(3), new RaidSetup(goblin));
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 5));
        Assert.Equal(Burrow.Places[3], raid.AtRope);
    }

    [Fact]
    public void TheSecondChuteTrap_ComesFirst_OnceItIsBuilt()
    {
        Assert.Equal([0, 1, 2], Burrow.PlacesAt(2).Select(place => place.Index));
        Assert.Equal([3, 0, 1, 2], Burrow.PlacesAt(3).Select(place => place.Index));
        Assert.All(Burrow.Places, place => Assert.True(Burrow.IsIn(place.Zone == RaidZone.MUD_CHUTE ? Burrow.MudChute : RaiderSquad.FalseVault, place.At)));

        // Until then there is no rope there.
        var raid = Samples.Raid(Samples.Built(2));
        raid.Walk(Stance.SPRINT, new WorldPoint(20, 5));
        Assert.Null(raid.AtRope);
    }

    [Fact]
    public void Raiders_StayOutOfTheTunnels_AndOutOfTheHoardUntilTheDoorIsBroken()
    {
        var raid = Samples.Raid(Samples.Due(), new RaidSetup(GoblinVariantId.SNEAK) { Bait = Samples.Swords(2) });
        var inHoard = 0;
        while (raid.Result is null)
        {
            raid.Step(Samples.Tick, GoblinInput.Wait);
            foreach (var hero in raid.Raiders.Heroes)
            {
                Assert.True(hero.Position.Y >= 8, $"{hero.Def.Id} is in a wall tunnel at {hero.Position}.");
                var isPastTheDoor = hero.Position.X > 68.5;
                Assert.True(!isPastTheDoor || raid.Raiders.DoorBroken);
                inHoard += Burrow.IsIn(RaiderSquad.TrueHoard, hero.Position) ? 1 : 0;
            }
        }

        Assert.True(inHoard > 0);
    }

    [Fact]
    public void Bait_LiesInTheFalseVault_WithinATrap()
    {
        var spots = Burrow.LayOut(Enumerable.Range(0, Burrow.BaitTiles.Count).Select(i => $"b{i}"));
        Assert.Equal(spots.Count, spots.Select(spot => spot.Tile).Distinct().Count());
        var radius = Samples.Balance.Value("raid.trap.radiusM");
        Assert.All(spots, spot =>
        {
            var middle = WorldPoint.MiddleOf(spot.Tile);
            Assert.True(Burrow.IsIn(RaiderSquad.FalseVault, middle));
            Assert.Contains(Burrow.Places.Skip(1), place => place.At.DistanceTo(middle) <= radius);
        });

        // More pieces than spots share them.
        Assert.Equal(Burrow.BaitTiles[0], Burrow.LayOut(Enumerable.Range(0, 25).Select(i => $"b{i}"))[24].Tile);
    }

    [Fact]
    public void TheHiddenDoor_IsWithinTheLastTrap_ForThreeRaiders()
    {
        var raid = Samples.Raid(Samples.Due());
        Assert.True(raid.WaitUntil(() => raid.Raiders.Activity == HeroState.BREAK_IN));
        Assert.True(raid.WaitUntil(() => raid.InTrap(Burrow.Places[2]).Count == 3, 15));
    }

    /// <summary>The biggest goblin only fits in the middle of the tunnel.</summary>
    private static WorldPoint Under(TrapPlace place) => new(WorldPoint.MiddleOf(place.Rope).X, Bend.Y);

    [Fact]
    public void ZonesAreNamedInTheOrderRaidersReachThem()
    {
        Assert.Equal([RaidZone.MUD_CHUTE, RaidZone.FALSE_VAULT, RaidZone.TRUE_HOARD], Burrow.Columns.Select(zone => zone.Zone));
        Assert.All(Burrow.Places, place =>
        {
            var (_, from, to) = Burrow.Columns.Single(zone => zone.Zone == place.Zone);
            Assert.InRange(place.At.Tile.X, from, to);
        });
    }
}
