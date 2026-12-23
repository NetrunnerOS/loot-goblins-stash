namespace LGS.Art;

/// <summary>Art, or a file that describes it, breaks a rule. The message says what to change.</summary>
public sealed class ArtException(string message, string rule = "art", Exception? inner = null) : Exception(message, inner)
{
    public string Rule { get; } = rule;
}
