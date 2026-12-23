using LGS.Core.Model;

namespace LGS.HeroAI;

/// <summary>
/// The eight things a hero can be doing. The squad shares one of them, and a hero's own suspicion
/// overrides it with INVESTIGATE or GOBLIN_HUNT. M1.6 switches between DELVE and those two; what
/// starts the others arrives with M1.7a and M1.7b.
/// </summary>
public enum HeroState
{
    /// <summary>Walking the route.</summary>
    DELVE,
    COMBAT_ENGAGED,
    LOOT,
    CAMP_RECOVERY,

    /// <summary>Checking where the goblin was last seen or heard.</summary>
    INVESTIGATE,
    GOBLIN_HUNT,
    PANIC,
    EXTRACT,
}

/// <summary>One member of a <see cref="HeroSquad"/>, which moves them and updates their suspicion.</summary>
public sealed class Hero
{
    internal Hero(HeroClassDef def, int maxHealth, double chaseMetresPerSecond, WorldPoint position)
    {
        Def = def;
        MaxHealth = maxHealth;
        ChaseMetresPerSecond = chaseMetresPerSecond;
        Position = position;
    }

    public HeroClassDef Def { get; }

    public int MaxHealth { get; }

    public double ChaseMetresPerSecond { get; }

    public WorldPoint Position { get; internal set; }

    /// <summary>In degrees: 0 is along X, 90 is along Y.</summary>
    public double FacingDegrees { get; internal set; }

    /// <summary>Suspicion, from 0 to 100.</summary>
    public double Meter { get; internal set; }

    /// <summary>Null while the hero does what the squad is doing.</summary>
    internal HeroState? Alert { get; set; }

    /// <summary>Where they last saw or heard the goblin, or were told it is. Null until then.</summary>
    public WorldPoint? LastKnown { get; internal set; }

    /// <summary>A blinded hero sees nothing, and one who carries the light loses it.</summary>
    public bool Blinded { get; set; }

    internal double SearchedSeconds { get; set; }

    /// <summary>Metres along the route, or null when away from it.</summary>
    internal double? OnRoute { get; set; } = 0;

    /// <summary>Where <see cref="OnRoute"/> will be once <see cref="Path"/> is walked back to the route.</summary>
    internal double RejoinAt { get; set; }

    internal Queue<WorldPoint> Path { get; set; } = new();

    internal WorldPoint? PathGoal { get; set; }
}
