using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>PROPOSED hero health and speed, and what high Heat adds: tougher heroes and a richer vault.</summary>
public sealed class HeroRules
{
    private readonly Tuning _tuning;

    public HeroRules(Tuning tuning)
    {
        _tuning = tuning;
        if (tuning.Value("heat.boost.firstAt") > tuning.Value("heat.boost.secondAt"))
        {
            throw new DataValidationException(
                "Tuning data is invalid.", ["heat.boost: firstAt cannot be above secondAt."]);
        }
    }

    public int MaxHealth(HeroClassDef hero, int level, SquadId squad = SquadId.USUAL_FOUR) => (int)Math.Round(
        AtLevel(hero.Health, level, "hero.healthPerLevel") * (squad == SquadId.ROOKIES ? _tuning.Value("squad.rookies.healthMult") : 1),
        MidpointRounding.AwayFromZero);

    /// <summary>Levels that a squad has more than other heroes on the same floor.</summary>
    public int ExtraLevels(SquadId squad) => squad switch
    {
        SquadId.CANDLE_CLUB => (int)_tuning.Value("squad.candleClub.levels"),
        SquadId.VETERANS => (int)_tuning.Value("squad.veterans.levels"),
        _ => 0,
    };

    /// <summary>What one hit takes from a goblin.</summary>
    public int HitDamage(HeroClassDef hero, int level) => AtLevel(hero.HitDamage, level, "hero.hit.damagePerLevel");

    /// <summary>What one hit by ordinary monsters takes from a hero.</summary>
    public int MonsterDamage(int level) => AtLevel((int)_tuning.Value("hero.fight.hitDamage"), level, "hero.healthPerLevel");

    public double ChaseMetresPerSecond(HeroClassDef hero) =>
        _tuning.Value("movement.walkMetresPerSecond") * hero.ChaseSpeedPct / 100;

    /// <summary>0 for low Heat, then 1, then 2.</summary>
    public int HeatBoost(double heat)
    {
        if (!double.IsFinite(heat) || heat < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(heat), heat, "Must be finite and not negative.");
        }

        return heat >= _tuning.Value("heat.boost.secondAt") ? 2
            : heat >= _tuning.Value("heat.boost.firstAt") ? 1
            : 0;
    }

    /// <param name="floorLevel">From <see cref="FloorDef.HeroLevelOn"/>.</param>
    public int Level(int floorLevel, double heat)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(floorLevel, 1);
        return floorLevel + HeatBoost(heat);
    }

    /// <summary>Multiplies the vault's gold. The extra comes on top of the floor's loot budget.</summary>
    public double VaultGoldMultiplier(double heat) =>
        1 + (_tuning.Value("heat.boost.vaultGoldPerStep") * HeatBoost(heat));

    private int AtLevel(int value, int level, string perLevelKey)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);

        // Decimal, because 90 * 1.15 as a double falls just short of 103.5.
        var perLevel = (decimal)_tuning.Value(perLevelKey);
        return (int)Math.Round(value * (1 + (perLevel * (level - 1))), MidpointRounding.AwayFromZero);
    }
}
