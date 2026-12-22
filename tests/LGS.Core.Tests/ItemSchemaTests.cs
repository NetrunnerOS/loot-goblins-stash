using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class ItemSchemaTests
{
    private static readonly JsonSchemaValidator Schema = CatalogSchemas.Item;

    private const string CursedHourglass = """
        {
          "id": "068",
          "displayId": "#068",
          "name": "Necrotic Hourglass",
          "category": "D",
          "tier": "CURSED",
          "footprint": { "width": 1, "height": 2 },
          "weightKg": 1.2,
          "baseGP": 240,
          "clink": 2,
          "tags": ["CURSED"],
          "condition": { "default": "INTACT", "shattered": 0.45, "battleWorn": 0.75, "intact": 1.00, "masterwork": 1.35 },
          "curse": {
            "curseId": "necrotic-hourglass",
            "effects": [{ "kind": "REQUIRE_UI_FLIP", "everySeconds": 60, "failDamage": 10 }],
            "cleanseCost": { "dogTags": 2 },
            "barnabyMultiplier": 1.75,
            "hexWeaverPurifiedMultiplier": 1.40
          },
          "artKey": "item.icon.068"
        }
        """;

    [Fact]
    public void ValidItem_MatchesSchema_AndRoundTrips()
    {
        Assert.True(Schema.IsValid(TestData.Item));

        var item = Assert.IsType<ItemDef>(
            JsonSerializer.Deserialize<ItemDef>(TestData.Item, LgsJson.Options));

        Assert.Equal("034", item.Id);
        Assert.Equal(new GridFootprint(2, 3), item.Footprint);
        Assert.Equal(6, item.Footprint.Cells);
        Assert.Empty(ItemDefValidator.Validate(item));
    }

    [Theory]
    [InlineData("\"id\": \"034\"", "\"id\": \"109\"", "id")]
    [InlineData("\"width\": 2", "\"width\": 5", "footprint")]
    [InlineData("\"tags\": []", "\"tags\": [\"PAD\"]", "PAD with non-zero clink")]
    [InlineData("\"tags\": []", "\"tags\": [\"ROYAL\"]", "royalHeat")]
    [InlineData("\"masterwork\": 1.35", "\"masterwork\": 1.50", "condition")]
    public void InvalidItem_IsRejectedBySchema(string original, string replacement, string reason)
    {
        var invalid = TestData.Item.Replace(original, replacement, StringComparison.Ordinal);

        Assert.False(Schema.IsValid(invalid), $"schema should reject invalid {reason}");
    }

    [Fact]
    public void ClinkZero_WithoutPadTag_IsValid()
    {
        var json = TestData.Item.Replace("\"clink\": 5", "\"clink\": 0", StringComparison.Ordinal);

        Assert.True(Schema.IsValid(json));

        var item = Assert.IsType<ItemDef>(JsonSerializer.Deserialize<ItemDef>(json, LgsJson.Options));
        Assert.Empty(ItemDefValidator.Validate(item));
    }

    [Fact]
    public void CursedEffect_DeserializesToItsPolymorphicType()
    {
        var item = Assert.IsType<ItemDef>(
            JsonSerializer.Deserialize<ItemDef>(CursedHourglass, LgsJson.Options));

        var effect = Assert.IsType<RequireUiFlipCurseEffect>(
            Assert.Single(Assert.IsType<CurseDef>(item.Curse).Effects));

        Assert.Equal(60, effect.EverySeconds);
        Assert.Equal(10, effect.FailDamage);
    }

    [Fact]
    public void DomainValidator_RejectsMismatchedDisplayId()
    {
        var item = Assert.IsType<ItemDef>(
            JsonSerializer.Deserialize<ItemDef>(TestData.Item, LgsJson.Options));

        var errors = ItemDefValidator.Validate(item with { DisplayId = "#999" });

        Assert.Contains(errors, error => error.Contains("displayId", StringComparison.Ordinal));
    }

    [Fact]
    public void CurseState_KeepsIndependentChannelTimers()
    {
        var state = new CurseState(true, new Dictionary<string, CurseChannelState>
        {
            ["REQUIRE_UI_FLIP:0"] = new(59, 60),
            ["HP_DRAIN:1"] = new(14, 15),
        });

        Assert.Equal(60, state.ForChannel("REQUIRE_UI_FLIP:0")!.NextTickAt);
        Assert.Equal(15, state.ForChannel("HP_DRAIN:1")!.NextTickAt);
        Assert.Null(state.ForChannel("GOLD_DRAIN:2"));
    }

    [Fact]
    public void CleanseCost_WithBothCurrencies_IsAChoice()
    {
        Assert.True(new CleanseCost(2, 15).HasChoice);
    }

    [Fact]
    public void Placement_RequiresQuarterTurnRotation()
    {
        Assert.True(new Placement(new GridPoint(0, 0), 90, false).HasValidRotation);
        Assert.False(new Placement(new GridPoint(0, 0), 45, false).HasValidRotation);
    }
}
