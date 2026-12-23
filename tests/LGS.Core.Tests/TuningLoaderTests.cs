using LGS.Core.Data;

namespace LGS.Core.Tests;

public sealed class TuningLoaderTests
{
    private const string Minimal = """
        { "schemaVersion": "0.1", "constants": { "a.b": { "value": 1.0, "gddRef": "GDD §6 test" } } }
        """;

    [Fact]
    public void BalanceV01_Loads212Constants_AllWithGddRefs()
    {
        var tuning = Balance();

        Assert.Equal(212, tuning.Count);
        Assert.All(tuning.Keys, key => Assert.False(string.IsNullOrWhiteSpace(tuning[key].GddRef)));
        Assert.Equal(0.50, tuning.Value("load.tier.nimble.maxL"));
        Assert.Equal(0.70, tuning.Value("noise.stance.crouchHobgoblin"));
    }

    [Fact]
    public void BalanceContract_IsInternallyConsistent()
    {
        var tuning = Balance();

        Assert.True(tuning.Value("load.tier.nimble.maxL") < tuning.Value("load.tier.standard.maxL"));
        Assert.True(tuning.Value("load.tier.standard.maxL") < tuning.Value("load.tier.heavy.maxL"));
        Assert.True(tuning.Value("load.tier.heavy.maxL") < tuning.Value("load.tier.seamStrain.maxL"));
        Assert.True(tuning.Value("load.tier.nimble.rBaseM") <= tuning.Value("load.tier.standard.rBaseM"));
        Assert.True(tuning.Value("load.tier.standard.rBaseM") <= tuning.Value("load.tier.heavy.rBaseM"));
        Assert.True(tuning.Value("load.tier.nimble.speedPct") >= tuning.Value("load.tier.standard.speedPct"));
        Assert.True(tuning.Value("seamTear.probabilityMin") < tuning.Value("seamTear.probabilityMax"));
        Assert.InRange(tuning.Value("valuation.tax.baseRate"), 0, 1);
        Assert.Equal(0.0, tuning.Value("valuation.tax.rateDuringRebate"));
        Assert.Equal(100, tuning.Value("heat.max"));
        Assert.InRange(tuning.Value("heat.afterTotalRepel"), 0, 100);
        Assert.InRange(tuning.Value("heat.afterSuccessfulCon"), 0, 100);
        Assert.InRange(tuning.Value("heat.afterSanctumBreach"), 0, 100);
        Assert.True(tuning.Value("detection.suspicionThreshold") < tuning.Value("detection.huntThreshold"));
        Assert.True(tuning.Value("detection.decayPerSecond") > 0);
    }

    [Fact]
    public void InvalidJson_IsRejected()
    {
        var error = Assert.Throws<DataValidationException>(() => TuningLoader.Load("{"));

        Assert.Contains(error.Errors, entry => entry.Contains("invalid JSON", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingGddRef_IsRejected()
    {
        var invalid = Minimal.Replace(", \"gddRef\": \"GDD §6 test\"", string.Empty, StringComparison.Ordinal);

        var error = Assert.Throws<DataValidationException>(() => TuningLoader.Load(invalid));

        Assert.Contains(error.Errors, entry => entry.Contains("gddRef", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("GDD §12 test")]
    [InlineData("GDD test")]
    [InlineData("§6 test")]
    public void GddRefOutsideTheDesignDocument_IsRejected(string gddRef)
    {
        var invalid = Minimal.Replace("GDD §6 test", gddRef, StringComparison.Ordinal);

        TuningLoader.Load(Minimal);
        Assert.Throws<DataValidationException>(() => TuningLoader.Load(invalid));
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

    private static Tuning Balance() =>
        TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));
}
