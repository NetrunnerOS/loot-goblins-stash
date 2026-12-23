using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class CatalogLoaderTests
{
    [Fact]
    public void ValidCatalog_LoadsAndIndexes()
    {
        var bundle = LoadValid();

        Assert.Equal(2, bundle.Items.Count);
        Assert.Equal(2, bundle.Perks.Count);
        Assert.Single(bundle.Denizens);
        Assert.Single(bundle.GoblinVariants);
        Assert.Single(bundle.Floors);
        Assert.Equal("Paladin's Fluted Breastplate", bundle.Items["034"].Name);
        Assert.Equal(165, bundle.GoblinVariants[GoblinVariantId.HOBGOBLIN].HpMax);
    }

    [Fact]
    public void InvalidJson_IsRejected()
    {
        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(items: "[{")));

        Assert.Contains(error.Errors, entry => entry.Contains("items: invalid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateCatalogIds_AreRejected()
    {
        AssertDuplicate(Sources(perks: $"[{TestData.Perk},{TestData.Perk},{TestData.HobgoblinInnatePerk}]"), "duplicate perk id");
        AssertDuplicate(Sources(denizens: $"[{TestData.Denizen},{TestData.Denizen}]"), "duplicate denizen id");
        AssertDuplicate(Sources(variants: $"[{TestData.Hobgoblin},{TestData.Hobgoblin}]"), "duplicate goblin variant id");
        AssertDuplicate(Sources(heroes: $"[{TestData.Hero},{TestData.Hero}]"), "duplicate hero class id");
        AssertDuplicate(Sources(floors: $"[{TestData.Floor},{TestData.Floor}]"), "duplicate floor id");
    }

    [Fact]
    public void CompleteCatalog_RejectsPartialBundle()
    {
        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(), requireComplete: true));

        Assert.Contains(error.Errors, entry => entry.Contains("catalog.items", StringComparison.Ordinal));
        Assert.Contains(error.Errors, entry => entry.Contains("exactly four floors", StringComparison.Ordinal));
        Assert.Contains(error.Errors, entry => entry.Contains("missing hero class CLERIC", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateItemId_IsRejected()
    {
        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(items: $"[{TestData.Item},{TestData.Item}]")));

        Assert.Contains(error.Errors, entry => entry.Contains("duplicate item id", StringComparison.Ordinal));
    }

    [Fact]
    public void VariantInnatePerkMissing_IsRejected()
    {
        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(perks: $"[{TestData.Perk}]")));

        Assert.Contains(error.Errors, entry => entry.Contains("innatePerkId", StringComparison.Ordinal));
    }

    [Fact]
    public void DenizenBribeItemMissing_IsRejected()
    {
        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(items: $"[{TestData.Item}]")));

        Assert.Contains(error.Errors, entry => entry.Contains("bribe item", StringComparison.Ordinal));
    }

    [Fact]
    public void SchemaInvalidItem_IsRejected()
    {
        var invalidItem = TestData.Item.Replace("\"034\"", "\"109\"", StringComparison.Ordinal);

        var error = Assert.Throws<DataValidationException>(
            () => CatalogLoader.Load(Sources(items: $"[{invalidItem}]")));

        Assert.Contains(error.Errors, entry => entry.Contains("schema validation failed", StringComparison.Ordinal));
    }

    private static CatalogBundle LoadValid() => CatalogLoader.Load(Sources());

    private static void AssertDuplicate(CatalogSources sources, string expected)
    {
        var error = Assert.Throws<DataValidationException>(() => CatalogLoader.Load(sources));
        Assert.Contains(error.Errors, entry => entry.Contains(expected, StringComparison.Ordinal));
    }

    private static CatalogSources Sources(
        string? items = null,
        string? perks = null,
        string? denizens = null,
        string? variants = null,
        string? floors = null,
        string? heroes = null) =>
        new(
            items ?? $"[{TestData.Item},{TestData.BribeItem}]",
            perks ?? $"[{TestData.Perk},{TestData.HobgoblinInnatePerk}]",
            denizens ?? $"[{TestData.Denizen}]",
            variants ?? $"[{TestData.Hobgoblin}]",
            floors ?? $"[{TestData.Floor}]",
            heroes ?? $"[{TestData.Hero}]");
}
