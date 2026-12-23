using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Core.Tests;

public sealed class SackNoiseTests
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly SackContactResolver Contacts = new(Balance);
    private static readonly NoiseRules Noise = new(Balance);
    private static readonly LoadRules Load = new(Balance);

    private static PackedItem Hard(string id, int x, int y, int width = 1, int height = 1, int clink = 2) =>
        new(id, new GridPoint(x, y), new GridFootprint(width, height), clink, false);

    private static PackedItem Pad(string id, int x, int y) =>
        new(id, new GridPoint(x, y), new GridFootprint(1, 1), 0, true);

    [Fact]
    public void EmptySack_IsSilent()
    {
        var report = Contacts.Resolve([]);

        Assert.Equal(0, report.TotalClink);
        Assert.Empty(report.UnpaddedContacts);
    }

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(0, 1, 1)]
    [InlineData(1, 1, 0)]
    [InlineData(2, 0, 0)]
    public void HardItems_KnockOnlyAcrossSharedEdges(int x, int y, int expected) =>
        Assert.Equal(expected, Contacts.Resolve([Hard("a", 0, 0), Hard("b", x, y)]).UnpaddedContacts.Count);

    [Fact]
    public void UnknownStance_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Noise.RadiusM(
            Load.Evaluate(1, 1), Contacts.Resolve([]), Catalog.GoblinVariants[GoblinVariantId.SNEAK], (Stance)99));

    [Fact]
    public void LongSharedEdge_CountsOnce()
    {
        var report = Contacts.Resolve([Hard("a", 0, 0, 1, 3), Hard("b", 1, 0, 1, 3)]);

        Assert.Equal([new HardContact("a", "b")], report.UnpaddedContacts);
    }

    [Fact]
    public void SoftItem_AddsClinkButDoesNotKnock()
    {
        var report = Contacts.Resolve([Hard("a", 0, 0), Hard("b", 1, 0, clink: 1)]);

        Assert.Equal(3, report.TotalClink);
        Assert.Empty(report.UnpaddedContacts);
    }

    [Fact]
    public void Pad_QuietsEveryContactOfTheItemItTouches()
    {
        PackedItem[] row = [Hard("a", 0, 0), Hard("b", 1, 0), Hard("c", 2, 0), Hard("d", 3, 0)];

        Assert.Equal(3, Contacts.Resolve(row).UnpaddedContacts.Count);

        var report = Contacts.Resolve([.. row, Pad("pad", 1, 1)]);
        Assert.Equal([new HardContact("c", "d")], report.UnpaddedContacts);
        Assert.Equal(8, report.TotalClink);
    }

    [Fact]
    public void Overlap_Throws() =>
        Assert.Throws<ArgumentException>(() => Contacts.Resolve([Hard("a", 0, 0, 2, 2), Hard("b", 1, 1)]));

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(90, 2, 1)]
    [InlineData(180, 1, 2)]
    [InlineData(270, 2, 1)]
    public void From_AppliesRotation(int rotation, int width, int height) =>
        Assert.Equal(new GridFootprint(width, height), Pack("001", 0, 0, rotation).Footprint);

    [Fact]
    public void From_WrapSilencesItem_AndPadTagIsKept()
    {
        Assert.Equal(2, Pack("001", 0, 0).Clink);
        Assert.Equal(0, Pack("001", 0, 0, wrap: ItemWrap.CLOTH).Clink);
        Assert.True(Pack("021", 0, 0).IsPad);
    }

    [Fact]
    public void From_InvalidInstance_Throws()
    {
        var sword = Catalog.Items["001"];

        Assert.Throws<ArgumentException>(() => PackedItem.From(sword, new ItemInstance("a", "001")));
        Assert.Throws<ArgumentException>(() => PackedItem.From(sword, new ItemInstance("a", "002")));
        Assert.Throws<ArgumentException>(() => Pack("001", 0, 0, 45));
    }

    [Theory]
    [InlineData(GoblinVariantId.SNEAK, Stance.STILL, 0)]
    [InlineData(GoblinVariantId.SNEAK, Stance.CROUCH, 3.555)]
    [InlineData(GoblinVariantId.SNEAK, Stance.WALK, 7.9)]
    [InlineData(GoblinVariantId.SNEAK, Stance.SPRINT, 14.615)]
    [InlineData(GoblinVariantId.HOBGOBLIN, Stance.CROUCH, 6.58)]
    [InlineData(GoblinVariantId.HOBGOBLIN, Stance.WALK, 9.4)]
    public void Radius_AddsUpAndScalesWithStance(GoblinVariantId variantId, Stance stance, double expected)
    {
        var variant = Catalog.GoblinVariants[variantId];
        var load = Load.Evaluate(0.8 * variant.SafeLoadKg, variant.SafeLoadKg);
        var sack = Contacts.Resolve([Hard("a", 0, 0), Hard("b", 1, 0), Hard("c", 2, 0, clink: 3)]);

        // Standard base 4.5 + 0.30 * clink 7 + 0.65 * 2 contacts = 7.9; the Hobgoblin adds 1.5.
        Assert.Equal(expected, Noise.RadiusM(load, sack, variant, stance), 9);
    }

    [Fact]
    public void WorkedExample_OneHoodQuietsASneaksSack()
    {
        PackedItem[] loot =
        [
            Pack("036", 0, 0), Pack("024", 2, 0), Pack("001", 3, 0),
            Pack("044", 4, 0), Pack("005", 0, 2), Pack("049", 2, 2),
        ];
        var sneak = Catalog.GoblinVariants[GoblinVariantId.SNEAK];
        var load = Load.Evaluate(10.7, sneak.SafeLoadKg);

        var loose = Contacts.Resolve(loot);
        var packed = Contacts.Resolve([.. loot, Pack("037", 3, 2)]);

        Assert.Equal(6, loose.UnpaddedContacts.Count);
        Assert.Equal(2, packed.UnpaddedContacts.Count);

        // Heavy base 4.5 + 12.8 * (10.7 / 9 - 1) = 6.918, plus 9 loose or 6.4 packed.
        Assert.Equal(15.918, Noise.RadiusM(load, loose, sneak, Stance.WALK), 3);
        Assert.Equal(13.318, Noise.RadiusM(load, packed, sneak, Stance.WALK), 3);
        Assert.Equal(7.163, Noise.RadiusM(load, loose, sneak, Stance.CROUCH), 3);
        Assert.Equal(5.993, Noise.RadiusM(load, packed, sneak, Stance.CROUCH), 3);
    }

    private static PackedItem Pack(string id, int x, int y, int rotation = 0, ItemWrap? wrap = null) =>
        PackedItem.From(Catalog.Items[id], new ItemInstance($"i{id}", id)
        {
            Wrap = wrap,
            Placement = new Placement(new GridPoint(x, y), rotation, false),
        });
}
