using System.Text.Json;
using LGS.Core.Model;

namespace LGS.Core.Data;

public sealed record CatalogSources(
    string Items,
    string Perks,
    string Denizens,
    string GoblinVariants,
    string Floors,
    string Heroes);

public sealed record CatalogBundle(
    IReadOnlyDictionary<string, ItemDef> Items,
    IReadOnlyDictionary<int, PerkDef> Perks,
    IReadOnlyDictionary<DenizenId, DenizenDef> Denizens,
    IReadOnlyDictionary<GoblinVariantId, GoblinVariantDef> GoblinVariants,
    IReadOnlyDictionary<FloorId, FloorDef> Floors,
    IReadOnlyDictionary<HeroClassId, HeroClassDef> Heroes)
{
    /// <summary>The theme of a floor numbered 1 to 12, or null when there is no such floor.</summary>
    public FloorDef? ThemeOf(int floorNumber) => Floors.Values.FirstOrDefault(theme => theme.Covers(floorNumber));
}

public static class CatalogLoader
{
    public static CatalogBundle Load(CatalogSources sources, bool requireComplete = false)
    {
        var errors = new List<string>();

        var items = LoadItems(sources.Items, errors);
        var perks = LoadPerks(sources.Perks, errors);
        var denizens = LoadDenizens(sources.Denizens, errors);
        var variants = LoadVariants(sources.GoblinVariants, errors);
        var floors = LoadFloors(sources.Floors, errors);
        var heroes = LoadHeroes(sources.Heroes, errors);

        CrossValidate(items, perks, denizens, variants, errors);

        if (requireComplete)
        {
            ValidateComplete(items, perks, denizens, variants, floors, heroes, errors);
        }

        if (errors.Count > 0)
        {
            throw new DataValidationException("Catalog data is invalid.", errors);
        }

        return new CatalogBundle(items, perks, denizens, variants, floors, heroes);
    }

    public static CatalogBundle LoadFromDirectory(string dataRoot) => Load(
        new CatalogSources(
            ReadFile(Path.Combine(dataRoot, "items", "items.json")),
            ReadFile(Path.Combine(dataRoot, "perks", "perks.json")),
            ReadFile(Path.Combine(dataRoot, "denizens", "denizens.json")),
            ReadFile(Path.Combine(dataRoot, "variants", "goblins.json")),
            ReadFile(Path.Combine(dataRoot, "floors", "floors.json")),
            ReadFile(Path.Combine(dataRoot, "heroes", "heroes.json"))),
        requireComplete: true);

