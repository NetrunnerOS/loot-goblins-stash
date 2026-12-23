namespace LGS.Core.Model;

/// <summary>A squad has one of each, and walks in this order.</summary>
public enum HeroClassId { VANGUARD, ROGUE, MAGE, CLERIC }

/// <param name="Health">At level 1. Higher levels add to it.</param>
/// <param name="ChaseSpeedPct">A goblin's normal walk is 100, as in the load tiers.</param>
/// <param name="SightMult">How fast this class notices a goblin, compared with other heroes.</param>
/// <param name="HitDamage">At level 1. Higher levels add to it.</param>
/// <param name="CanBeKnockedOver">False for heroes who never lose their footing.</param>
/// <param name="CarriesLight">Lights up the floor around them.</param>
public sealed record HeroClassDef(
    HeroClassId Id,
    string DisplayName,
    int Health,
    double ChaseSpeedPct,
    double SightMult,
    int HitDamage,
    double HitReachM,
    bool CanBeKnockedOver,
    bool SeesThroughPlayingDead,
    bool CarriesLight,
    bool HealsAtCamp);
