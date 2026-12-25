using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

/// <summary>What the chosen way changes about a floor before anyone sets foot on it.</summary>
public sealed class WayTests
{
    private const int Runs = 60;

    private static readonly RunGenerator Generator = new(Catalog, ChangedTuning());
    private static readonly ValuationRules Valuation = new(ChangedTuning());

    [Fact]
    public void WithoutAChoice_FloorsAreTheUsualOnes_AndNeverDependOnTheOnesBelow()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var usual = Generator.Generate(Theme(4), seed);
            Way[] ways = [Way.Usual, new(SquadId.HOUND, MoodId.HAUL_DAY), new(SquadId.ROOKIES, MoodId.RAT_WARREN) { Prize = PrizeId.TREASURE }];

            Assert.Equal(Text(usual), Text(Generator.Generate(Theme(4), seed, ways: [Way.Usual, Way.Usual, Way.Usual])));
            var floors = Generator.Generate(Theme(4), seed, ways: ways);
            Assert.Equal(Text(usual.Take(1)), Text(floors.Take(1)));
            Assert.Equal(Text(floors.Take(2)), Text(Generator.Generate(Theme(4), seed, ways: ways[..2])));
            Assert.Equal([MoodId.CALM, MoodId.HAUL_DAY, MoodId.RAT_WARREN], floors.Select(floor => floor.Dungeon.Mood));
        }

        Assert.Empty(Generator.Generate(Theme(4), 1, ways: []));
        Assert.Throws<ArgumentOutOfRangeException>(() => Generator.Generate(Theme(4), 1, ways: [.. Enumerable.Repeat(Way.Usual, 4)]));

        static string Text(IEnumerable<RunFloor> floors) => string.Join('\n', floors.Select(floor =>
            $"{Describe(floor.Dungeon)} {string.Join(' ', floor.Contents.Loot)} {string.Join(' ', floor.Population.Denizens)}"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ARatWarren_HasFourDens_WithHalfOfTheGold(int theme)
    {
        foreach (var floor in Floors(theme, MoodId.RAT_WARREN))
        {
            Assert.Equal(4, floor.Dungeon.Dens.Count);
            Assert.Equal(
                Def(theme).LootBudgetGP * 0.5, floor.Dungeon.Dens.Sum(den => den.LootBudgetGP), Def(theme).LootBudgetGP * 0.01);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void OnAHaulDay_TheCampHoldsAboutHalf_AndNoGoldIsLost(int theme)
    {
        var share = Floors(theme, MoodId.HAUL_DAY).Average(floor =>
        {
            var camp = floor.Dungeon.Rooms.Single(room => room.Archetype == RoomArchetypeId.CAMP_ALCOVE);
            var all = Value(floor.Contents.Loot);
            Assert.InRange(all, Def(theme).LootBudgetGP * 0.8, Def(theme).LootBudgetGP * 2);
            return Value(floor.Contents.Loot.Where(loot => loot.RoomIndex == camp.Index)) / all;
        });

        Assert.InRange(share, 0.4, 0.65);
    }

    [Fact]
    public void AFullHouse_HasMonstersInMoreRooms_ButNotAtTheStairs()
    {
        var full = Floors(3, MoodId.FULL_HOUSE).ToArray();
        Assert.True(Rooms(full) > Rooms(Floors(3, MoodId.CALM)) + 1.5);
        foreach (var floor in full)
        {
            var dungeon = floor.Dungeon;
            var core = floor.Population.Denizens.Where(denizen => Catalog.Denizens[denizen.Id].Role == DenizenRole.CORE_FACTION)
                .Select(denizen => denizen.RoomIndex).Distinct().ToArray();
            Assert.InRange(core.Length, 1, 5);
            Assert.DoesNotContain(0, core);
            Assert.DoesNotContain(core, index => index == dungeon.Rooms.Count - 1 && floor.Population.WayDown is not null);
        }

        static double Rooms(IEnumerable<RunFloor> floors) => floors.Average(
            floor => floor.Population.Denizens.Select(denizen => denizen.RoomIndex).Distinct().Count());
    }

    [Fact]
    public void Moods_LightRooms_FloodCorridors_AndBreakTheDumbwaiter()
    {
        foreach (var mood in Enum.GetValues<MoodId>())
        {
            var floor = Generator.Generate(Theme(4), 3, ways: [new Way(SquadId.USUAL_FOUR, mood)])[0];
            var dungeon = floor.Dungeon;
            var corridors = OutsideRooms(dungeon, dungeon.Corridors);
            var rooms = dungeon.Rooms.Concat(dungeon.Branches).SelectMany(room => room.Floor).ToArray();

            Assert.Equal(mood, dungeon.Mood);
            Assert.Equal(mood != MoodId.NO_WAY_HOME, floor.HasWayHome);
            Assert.All(rooms, tile => Assert.Equal(mood == MoodId.BRIGHT_LIGHTS, dungeon.IsLit(tile)));
            Assert.All(corridors.Concat(dungeon.Dens.SelectMany(den => den.Floor)), tile => Assert.False(dungeon.IsLit(tile)));
            if (mood == MoodId.FLOODED)
            {
                Assert.NotEmpty(dungeon.Flooded);
                Assert.Empty(dungeon.Flooded.Intersect(rooms));
                Assert.Empty(corridors.Except(dungeon.Flooded).Except(dungeon.Dens.SelectMany(den => den.Floor)));
            }
            else
            {
                Assert.Empty(dungeon.Flooded);
            }
        }
    }

    [Theory]
    [InlineData(MoodId.CALM, 1.5)]
    [InlineData(MoodId.ECHO, 2)]
    public void ARichFloor_HasMoreGold(MoodId mood, double times)
    {
        var way = new Way(SquadId.VETERANS, mood) { Prize = PrizeId.RICH_FLOOR };
        for (var seed = 0; seed < Runs; seed++)
        {
            var dungeon = Generator.Generate(Theme(7), seed, ways: [way])[0].Dungeon;
            Assert.InRange(
                dungeon.AllRooms.Sum(room => room.LootBudgetGP), Theme(7).LootBudgetGP * times * 0.98, Theme(7).LootBudgetGP * times * 1.02);
        }
    }

    [Theory]
    [InlineData(MoodId.CALM, 1)]
    [InlineData(MoodId.ECHO, 2)]
    public void Treasures_LieInChests_OnTopOfEverythingElse(MoodId mood, int count)
    {
        var seen = new HashSet<string>();
        for (var seed = 0; seed < Runs; seed++)
        {
            var way = new Way(SquadId.VETERANS, mood);
            foreach (var theme in Catalog.Floors.Values)
            {
                var plain = Generator.Generate(theme, seed, ways: [way])[0];
                var floor = Generator.Generate(theme, seed, ways: [way with { Prize = PrizeId.TREASURE }])[0];
                var chests = floor.Contents.Loot.Where(loot => floor.Contents.Chests.Contains(loot.Item.InstanceId)).ToArray();

                Assert.Empty(plain.Contents.Chests);
                Assert.Equal(count, chests.Length);
                Assert.Equal(plain.Contents.Loot, floor.Contents.Loot.Except(chests));
                Assert.Equal(chests.Length, chests.Select(chest => chest.Item.DefId).Distinct().Count());
                Assert.Single(chests.Select(chest => chest.RoomIndex).Distinct());
                Assert.All(chests, chest =>
                {
                    Assert.True(chest.Bonus);
                    Assert.Contains(chest.Item.DefId, TreasureIds.ForChests);
                    Assert.Contains(chest.RoomIndex, floor.Dungeon.Branches.Select(room => room.Index));
                    Assert.DoesNotContain(chest.Tile, plain.Contents.Loot.Select(loot => loot.Tile).Concat(floor.Population.Tiles));
                    seen.Add(chest.Item.DefId);
                });
            }
        }

        Assert.Equal(TreasureIds.ForChests.Order(), seen.Order());
    }

    [Theory]
    [InlineData("mood.ratWarren.dens", 5)]
    [InlineData("mood.ratWarren.lootShare", 1)]
    [InlineData("mood.haulDay.campShare", 1.1)]
    public void ImpossibleMoods_AreRefused(string key, double value) =>
        Assert.ThrowsAny<Exception>(() => WithTuning((key, value)));

    private static FloorDef Def(int theme) => Catalog.Floors.Values.Single(def => def.Index == theme);

    /// <summary>Many first floors of a theme, all in this mood.</summary>
    private static IEnumerable<RunFloor> Floors(int theme, MoodId mood) => Enumerable.Range(0, Runs)
        .Select(seed => Generator.Generate(Def(theme), seed, ways: [new Way(SquadId.USUAL_FOUR, mood)])[0]);

    private static double Value(IEnumerable<PlacedLoot> loot) =>
        loot.Sum(placed => (double)Valuation.GrossGP(new LootItem(Catalog.Items[placed.Item.DefId], placed.Item)));
}
