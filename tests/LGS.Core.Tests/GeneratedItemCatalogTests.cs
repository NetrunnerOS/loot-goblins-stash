using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class GeneratedItemCatalogTests
{
    [Fact]
    public void ItemsJson_Has108SchemaValidItems_WithGddCategoryCounts()
    {
        var path = Path.Combine(RepoPaths.Root(), "data", "items", "items.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));

        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);

        var items = new List<ItemDef>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            Assert.True(CatalogSchemas.Item.IsValid(element));
            var item = Assert.IsType<ItemDef>(element.Deserialize<ItemDef>(LgsJson.Options));
            Assert.Empty(ItemDefValidator.Validate(item));
            items.Add(item);
        }

        Assert.Equal(108, items.Count);
        Assert.Equal(
            Enumerable.Range(1, 108).Select(value => value.ToString("000")),
            items.Select(item => item.Id).OrderBy(id => id, StringComparer.Ordinal));

        var counts = items.GroupBy(item => item.Category).ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(20, counts[ItemCategory.A]);
        Assert.Equal(20, counts[ItemCategory.B]);
        Assert.Equal(22, counts[ItemCategory.C]);
        Assert.Equal(14, counts[ItemCategory.D]);
        Assert.Equal(16, counts[ItemCategory.E]);
        Assert.Equal(16, counts[ItemCategory.F]);

        var byId = items.ToDictionary(item => item.Id);
        Assert.Contains(ItemTag.HOLY, byId["006"].Tags);
        Assert.False(byId["017"].Rotatable);
        Assert.Contains(ItemTag.SHARP, byId["029"].Tags);
        Assert.Contains("cocoon:slice", byId["002"].SpecialRefs!);

        Assert.Equal(150, byId["041"].Stack!.MaxUnits);
        Assert.Equal(StackUnit.GOLD, byId["041"].Stack!.Unit);
        Assert.Equal(5, byId["043"].Stack!.MaxUnits);

        Assert.All(items.Where(item => item.Category == ItemCategory.D), item => Assert.NotNull(item.Curse));
        Assert.All(items.Where(item => item.Curse is not null), item => Assert.Equal(ItemCategory.D, item.Category));

        var hourglass = Assert.IsType<RequireUiFlipCurseEffect>(Assert.Single(byId["068"].Curse!.Effects));
        Assert.Equal(60, hourglass.EverySeconds);
        Assert.Equal(10, hourglass.FailDamage);

        var crown = byId["076"].Curse!;
        Assert.Single(crown.Effects);
        Assert.IsType<HpDrainCurseEffect>(crown.Effects[0]);
        Assert.Contains(ItemTag.ROYAL, byId["076"].Tags);
        Assert.Equal(12, byId["076"].RoyalHeat);

        Assert.Contains(ItemTag.PAD, byId["021"].Tags);
        Assert.DoesNotContain(ItemTag.PAD, byId["059"].Tags);

        Assert.Contains(ItemTag.HOLY, byId["084"].Tags);
        Assert.Contains(ItemTag.HOBGOBLIN_COMBAT, byId["107"].Tags);
        Assert.Contains("wrap:seam-tear-proof", byId["105"].SpecialRefs!);
        Assert.Contains("raid:tamed-ooze-grate", byId["108"].SpecialRefs!);
    }
}
