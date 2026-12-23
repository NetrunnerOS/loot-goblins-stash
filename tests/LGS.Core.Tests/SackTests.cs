using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class SackTests
{
    private const string Coins = "041";
    private const string DogTags = "043";
    private const string Gauntlet = "071";

    private static readonly CatalogBundle Catalog =
        CatalogLoader.LoadFromDirectory(Path.Combine(RepoPaths.Root(), "data"));

    private static Sack SackOf(GoblinVariantId goblin) => new(Catalog.GoblinVariants[goblin], Catalog.Items);

    private static ItemInstance Item(string instanceId, string defId, int units = 1) =>
        new(instanceId, defId) { StackUnits = units };

    private static SackResult Put(Sack sack, string instanceId, string defId, int x, int y, int rotation = 0, int units = 1) =>
        sack.Place(Item(instanceId, defId, units), SackArea.MAIN, new GridPoint(x, y), rotation);

    private static SackItem Only(Sack sack, string instanceId) =>
        sack.Items.Single(item => item.Instance.InstanceId == instanceId);

    [Theory]
    [InlineData(GoblinVariantId.SNEAK, 5, 4)]
    [InlineData(GoblinVariantId.HOARDER, 7, 6)]
    [InlineData(GoblinVariantId.ALCHEMIST, 6, 4)]
    [InlineData(GoblinVariantId.PRY_RAT, 6, 4)]
    [InlineData(GoblinVariantId.HOBGOBLIN, 6, 6)]
    public void EachGoblin_HasItsOwnSackSize(GoblinVariantId goblin, int width, int height)
    {
        var sack = SackOf(goblin);

        Assert.Equal(SackResult.OK, Put(sack, "corner", "002", width - 1, height - 1));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, Put(sack, "right", "002", width, 0));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, Put(sack, "below", "002", 0, height));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, Put(sack, "left", "002", -1, 0));
    }

    [Fact]
    public void Place_RefusesOverlap_AndLeavesTheSackUnchanged()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Assert.Equal(SackResult.OK, Put(sack, "shield", "003", 1, 1)); // 2x2

        Assert.Equal(SackResult.OVERLAP, Put(sack, "dagger", "002", 2, 2));

        Assert.Equal("shield", Assert.Single(sack.Items).Instance.InstanceId);
        Assert.Equal(SackResult.OK, Put(sack, "dagger", "002", 3, 2));
    }

    [Fact]
    public void Turning_SwapsWidthAndHeight()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);

        // The mace is 1x3: upright it sticks out of the bottom row, on its side it fits.
        Assert.Equal(SackResult.OUT_OF_BOUNDS, Put(sack, "mace", "006", 0, 3));
        Assert.Equal(SackResult.OK, Put(sack, "mace", "006", 0, 3, rotation: 90));
        Assert.Equal(SackResult.OVERLAP, Put(sack, "dagger", "002", 2, 3));
        Assert.Equal(SackResult.OK, Put(sack, "dagger", "002", 0, 2));
    }

    [Fact]
    public void Turning_IsRefusedForItemsThatCannotTurn()
    {
        var sack = SackOf(GoblinVariantId.HOARDER);
        Assert.Equal(SackResult.CANNOT_TURN, Put(sack, "lance", "017", 0, 0, rotation: 90));
        Assert.Equal(SackResult.OK, Put(sack, "lance", "017", 0, 0));
        Assert.Equal(SackResult.CANNOT_TURN, sack.Move("lance", SackArea.MAIN, new GridPoint(0, 0), 90));
    }

    [Fact]
    public void Move_MayOverlapTheItemsOwnOldCells()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "shield", "003", 0, 0);

        Assert.Equal(SackResult.OK, sack.Move("shield", SackArea.MAIN, new GridPoint(1, 0), 0));

        Assert.Equal(new GridPoint(1, 0), Only(sack, "shield").Placement.Origin);
        Assert.Equal(SackResult.OK, Put(sack, "sword", "001", 0, 0));
    }

    [Fact]
    public void RefusedMove_LeavesTheItemWhereItWas()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "shield", "003", 0, 0);
        Put(sack, "dagger", "002", 4, 0);

        Assert.Equal(SackResult.OVERLAP, sack.Move("dagger", SackArea.MAIN, new GridPoint(1, 1), 0));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, sack.Move("dagger", SackArea.MAIN, new GridPoint(5, 0), 0));

        Assert.Equal(new GridPoint(4, 0), Only(sack, "dagger").Placement.Origin);
    }

    [Fact]
    public void Remove_FreesTheCells_AndReturnsTheItemUnplaced()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "shield", "003", 0, 0);

        Assert.Equal(SackResult.OK, sack.Remove("shield", out var removed));

        Assert.Equal(Item("shield", "003"), removed);
        Assert.Empty(sack.Items);
        Assert.Equal(SackResult.OK, Put(sack, "dagger", "002", 0, 0));
    }

    [Fact]
    public void SecretPocket_IsItsOwnSmallGrid_ForPocketItemsOnly()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        var start = new GridPoint(0, 0);

        Assert.Equal(SackResult.NOT_FOR_POCKET, sack.Place(Item("coins", Coins), SackArea.SECRET_POCKET, start, 0));
        Assert.Equal(SackResult.OK, sack.Place(Item("ring", "046"), SackArea.SECRET_POCKET, start, 0));
        Assert.Equal(SackResult.OVERLAP, sack.Place(Item("gem", "059"), SackArea.SECRET_POCKET, start, 0));
        Assert.Equal(SackResult.OK, sack.Place(Item("gem", "059"), SackArea.SECRET_POCKET, new GridPoint(1, 0), 0));
        Assert.Equal(SackResult.OUT_OF_BOUNDS, sack.Place(Item("writ", "051"), SackArea.SECRET_POCKET, new GridPoint(2, 0), 0));

        // The same cell in the main sack is still free.
        Assert.Equal(SackResult.OK, Put(sack, "coins", Coins, 0, 0));
        Assert.Equal(SackResult.OK, sack.Move("gem", SackArea.MAIN, new GridPoint(1, 0), 0));
        Assert.Equal(SackArea.MAIN, Only(sack, "gem").Area);
    }

    [Theory]
    [InlineData(Coins, 100, 80, 150, 30)]
    [InlineData(DogTags, 3, 4, 5, 2)]
    public void Merge_FillsTheTarget_AndKeepsTheRest(string defId, int from, int into, int merged, int left)
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "from", defId, 0, 0, units: from);
        Put(sack, "into", defId, 3, 3, units: into);

        Assert.Equal(SackResult.OK, sack.Merge("from", "into"));

        Assert.Equal(merged, Only(sack, "into").Instance.StackUnits);
        Assert.Equal(left, Only(sack, "from").Instance.StackUnits);
        Assert.Equal(new GridPoint(0, 0), Only(sack, "from").Placement.Origin);
        Assert.Equal(SackResult.STACK_FULL, sack.Merge("from", "into"));
    }

    [Fact]
    public void Merge_RemovesAnEmptiedStack()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "from", Coins, 0, 0, units: 50);
        Put(sack, "into", Coins, 1, 0, units: 100);

        Assert.Equal(SackResult.OK, sack.Merge("from", "into"));

        Assert.Equal(150, Assert.Single(sack.Items).Instance.StackUnits);
    }

    [Fact]
    public void FindStack_SkipsFullOnes_AndOtherConditions()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Assert.Null(sack.FindStack(Item("loose", DogTags)));
        sack.Place(Item("worn", DogTags) with { Condition = ConditionTier.BATTLE_WORN }, SackArea.MAIN, new GridPoint(0, 0), 0);
        sack.Place(Item("full", DogTags) with { StackUnits = 5 }, SackArea.MAIN, new GridPoint(1, 0), 0);
        Assert.Null(sack.FindStack(Item("loose", DogTags)));

        sack.Place(Item("room", DogTags), SackArea.MAIN, new GridPoint(2, 0), 0);
        Assert.Equal("room", sack.FindStack(Item("loose", DogTags))!.Instance.InstanceId);
    }

    [Fact]
    public void TopUp_AddsLooseLoot_AndHandsBackTheRest()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "tags", DogTags, 0, 0, units: 3);

        Assert.Equal(SackResult.OK, sack.TopUp(Item("one", DogTags), "tags", out var leftover));
        Assert.Null(leftover);
        Assert.Equal(SackResult.OK, sack.TopUp(Item("more", DogTags, 3), "tags", out leftover));
        Assert.Equal(Item("more", DogTags, 2), leftover);
        Assert.Equal(SackResult.STACK_FULL, sack.TopUp(leftover!, "tags", out leftover));
        Assert.Equal(Item("more", DogTags, 2), leftover);

        Assert.Equal(5, Assert.Single(sack.Items).Instance.StackUnits);
    }

    [Fact]
    public void OnlyMatchingStackableItems_Merge()
    {
        var sack = SackOf(GoblinVariantId.HOARDER);
        Put(sack, "coins", Coins, 0, 0);
        Put(sack, "tags", DogTags, 1, 0);
        Put(sack, "ring", "046", 2, 0);
        Put(sack, "ring2", "046", 3, 0);
        sack.Place(Item("worn", DogTags) with { Condition = ConditionTier.BATTLE_WORN }, SackArea.MAIN, new GridPoint(4, 0), 0);

        Assert.Equal(SackResult.CANNOT_STACK, sack.Merge("coins", "tags"));
        Assert.Equal(SackResult.CANNOT_STACK, sack.Merge("ring", "ring2"));
        Assert.Equal(SackResult.CANNOT_STACK, sack.Merge("worn", "tags"));
        Assert.Equal(SackResult.CANNOT_STACK, sack.Merge("tags", "tags"));
        Assert.Equal(5, sack.Items.Count);
    }

    [Fact]
    public void Gauntlet_StaysPutUntilItsCurseIsRemoved()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Assert.Equal(SackResult.OK, Put(sack, "gauntlet", Gauntlet, 0, 0));
        Assert.True(Only(sack, "gauntlet").Placement.Locked);

        Assert.Equal(SackResult.LOCKED, sack.Move("gauntlet", SackArea.MAIN, new GridPoint(0, 1), 0));
        Assert.Equal(SackResult.LOCKED, sack.Move("gauntlet", SackArea.MAIN, new GridPoint(0, 0), 90));
        Assert.Equal(SackResult.LOCKED, sack.Remove("gauntlet", out var removed));
        Assert.Null(removed);
        Assert.Equal(new GridPoint(0, 0), Only(sack, "gauntlet").Placement.Origin);

        Assert.True(sack.Cleanse("gauntlet"));

        Assert.False(Only(sack, "gauntlet").Placement.Locked);
        Assert.False(Only(sack, "gauntlet").Instance.CurseState!.Active);
        Assert.Equal(SackResult.OK, sack.Move("gauntlet", SackArea.MAIN, new GridPoint(0, 1), 90));
        Assert.Equal(SackResult.OK, sack.Remove("gauntlet", out _));
    }

    [Fact]
    public void OtherCursedItems_CanBeMoved()
    {
        var sack = SackOf(GoblinVariantId.HOARDER);
        foreach (var def in Catalog.Items.Values.Where(item => item.Curse is not null && item.Id != Gauntlet))
        {
            Assert.Equal(SackResult.OK, Put(sack, def.Id, def.Id, 0, 0));
            Assert.Equal(SackResult.OK, sack.Move(def.Id, SackArea.MAIN, new GridPoint(2, 2), 0));
            Assert.Equal(SackResult.OK, sack.Remove(def.Id, out _));
        }
    }

    [Fact]
    public void Cleanse_DoesNothing_WhenThereIsNoCurse()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "dagger", "002", 0, 0);
        Put(sack, "gauntlet", Gauntlet, 0, 1);

        Assert.False(sack.Cleanse("dagger"));
        Assert.True(sack.Cleanse("gauntlet"));
        Assert.False(sack.Cleanse("gauntlet"));
    }

    [Fact]
    public void BadCalls_Throw()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "dagger", "002", 0, 0);

        Assert.Throws<ArgumentException>(() => Put(sack, "dagger", "002", 1, 0));
        Assert.Throws<ArgumentException>(() => Put(sack, "ghost", "999", 1, 0));
        Assert.Throws<ArgumentException>(() => Put(sack, "tilted", "001", 1, 0, rotation: 45));
        Assert.Throws<ArgumentOutOfRangeException>(() => Put(sack, "coins", Coins, 1, 0, units: 151));
        Assert.Throws<ArgumentOutOfRangeException>(() => Put(sack, "coins", Coins, 1, 0, units: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Put(sack, "daggers", "002", 1, 0, units: 2));
        Assert.Throws<ArgumentException>(() => sack.Remove("missing", out _));
        Assert.Single(sack.Items);
    }

    [Fact]
    public void CarriedKg_CountsSackAndPocket()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Assert.Equal(0, sack.CarriedKg);
        Put(sack, "sword", "001", 0, 0);
        sack.Place(Item("ring", "046"), SackArea.SECRET_POCKET, new GridPoint(0, 0), 0);

        Assert.Equal(Catalog.Items["001"].WeightKg + Catalog.Items["046"].WeightKg, sack.CarriedKg, 9);
    }

    [Fact]
    public void CarriedKg_AddsPerUnitWeight_OnlyWhenTheDataHasIt()
    {
        var heavyTags = Catalog.Items[DogTags] with { Stack = new StackProfile(5, StackUnit.COUNT) { WeightPerUnitKg = 0.1 } };
        var goblin = Catalog.GoblinVariants[GoblinVariantId.SNEAK];
        var plain = new Sack(goblin, Catalog.Items);
        var weighted = new Sack(goblin, new Dictionary<string, ItemDef> { [DogTags] = heavyTags });
        Put(plain, "tags", DogTags, 0, 0, units: 5);
        Put(weighted, "tags", DogTags, 0, 0, units: 5);

        Assert.Equal(0.1, plain.CarriedKg, 9);
        Assert.Equal(0.5, weighted.CarriedKg, 9);
    }

    [Fact]
    public void Contents_FeedTheNoiseRules()
    {
        var sack = SackOf(GoblinVariantId.SNEAK);
        Put(sack, "sword", "001", 0, 0);
        Put(sack, "mace", "006", 1, 0);
        var contacts = new SackContactResolver(
            TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json")));

        var report = contacts.Resolve([.. sack.ItemsIn(SackArea.MAIN).Select(item => PackedItem.From(item.Def, item.Instance))]);

        Assert.Equal(5, report.TotalClink);
        Assert.Single(report.UnpaddedContacts);
    }

    [Fact]
    public void RandomPacking_NeverOverlapsSticksOutOrLosesCoins()
    {
        var defs = Catalog.Items.Values.OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        var random = new Random(1101);

        foreach (var goblin in Catalog.GoblinVariants.Values)
        {
            var sack = new Sack(goblin, Catalog.Items);
            var coins = 0;

            for (var step = 0; step < 3000; step++)
            {
                var area = random.Next(6) == 0 ? SackArea.SECRET_POCKET : SackArea.MAIN;
                var at = new GridPoint(random.Next(-1, 8), random.Next(-1, 7));
                var turn = random.Next(4) * 90;
                var held = sack.Items.Count == 0 ? null : sack.Items[random.Next(sack.Items.Count)].Instance;

                switch (random.Next(4))
                {
                    case 0:
                        var def = random.Next(3) == 0 ? Catalog.Items[Coins] : defs[random.Next(defs.Length)];
                        var item = Item($"i{step}", def.Id, random.Next(def.Stack?.MaxUnits ?? 1) + 1);
                        if (sack.Place(item, area, at, turn) == SackResult.OK && def.Id == Coins)
                        {
                            coins += item.StackUnits;
                        }

                        break;
                    case 1 when held is not null:
                        sack.Move(held.InstanceId, area, at, turn);
                        break;
                    case 2 when held is not null:
                        sack.Merge(held.InstanceId, sack.Items[random.Next(sack.Items.Count)].Instance.InstanceId);
                        break;
                    case 3 when held is not null && random.Next(3) == 0:
                        if (sack.Remove(held.InstanceId, out var gone) == SackResult.OK && gone!.DefId == Coins)
                        {
                            coins -= gone.StackUnits;
                        }

                        break;
                }

                AssertPackedProperly(sack, goblin);
                Assert.Equal(coins, sack.Items.Where(entry => entry.Def.Id == Coins).Sum(entry => entry.Instance.StackUnits));
            }
        }
    }

    private static void AssertPackedProperly(Sack sack, GoblinVariantDef goblin)
    {
        var used = new HashSet<(SackArea, int, int)>();
        foreach (var item in sack.Items)
        {
            var grid = item.Area == SackArea.MAIN ? goblin.SackGrid : goblin.SecretPocket;
            var packed = PackedItem.From(item.Def, item.Instance);
            for (var x = packed.Origin.X; x < packed.Origin.X + packed.Footprint.Width; x++)
            {
                for (var y = packed.Origin.Y; y < packed.Origin.Y + packed.Footprint.Height; y++)
                {
                    Assert.True(x >= 0 && y >= 0 && x < grid.Width && y < grid.Height, "Item sticks out.");
                    Assert.True(used.Add((item.Area, x, y)), "Items overlap.");
                }
            }
        }
    }
}
