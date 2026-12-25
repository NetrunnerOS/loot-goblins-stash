using LGS.Core.Model;
using LGS.Core.Rules;
using static LGS.ProcGen.Tests.DungeonSamples;

namespace LGS.ProcGen.Tests;

public sealed class LootTests
{
    private const int Runs = 300;
    private const string Coins = "041";
    private const string DogTags = "043";

    private static readonly RunGenerator Generator = new(Catalog, ChangedTuning());
    private static readonly ValuationRules Valuation = new(ChangedTuning());
    private static readonly LoadRules Load = new(ChangedTuning());

    // The first 300 runs of each theme, generated once and shared by the tests below.
    private static readonly Dictionary<int, RunFloor[][]> ByTheme = Catalog.Floors.Values.ToDictionary(
        theme => theme.Index,
        theme => Enumerable.Range(0, Runs).Select(seed => Generator.Generate(theme, seed).ToArray()).ToArray());

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Loot_FillsEachRoomsBudget_WithoutGoingOver(int theme)
    {
        foreach (var floor in Floors(theme))
        {
            foreach (var room in floor.Dungeon.AllRooms)
            {
                var value = Loot(floor, room).Sum(Value);
                Assert.InRange(value, Math.Max(0, room.LootBudgetGP - 6), room.LootBudgetGP);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void LootAndMess_LieOnTheirOwnTiles_AwayFromDoorways(int theme)
    {
        foreach (var floor in Floors(theme))
        {
            AssertPlacedWell(floor);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EachKindOfRoom_HasItsOwnLoot(int theme)
    {
        foreach (var floor in Floors(theme))
        {
            foreach (var room in floor.Dungeon.AllRooms)
            {
                foreach (var loot in Loot(floor, room).Where(loot => loot.Item.DefId != Coins))
                {
                    var item = Catalog.Items[loot.Item.DefId];
                    Assert.True(
                        room.Archetype switch
                        {
                            RoomArchetypeId.SKIRMISH =>
                                item.Category is ItemCategory.A or ItemCategory.B || item.Id == DogTags,
                            RoomArchetypeId.CAMP_ALCOVE => item.Category is ItemCategory.E or ItemCategory.F,
                            RoomArchetypeId.HIGH_SECURITY_VAULT =>
                                item.Category is not (ItemCategory.E or ItemCategory.F),
                            null => item.Footprint.Cells <= 2,
                            _ => true,
                        },
                        $"Item {item.Id} is in room {room.Archetype}.");
                }
            }
        }
    }

    [Fact]
    public void Vaults_HoldTheDearestLoot_AndFightsTheMostWornLoot()
    {
        for (var theme = 1; theme <= FloorDef.ThemeCount; theme++)
        {
            var vault = Items(theme, RoomArchetypeId.HIGH_SECURITY_VAULT);
            var fight = Items(theme, RoomArchetypeId.SKIRMISH);

            Assert.True(vault.Average(Value) > 2 * fight.Average(Value));
            Assert.DoesNotContain(vault, loot => loot.Item.Condition == ConditionTier.SHATTERED);
            Assert.Contains(vault, loot => loot.Item.Condition == ConditionTier.MASTERWORK);
            Assert.DoesNotContain(fight, loot => loot.Item.Condition == ConditionTier.MASTERWORK);
            Assert.InRange(
                fight.Count(loot => loot.Item.Condition < ConditionTier.INTACT) / (double)fight.Length, 0.7, 0.9);
        }

        static PlacedLoot[] Items(int theme, RoomArchetypeId archetype) =>
        [
            .. Floors(theme).SelectMany(floor => floor.Dungeon.AllRooms
                .Where(room => room.Archetype == archetype)
                .SelectMany(room => Loot(floor, room)))
                .Where(loot => loot.Item.DefId != Coins),
        ];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void AboutHalfOfTheGold_SuitsTheTheme(int theme)
    {
        var favoured = Catalog.Floors.Values.Single(floor => floor.Index == theme).FavouredItems;
        var loot = Floors(theme).SelectMany(floor => floor.Contents.Loot).Where(loot => !loot.Bonus).ToArray();

        var share = loot.Where(placed => favoured.Contains(placed.Item.DefId)).Sum(Value) / loot.Sum(Value);

        Assert.InRange(share, 0.4, 0.6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ARun_RarelyRepeatsAnItem_AndNeverAnInstance(int theme)
    {
        foreach (var run in ByTheme[theme])
        {
            var loot = run.SelectMany(floor => floor.Contents.Loot).ToArray();
            Assert.Equal(loot.Length, loot.Select(placed => placed.Item.InstanceId).Distinct().Count());

            var copies = loot.Where(placed => !placed.Bonus && placed.Item.DefId != Coins)
                .GroupBy(placed => placed.Item.DefId)
                .Select(group => group.Count());
            Assert.InRange(copies.Max(), 1, 3);
        }
    }

    [Fact]
    public void EveryFightRoom_HasABody_AndDeeperFloorsAreMessier()
    {
        var averages = new List<double>();
        for (var theme = 1; theme <= FloorDef.ThemeCount; theme++)
        {
            var counts = new List<int>();
            foreach (var floor in Floors(theme))
            {
                var bonusRoom = floor.Dungeon.HiddenPassage?.SecretRoom?.Room.Index;
                foreach (var room in floor.Dungeon.AllRooms)
                {
                    var mess = floor.Contents.Mess.Where(mess => mess.RoomIndex == room.Index).ToArray();
                    if (room.Archetype != RoomArchetypeId.SKIRMISH)
                    {
                        Assert.Empty(mess);
                        continue;
                    }

                    Assert.Contains(mess, sign => sign.Kind == FightMessKind.BODY);
                    counts.Add(mess.Length);
                }

                Assert.All(floor.Contents.Mess, mess => Assert.True(
                    mess.RoomIndex == bonusRoom || mess.RoomIndex < floor.Dungeon.AllRooms.Count()));
            }

            averages.Add(counts.Average());
        }

        Assert.Equal(averages.Order(), averages);
        Assert.True(averages[^1] > averages[0] + 2);
    }

    [Fact]
    public void SecretRooms_HoldTheirBoon_OnTopOfTheBudget()
    {
        var generator = new RunGenerator(
            Catalog, ChangedTuning(("procgen.hidden.chance", 1), ("procgen.secretRoom.chance", 1)));
        var seen = new HashSet<SecretBoon>();
        foreach (var theme in Catalog.Floors.Values)
        {
            foreach (var floor in Enumerable.Range(0, 30).SelectMany(seed => generator.Generate(theme, seed)))
            {
                AssertPlacedWell(floor);
                var bonus = floor.Contents.Loot.Where(loot => loot.Bonus).ToArray();
                Assert.InRange(
                    floor.Contents.Loot.Except(bonus).Sum(Value), 0, floor.Dungeon.AllRooms.Sum(room => room.LootBudgetGP));
                if (floor.Dungeon.HiddenPassage?.SecretRoom is not { } secret)
                {
                    Assert.Empty(bonus);
                    continue;
                }

                seen.Add(secret.Boon);
                Assert.All(bonus, loot => Assert.Equal(secret.Room.Index, loot.RoomIndex));
                var body = floor.Contents.Mess.Count(mess => mess.RoomIndex == secret.Room.Index);
                switch (secret.Boon)
                {
                    case SecretBoon.GOLD_HOARD:
                        Assert.All(bonus, loot => Assert.Equal(Coins, loot.Item.DefId));
                        Assert.Equal(theme.LootBudgetGP / 2.0, bonus.Sum(Value), tolerance: 1);
                        break;
                    case SecretBoon.RARE_ITEM:
                        Assert.Equal(ItemTier.T4, Catalog.Items[Assert.Single(bonus).Item.DefId].Tier);
                        break;
                    default:
                        Assert.Equal(1, body);
                        Assert.Equal(
                            [ItemCategory.A, ItemCategory.B, ItemCategory.C],
                            bonus.Select(loot => Catalog.Items[loot.Item.DefId].Category));
                        break;
                }
            }
        }

        Assert.Equal(Enum.GetValues<SecretBoon>(), seen.Order());
    }

    [Theory]
    [InlineData(49, 1)]
    [InlineData(50, 1.15)]
    [InlineData(80, 1.3)]
    public void Heat_AddsGoldToTheVaultAlone(double heat, double multiplier)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var calm = Generator.Generate(DungeonSamples.Theme(3), seed);
            var hot = Generator.Generate(DungeonSamples.Theme(3), seed, heat);

            foreach (var (before, after) in calm.Zip(hot))
            {
                Assert.Equal(
                    before.Dungeon.AllRooms.Select(room => room.Archetype == RoomArchetypeId.HIGH_SECURITY_VAULT
                        ? (int)Math.Round(room.LootBudgetGP * multiplier)
                        : room.LootBudgetGP),
                    after.Dungeon.AllRooms.Select(room => room.LootBudgetGP));
            }

            var valueInVault = (RunFloor floor) => floor.Dungeon.Rooms[^1].LootBudgetGP;
            Assert.Equal(multiplier > 1, valueInVault(hot[^1]) > valueInVault(calm[^1]));
        }
    }

    [Fact]
    public void SameSeed_GivesTheSameContents()
    {
        var theme = Catalog.Floors.Values.First();

        Assert.Equal(Text(Generator.Generate(theme, 7)), Text(Generator.Generate(theme, 7)));
        Assert.NotEqual(Text(Generator.Generate(theme, 7)), Text(Generator.Generate(theme, 8)));

        static string Text(IReadOnlyList<RunFloor> run) => string.Join(
            '\n', run.SelectMany(floor => floor.Contents.Loot.Select(loot => loot.ToString())
                .Concat(floor.Contents.Mess.Select(mess => mess.ToString()))));
    }

    /// <summary>
    /// A goblin that fills the sack with the best loot of a whole run is often slowed down. If this
    /// fails after a change to loot or items, look at the safe loads again.
    /// </summary>
    [Theory]
    [InlineData(GoblinVariantId.SNEAK)]
    [InlineData(GoblinVariantId.HOARDER)]
    [InlineData(GoblinVariantId.ALCHEMIST)]
    [InlineData(GoblinVariantId.PRY_RAT)]
    [InlineData(GoblinVariantId.HOBGOBLIN)]
    public void GreedySack_IsOftenHeavy_AndSometimesRisksATear(GoblinVariantId id)
    {
        var variant = Catalog.GoblinVariants[id];
        var tiers = ByTheme.Values.SelectMany(runs => runs)
            .Select(run => Load.Evaluate(GreedySackKg(variant.SackGrid, run), variant.SafeLoadKg).Tier)
            .ToArray();

        Assert.InRange(tiers.Count(tier => tier >= LoadTier.HEAVY) / (double)tiers.Length, 0.40, 0.85);
        Assert.InRange(tiers.Count(tier => tier >= LoadTier.SEAM_STRAIN) / (double)tiers.Length, 0.15, 0.40);
    }

    private static double GreedySackKg(GridFootprint sack, RunFloor[] run)
    {
        var used = new HashSet<GridPoint>();
        return run.SelectMany(floor => floor.Contents.Loot)
            .Select(loot => (Item: Catalog.Items[loot.Item.DefId], Value: Value(loot)))
            .OrderByDescending(loot => loot.Value / loot.Item.Footprint.Cells)
            .Where(loot => TryPlace(loot.Item.Footprint)
                || (loot.Item.Rotatable
                    && TryPlace(new GridFootprint(loot.Item.Footprint.Height, loot.Item.Footprint.Width))))
            .Sum(loot => loot.Item.WeightKg);

        bool TryPlace(GridFootprint size)
        {
            for (var y = 0; y <= sack.Height - size.Height; y++)
            {
                for (var x = 0; x <= sack.Width - size.Width; x++)
                {
                    var cells = (
                        from dx in Enumerable.Range(x, size.Width)
                        from dy in Enumerable.Range(y, size.Height)
                        select new GridPoint(dx, dy)).ToArray();
                    if (!cells.Any(used.Contains))
                    {
                        used.UnionWith(cells);
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private static void AssertPlacedWell(RunFloor floor)
    {
        var (dungeon, population, contents) = floor;
        var placed = contents.Loot.Select(loot => (loot.RoomIndex, loot.Tile))
            .Concat(contents.Mess.Select(mess => (mess.RoomIndex, mess.Tile)))
            .Concat(population.Denizens.Select(denizen => (denizen.RoomIndex, denizen.Tile)))
            .Append((population.WayHome.RoomIndex, population.WayHome.Tile))
            .ToArray();
        if (population.WayDown is { } down)
        {
            placed = [.. placed, (down.RoomIndex, down.Tile)];
        }

        if (contents.Cogs is { } cogs)
        {
            placed = [.. placed, (dungeon.AllRooms.Single(room => room.Contains(cogs.Tile)).Index, cogs.Tile)];
        }

        Assert.Equal(placed.Length, placed.Select(thing => thing.Tile).Distinct().Count());

        DungeonRoom[] secret = dungeon.HiddenPassage?.SecretRoom is { } found ? [found.Room] : [];
        Passage[] hidden = dungeon.HiddenPassage is { } way ? [way.Route] : [];
        var rooms = dungeon.AllRooms.Concat(secret).ToDictionary(room => room.Index);
        var passages = dungeon.Corridors.Concat(dungeon.Tunnels).Concat(hidden)
            .SelectMany(passage => passage.Tiles)
            .ToHashSet();
        foreach (var (roomIndex, tile) in placed)
        {
            var room = rooms[roomIndex];
            Assert.Contains(tile, room.Floor);
            Assert.DoesNotContain(Beside(tile), next => !room.Contains(next) && passages.Contains(next));
        }
    }

    [Fact]
    public void LooseCogs_LieOnAQuarterOfFloors_AndOnHalfOfThoseWithClockwork()
    {
        for (var theme = 1; theme <= 4; theme++)
        {
            var piles = Floors(theme).Select(floor => floor.Contents.Cogs).OfType<CogPile>().ToArray();
            var share = theme == 2 ? 0.5 : 0.25;
            Assert.InRange(piles.Length / (Runs * 3.0), share - 0.06, share + 0.06);
            Assert.Equal([2, 3, 4], piles.Select(pile => pile.Cogs).Distinct().Order());

            // They are found all over the floor, dens included, and never look like an item.
            Assert.All(ByTheme[theme], run => Assert.Equal(
                run.Count(floor => floor.Contents.Cogs is not null),
                run.Select(floor => floor.Contents.Cogs?.Id).OfType<string>().Distinct().Count()));
            Assert.All(piles, pile => Assert.EndsWith(".cogs", pile.Id));
        }
    }

    private static IEnumerable<RunFloor> Floors(int theme) => ByTheme[theme].SelectMany(run => run);

    private static IEnumerable<PlacedLoot> Loot(RunFloor floor, DungeonRoom room) =>
        floor.Contents.Loot.Where(loot => loot.RoomIndex == room.Index);

    private static double Value(PlacedLoot loot) =>
        Valuation.GrossGP(new LootItem(Catalog.Items[loot.Item.DefId], loot.Item));
}
