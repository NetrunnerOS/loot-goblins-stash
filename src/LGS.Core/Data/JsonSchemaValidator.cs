using System.Text.Json;
using Json.Schema;

namespace LGS.Core.Data;

public sealed class JsonSchemaValidator
{
    private readonly JsonSchema _schema;

    private JsonSchemaValidator(JsonSchema schema) => _schema = schema;

    public static JsonSchemaValidator FromEmbeddedResource(string resourceName)
    {
        using var stream = typeof(JsonSchemaValidator).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{resourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return new JsonSchemaValidator(JsonSchema.FromText(reader.ReadToEnd()));
    }

    public bool IsValid(JsonElement instance) =>
        _schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid;

    public bool IsValid(string json)
    {
        using var document = JsonDocument.Parse(json);
        return IsValid(document.RootElement);
    }
}

public static class CatalogSchemas
{
    public static JsonSchemaValidator Item { get; } = Load("item");
    public static JsonSchemaValidator Perk { get; } = Load("perk");
    public static JsonSchemaValidator Denizen { get; } = Load("denizen");
    public static JsonSchemaValidator GoblinVariant { get; } = Load("goblin-variant");
    public static JsonSchemaValidator Floor { get; } = Load("floor");
    public static JsonSchemaValidator Hero { get; } = Load("hero");
    public static JsonSchemaValidator Tuning { get; } = Load("tuning");

    private static JsonSchemaValidator Load(string name) =>
        JsonSchemaValidator.FromEmbeddedResource($"LGS.Core.Schemas.{name}.schema.json");
}
