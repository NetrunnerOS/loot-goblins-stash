using System.Text.Json;
using System.Text.Json.Serialization;

namespace LGS.Art;

internal static class ArtJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) },
    };

    public static T Parse<T>(string json, string what)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new ArtException($"The {what} is empty.");
        }
        catch (JsonException ex)
        {
            throw new ArtException($"The {what} is not valid: {ex.Message}", inner: ex);
        }
    }

    /// <summary>Always ends lines with \n, so the files are the same on Windows and Linux.</summary>
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options).ReplaceLineEndings("\n") + "\n";
}
