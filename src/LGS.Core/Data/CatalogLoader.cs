using System.Text.Json;
using LGS.Core.Model;

namespace LGS.Core.Data;

public sealed record CatalogSources(
    string Items,
    string Perks,
    string Denizens,
    string GoblinVariants,
    string Floors);

public sealed record CatalogBundle(
    IReadOnlyDictionary<string, ItemDef> Items,
    IReadOnlyDictionary<int, PerkDef> Perks,
    IReadOnlyDictionary<DenizenId, DenizenDef> Denizens,
    IReadOnlyDictionary<GoblinVariantId, GoblinVariantDef> GoblinVariants,
    IReadOnlyDictionary<FloorId, FloorDef> Floors);

public static class CatalogLoader
{
    public static CatalogBundle Load(CatalogSources sources)
    {
        var errors = new List<string>();

        var items = LoadItems(sources.Items, errors);
        var perks = LoadPerks(sources.Perks, errors);
        var denizens = LoadDenizens(sources.Denizens, errors);
        var variants = LoadVariants(sources.GoblinVariants, errors);
        var floors = LoadFloors(sources.Floors, errors);

        CrossValidate(items, perks, denizens, variants, errors);

        if (errors.Count > 0)
        {
            throw new DataValidationException("Catalog data is invalid.", errors);
        }

        return new CatalogBundle(items, perks, denizens, variants, floors);
    }

    public static CatalogBundle LoadFromDirectory(string dataRoot) => Load(new CatalogSources(
        File.ReadAllText(Path.Combine(dataRoot, "items", "items.json")),
        File.ReadAllText(Path.Combine(dataRoot, "perks", "perks.json")),
        File.ReadAllText(Path.Combine(dataRoot, "denizens", "denizens.json")),
        File.ReadAllText(Path.Combine(dataRoot, "variants", "goblins.json")),
        File.ReadAllText(Path.Combine(dataRoot, "floors", "floors.json"))));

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
