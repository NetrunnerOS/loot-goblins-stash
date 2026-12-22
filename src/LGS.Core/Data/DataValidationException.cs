namespace LGS.Core.Data;

public sealed class DataValidationException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public DataValidationException(string message, IReadOnlyList<string> errors)
        : base(errors.Count == 0
            ? message
            : $"{message}{Environment.NewLine}- {string.Join($"{Environment.NewLine}- ", errors)}")
    {
        Errors = errors;
    }
}
