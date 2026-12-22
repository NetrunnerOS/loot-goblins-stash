using System.Text.Json;

namespace LGS.Core.Data;

public sealed record TuningConstant(double Value, string GddRef);

public sealed class Tuning
{
    private readonly IReadOnlyDictionary<string, TuningConstant> _constants;

    internal Tuning(IReadOnlyDictionary<string, TuningConstant> constants) => _constants = constants;

    public int Count => _constants.Count;

    public IEnumerable<string> Keys => _constants.Keys;

    public TuningConstant this[string key] => _constants.TryGetValue(key, out var constant)
        ? constant
        : throw new KeyNotFoundException($"Tuning key '{key}' was not found.");

    public double Value(string key) => this[key].Value;

    public bool TryGet(string key, out TuningConstant constant) =>
        _constants.TryGetValue(key, out constant!);
}

public static class TuningLoader
{
    public static Tuning LoadFromFile(string path)
    {
        try
        {
            return Load(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DataValidationException("Tuning data could not be read.", [$"{path}: {ex.Message}"]);
        }
    }

    public static Tuning Load(string json)
    {
        var errors = new List<string>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new DataValidationException("Tuning data is invalid.", [$"tuning: invalid JSON: {ex.Message}"]);
        }

        using (document)
        {
            var root = document.RootElement;

            if (!CatalogSchemas.Tuning.IsValid(root))
            {
                errors.Add("tuning: JSON schema validation failed.");
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add("tuning: root must be an object.");
                throw new DataValidationException("Tuning data is invalid.", errors);
            }

            if (!root.TryGetProperty("schemaVersion", out var version) ||
                version.ValueKind != JsonValueKind.String ||
                version.GetString() != "0.1")
            {
                errors.Add("schemaVersion: expected '0.1'.");
            }

            if (!root.TryGetProperty("constants", out var constants) ||
                constants.ValueKind != JsonValueKind.Object)
            {
                errors.Add("constants: expected an object.");
                throw new DataValidationException("Tuning data is invalid.", errors);
            }

            var result = new Dictionary<string, TuningConstant>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var property in constants.EnumerateObject())
            {
                var path = $"constants.{property.Name}";

                if (!seen.Add(property.Name))
                {
                    errors.Add($"{path}: duplicate constant key.");
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{path}: expected an object with value and gddRef.");
                    continue;
                }

                if (!property.Value.TryGetProperty("value", out var valueElement) ||
                    valueElement.ValueKind != JsonValueKind.Number ||
                    !valueElement.TryGetDouble(out var value))
                {
                    errors.Add($"{path}.value: expected a number.");
                    continue;
                }

                if (!property.Value.TryGetProperty("gddRef", out var gddRefElement) ||
                    gddRefElement.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(gddRefElement.GetString()))
                {
                    errors.Add($"{path}.gddRef: expected a non-empty string.");
                    continue;
                }

                result[property.Name] = new TuningConstant(value, gddRefElement.GetString()!);
            }

            if (errors.Count > 0)
            {
                throw new DataValidationException("Tuning data is invalid.", errors);
            }

            return new Tuning(result);
        }
    }
}