    private static string ReadFile(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DataValidationException("Catalog data could not be read.", [$"{path}: {ex.Message}"]);
        }
    }

    private static Dictionary<string, ItemDef> LoadItems(string json, List<string> errors)
    {
        var result = new Dictionary<string, ItemDef>(StringComparer.Ordinal);
        foreach (var (element, path) in ReadArray(json, "items", CatalogSchemas.Item, errors))
        {
            var item = Deserialize<ItemDef>(element, path, errors);
            if (item is null)
            {
                continue;
            }

            errors.AddRange(ItemDefValidator.Validate(item).Select(error => $"{path}: {error}"));
            if (!result.TryAdd(item.Id, item))
            {
                errors.Add($"{path}: duplicate item id '{item.Id}'.");
            }
        }

        return result;
    }

    private static Dictionary<int, PerkDef> LoadPerks(string json, List<string> errors)
    {
        var result = new Dictionary<int, PerkDef>();
        foreach (var (element, path) in ReadArray(json, "perks", CatalogSchemas.Perk, errors))
        {
            var perk = Deserialize<PerkDef>(element, path, errors);
            if (perk is null)
            {
                continue;
            }

            errors.AddRange(PerkDefValidator.Validate(perk).Select(error => $"{path}: {error}"));
            if (!result.TryAdd(perk.Id, perk))
            {
                errors.Add($"{path}: duplicate perk id {perk.Id}.");
            }
        }

        return result;
    }

    private static Dictionary<DenizenId, DenizenDef> LoadDenizens(string json, List<string> errors)
    {
        var result = new Dictionary<DenizenId, DenizenDef>();
        foreach (var (element, path) in ReadArray(json, "denizens", CatalogSchemas.Denizen, errors))
        {
            var denizen = Deserialize<DenizenDef>(element, path, errors);
            if (denizen is null)
            {
                continue;
            }

            errors.AddRange(DenizenDefValidator.Validate(denizen).Select(error => $"{path}: {error}"));
            if (!result.TryAdd(denizen.Id, denizen))
            {
                errors.Add($"{path}: duplicate denizen id '{denizen.Id}'.");
            }
        }

        return result;
    }

    private static Dictionary<GoblinVariantId, GoblinVariantDef> LoadVariants(string json, List<string> errors)
    {
        var result = new Dictionary<GoblinVariantId, GoblinVariantDef>();
        foreach (var (element, path) in ReadArray(json, "goblinVariants", CatalogSchemas.GoblinVariant, errors))
        {
            var variant = Deserialize<GoblinVariantDef>(element, path, errors);
            if (variant is null)
            {
                continue;
            }

            errors.AddRange(GoblinVariantDefValidator.Validate(variant).Select(error => $"{path}: {error}"));
            if (!result.TryAdd(variant.Id, variant))
            {
                errors.Add($"{path}: duplicate goblin variant id '{variant.Id}'.");
            }
        }

        return result;
    }

    private static Dictionary<FloorId, FloorDef> LoadFloors(string json, List<string> errors)
    {
        var result = new Dictionary<FloorId, FloorDef>();
        foreach (var (element, path) in ReadArray(json, "floors", CatalogSchemas.Floor, errors))
        {
            var floor = Deserialize<FloorDef>(element, path, errors);
            if (floor is null)
            {
                continue;
            }

            errors.AddRange(FloorDefValidator.Validate(floor).Select(error => $"{path}: {error}"));
            if (!result.TryAdd(floor.Id, floor))
            {
                errors.Add($"{path}: duplicate floor id '{floor.Id}'.");
                continue;
            }

            if (result.Values.Count(candidate => candidate.Index == floor.Index) > 1)
            {
                errors.Add($"{path}: duplicate floor index {floor.Index}.");
            }
        }

        return result;
    }

    private static Dictionary<HeroClassId, HeroClassDef> LoadHeroes(string json, List<string> errors)
    {
        var result = new Dictionary<HeroClassId, HeroClassDef>();
        foreach (var (element, path) in ReadArray(json, "heroes", CatalogSchemas.Hero, errors))
        {
            if (Deserialize<HeroClassDef>(element, path, errors) is { } hero && !result.TryAdd(hero.Id, hero))
            {
                errors.Add($"{path}: duplicate hero class id '{hero.Id}'.");
            }
        }

        return result;
    }

    private static void CrossValidate(
        IReadOnlyDictionary<string, ItemDef> items,
        IReadOnlyDictionary<int, PerkDef> perks,
        IReadOnlyDictionary<DenizenId, DenizenDef> denizens,
        IReadOnlyDictionary<GoblinVariantId, GoblinVariantDef> variants,
        List<string> errors)
    {
        foreach (var variant in variants.Values)
        {
            if (!perks.ContainsKey(variant.InnatePerkId))
            {
                errors.Add($"goblinVariants.{variant.Id}: innatePerkId {variant.InnatePerkId} is not in the perk catalog.");
            }
        }

        foreach (var perk in perks.Values)
        {
            foreach (var prerequisite in perk.PrerequisiteIds ?? [])
            {
                if (!perks.ContainsKey(prerequisite))
                {
                    errors.Add($"perks.{perk.Id}: prerequisite {prerequisite} is not in the perk catalog.");
                }
            }
        }

        foreach (var denizen in denizens.Values)
        {
            foreach (var itemId in denizen.Bribe.Accepts)
            {
                if (!items.ContainsKey(itemId))
                {
                    errors.Add($"denizens.{denizen.Id}: bribe item {itemId} is not in the item catalog.");
                }
            }
        }
    }

    private static void ValidateComplete(
        IReadOnlyDictionary<string, ItemDef> items,
        IReadOnlyDictionary<int, PerkDef> perks,
        IReadOnlyDictionary<DenizenId, DenizenDef> denizens,
        IReadOnlyDictionary<GoblinVariantId, GoblinVariantDef> variants,
        IReadOnlyDictionary<FloorId, FloorDef> floors,
        IReadOnlyDictionary<HeroClassId, HeroClassDef> heroes,
        List<string> errors)
    {
        if (items.Count != 108)
        {
            errors.Add($"catalog.items: expected 108 entries, found {items.Count}.");
        }

        foreach (var id in Enumerable.Range(1, 108).Select(value => value.ToString("000")).Except(items.Keys))
        {
            errors.Add($"catalog.items: missing item {id}.");
        }

        (ItemCategory Category, int Expected)[] categoryCounts =
        [
            (ItemCategory.A, 20), (ItemCategory.B, 20), (ItemCategory.C, 22),
            (ItemCategory.D, 14), (ItemCategory.E, 16), (ItemCategory.F, 16),
        ];
        foreach (var (category, expected) in categoryCounts)
        {
            var actual = items.Values.Count(item => item.Category == category);
            if (actual != expected)
            {
                errors.Add($"catalog.items: category {category} expected {expected}, found {actual}.");
            }
        }

        if (perks.Count != 33)
        {
            errors.Add($"catalog.perks: expected 33 entries, found {perks.Count}.");
        }

        foreach (var id in Enumerable.Range(1, 33).Except(perks.Keys))
        {
            errors.Add($"catalog.perks: missing perk {id}.");
        }

        if (denizens.Count != 10)
        {
            errors.Add($"catalog.denizens: expected 10 entries, found {denizens.Count}.");
        }

        foreach (var id in Enum.GetValues<DenizenId>().Except(denizens.Keys))
        {
            errors.Add($"catalog.denizens: missing denizen {id}.");
        }

        if (variants.Count != 5)
        {
            errors.Add($"catalog.goblinVariants: expected 5 entries, found {variants.Count}.");
        }

        foreach (var id in Enum.GetValues<GoblinVariantId>().Except(variants.Keys))
        {
            errors.Add($"catalog.goblinVariants: missing variant {id}.");
        }

        foreach (var id in Enum.GetValues<HeroClassId>().Except(heroes.Keys))
        {
            errors.Add($"catalog.heroes: missing hero class {id}.");
        }

        errors.AddRange(FloorDefValidator.ValidateSet(floors.Values));
        foreach (var floor in floors.Values)
        {
            errors.AddRange(floor.FavouredItems.Where(id => !items.ContainsKey(id))
                .Select(id => $"floors.{floor.Id}: favoured item {id} is not in the item catalog."));
        }
    }

    private static IEnumerable<(JsonElement Element, string Path)> ReadArray(
        string json,
        string rootPath,
        JsonSchemaValidator schema,
        List<string> errors)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            errors.Add($"{rootPath}: invalid JSON: {ex.Message}");
            yield break;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{rootPath}: expected a JSON array.");
                yield break;
            }

            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var path = $"{rootPath}[{index++}]";
                if (!schema.IsValid(element))
                {
                    errors.Add($"{path}: JSON schema validation failed.");
                    continue;
                }

                yield return (element, path);
            }
        }
    }

    private static T? Deserialize<T>(JsonElement element, string path, List<string> errors)
        where T : class
    {
        try
        {
            return element.Deserialize<T>(LgsJson.Options);
        }
        catch (JsonException ex)
        {
            errors.Add($"{path}: {ex.Message}");
            return null;
        }
    }
}
