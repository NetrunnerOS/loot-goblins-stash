using LGS.Core.Data;

namespace LGS.Core.Tests;

public sealed class TuningLoaderTests
{
    private const string Minimal = """
        { "schemaVersion": "0.1", "constants": { "a.b": { "value": 1.0, "gddRef": "GDD test" } } }
        """;

    [Fact]
    public void BalanceV01_Loads73Constants_AllWithGddRefs()
    {
        var tuning = TuningLoader.LoadFromFile(
            Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));

        Assert.Equal(73, tuning.Count);
        Assert.All(tuning.Keys, key => Assert.False(string.IsNullOrWhiteSpace(tuning[key].GddRef)));
        Assert.Equal(0.50, tuning.Value("load.tier.nimble.maxL"));
        Assert.Equal(0.70, tuning.Value("noise.stance.crouchHobgoblin"));
    }

    [Fact]
    public void MissingGddRef_IsRejected()
    {
        var invalid = Minimal.Replace(", \"gddRef\": \"GDD test\"", string.Empty, StringComparison.Ordinal);

        var error = Assert.Throws<DataValidationException>(() => TuningLoader.Load(invalid));

        Assert.Contains(error.Errors, entry => entry.Contains("gddRef", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateConstantKey_IsRejected()
    {
        const string duplicate = """
            {
              "schemaVersion": "0.1",
              "constants": {
                "a.b": { "value": 1.0, "gddRef": "first" },
                "a.b": { "value": 2.0, "gddRef": "second" }
              }
            }
            """;

        var error = Assert.Throws<DataValidationException>(() => TuningLoader.Load(duplicate));

        Assert.Contains(error.Errors, entry => entry.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NonNumericValue_IsRejected()
    {
        var invalid = Minimal.Replace("\"value\": 1.0", "\"value\": \"loud\"", StringComparison.Ordinal);

        var error = Assert.Throws<DataValidationException>(() => TuningLoader.Load(invalid));

        Assert.Contains(error.Errors, entry => entry.Contains("value", StringComparison.Ordinal));
    }
}
