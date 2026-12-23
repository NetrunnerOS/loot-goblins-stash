using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>
/// PROPOSED: what supplies do to a goblin that eats or drinks them. More of a draught or tonic adds up. Anything that
/// lasts for some time starts over instead.
/// </summary>
public sealed class FoodRules(Tuning tuning)
{
    public static bool IsFood(string defId) => defId is SupplyIds.HealingDraught or SupplyIds.StaminaTonic or
        SupplyIds.LiquidShadow or SupplyIds.RatJerky or SupplyIds.CaveShroom or SupplyIds.AntivenomMoss or
        SupplyIds.ElixirOfHaste;

    /// <summary>Health that food gives at once.</summary>
    public int HealthFrom(string defId) => defId == SupplyIds.RatJerky ? (int)tuning.Value("use.jerky.health") : 0;

    /// <summary>What the goblin feels once it has eaten something.</summary>
    public FoodEffects After(string defId, FoodEffects now) => defId switch
    {
        SupplyIds.HealingDraught => now with { HealthLeft = now.HealthLeft + tuning.Value("use.draught.health") },
        SupplyIds.StaminaTonic => now with { StaminaLeft = now.StaminaLeft + tuning.Value("use.tonic.stamina") },
        SupplyIds.ElixirOfHaste => now with { HasteSeconds = tuning.Value("use.haste.seconds") },
        SupplyIds.CaveShroom => now with { ShroomSeconds = tuning.Value("use.shroom.seconds") },
        SupplyIds.LiquidShadow => now with { ShadowSeconds = tuning.Value("use.shadow.seconds") },
        _ => now,
    };

    /// <summary>Moves effects forward in time.</summary>
    /// <returns>What is left of them, and the health and stamina they gave.</returns>
    public (FoodEffects Left, int Health, double Stamina) Step(FoodEffects now, double seconds)
    {
        var left = new FoodEffects
        {
            HealthLeft = Less(now.HealthLeft, seconds * tuning.Value("use.draught.health") / tuning.Value("use.draught.seconds")),
            StaminaLeft = Less(now.StaminaLeft, seconds * tuning.Value("use.tonic.stamina") / tuning.Value("use.tonic.seconds")),
            HasteSeconds = Less(now.HasteSeconds, seconds),
            ShroomSeconds = Less(now.ShroomSeconds, seconds),
            ShadowSeconds = Less(now.ShadowSeconds, seconds),
        };
        return (
            left, (int)(Math.Ceiling(now.HealthLeft) - Math.Ceiling(left.HealthLeft)), now.StaminaLeft - left.StaminaLeft);

        // Rounded, so that many small steps still add up to whole numbers.
        static double Less(double from, double by) => Math.Max(0, Math.Round(from - by, 6));
    }
}
