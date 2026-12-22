using System.Text.Json;
using Json.Schema;

namespace LGS.Core.Data;

public sealed class ItemSchemaValidator
{
    public const string SchemaResourceName = "LGS.Core.Schemas.item.schema.json";

    private readonly JsonSchema _schema;

    private ItemSchemaValidator(JsonSchema schema) => _schema = schema;

    public static ItemSchemaValidator FromEmbeddedResource()
    {
        using var stream = typeof(ItemSchemaValidator).Assembly.GetManifestResourceStream(SchemaResourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{SchemaResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return new ItemSchemaValidator(JsonSchema.FromText(reader.ReadToEnd()));
    }

    public bool IsValid(JsonElement instance) =>
        _schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid;

    public bool IsValid(string json)
    {
        using var document = JsonDocument.Parse(json);
        return IsValid(document.RootElement);
    }
}
