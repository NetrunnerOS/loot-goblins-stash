using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Tests;

public sealed class ItemSchemaTests
{
    private static readonly ItemSchemaValidator Schema = ItemSchemaValidator.FromEmbeddedResource();

    private const string ValidArmor = """
        {
          "id": "034",
          "displayId": "#034",
          "name": "Paladin's Fluted Breastplate",
          "category": "B",
          "tier": "T3",
          "footprint": { "width": 2, "height": 3 },
          "rotatable": true,
          "weightKg": 7.5,
          "baseGP": 280,
          "clink": 5,
          "tags": [],
          "condition": { "default": "INTACT", "shattered": 0.45, "battleWorn": 0.75, "intact": 1.00, "masterwork": 1.35 },
          "stripSeconds": 4.5,
          "artKey": "item.icon.034"
        }
        """;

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
        Assert.True(Schema.IsValid(ValidArmor));

        var item = Assert.IsType<ItemDef>(
            JsonSerializer.Deserialize<ItemDef>(ValidArmor, LgsJson.Options));

        Assert.Equal("034", item.Id);
        Assert.Equal(new GridFootprint(2, 3), item.Footprint);
        Assert.Equal(6, item.Footprint.Cells);
        Assert.Empty(ItemDefValidator.Validate(item));
    }

    [Theory]
    [InlineData("\"id\": \"034\"", "\"id\": \"109\"", "id")]
    [InlineData("\"width\": 2", "\"width\": 5", "footprint")]
    [InlineData("\"clink\": 5", "\"clink\": 0", "PAD")]
    [InlineData("\"tags\": []", "\"tags\": [\"ROYAL\"]", "royalHeat")]
    [InlineData("\"masterwork\": 1.35", "\"masterwork\": 1.50", "condition")]
    public void InvalidItem_IsRejectedBySchema(string original, string replacement, string reason)
    {
        var invalid = ValidArmor.Replace(original, replacement, StringComparison.Ordinal);

        Assert.False(Schema.IsValid(invalid), $"schema should reject invalid {reason}");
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
            JsonSerializer.Deserialize<ItemDef>(ValidArmor, LgsJson.Options));

        var errors = ItemDefValidator.Validate(item with { DisplayId = "#999" });

        Assert.Contains(errors, error => error.Contains("displayId", StringComparison.Ordinal));
    }
}
