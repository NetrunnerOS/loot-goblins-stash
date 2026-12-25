namespace LGS.Core.Model;

/// <summary>Which heroes are down there. Who is in each is in <see cref="Rules.WayRules.Squads"/>.</summary>
public enum SquadId
{
    /// <summary>One of each class.</summary>
    USUAL_FOUR,

    /// <summary>Six weak heroes who all run once the first one falls.</summary>
    ROOKIES,

    /// <summary>Hard to hurt, and without a light.</summary>
    TIN_LIDS,

    /// <summary>Three Mages' lights.</summary>
    CANDLE_CLUB,

    /// <summary>Quick, and they take more than one thing from every room.</summary>
    GOLD_DIGGERS,

    /// <summary>Rogues who walk far apart in the dark, hear well and walk past monsters.</summary>
    QUIET_KNIVES,

    /// <summary>One Rogue who soon always knows where the goblin is, but only walks after it.</summary>
    HOUND,

    /// <summary>One of each class, of a higher level.</summary>
    VETERANS,
}

/// <summary>What is odd about a floor.</summary>
public enum MoodId
{
    /// <summary>Nothing.</summary>
    CALM,

    /// <summary>Four dens, which hold half of the gold.</summary>
    RAT_WARREN,

    /// <summary>Main rooms and side rooms are lit.</summary>
    BRIGHT_LIGHTS,

    /// <summary>Half of the gold is already in the heroes' camp.</summary>
    HAUL_DAY,

    /// <summary>The squad that searches for the goblin comes sooner.</summary>
    SHORT_CANDLE,

    /// <summary>The goblin is heard from further away.</summary>
    ECHO,

    /// <summary>Everyone is slow in the corridors. Tunnels are dry.</summary>
    FLOODED,

    /// <summary>More rooms with monsters.</summary>
    FULL_HOUSE,

    /// <summary>The dumbwaiter is broken.</summary>
    NO_WAY_HOME,

    /// <summary>A second squad comes in behind the goblin.</summary>
    TWO_PARTIES,
}

/// <summary>What a dangerous way pays.</summary>
public enum PrizeId
{
    /// <summary>More gold on the floor.</summary>
    RICH_FLOOR,

    /// <summary>One more trick to pick at the next stairs.</summary>
    SPARE_TRICK,

    /// <summary>A treasure that does something, in a chest that the goblin can always find.</summary>
    TREASURE,

    /// <summary>Cogs for the burrow.</summary>
    COGS,

    /// <summary>Less Heat once the goblin is home.</summary>
    COLD_TRAIL,

    /// <summary>More XP for the trip once the goblin is home.</summary>
    FAME,
}

/// <summary>One way into a floor: who is there, what is odd about it, and what it pays.</summary>
public sealed record Way(SquadId Squad, MoodId Mood)
{
    /// <summary>A floor like all of them were before there was anything to choose.</summary>
    public static Way Usual { get; } = new(SquadId.USUAL_FOUR, MoodId.CALM);

    /// <summary>Null for a calm way.</summary>
    public PrizeId? Prize { get; init; }
}

/// <param name="Members">In walking order.</param>
/// <param name="Marks">How dangerous it is, from 0 to 2.</param>
/// <param name="FromTrip">The first trip it can turn up on.</param>
/// <param name="AfterThemes">How many themes the player has to have finished before.</param>
public sealed record SquadDef(
    SquadId Id, IReadOnlyList<HeroClassId> Members, int Marks, int FromTrip = 1, int AfterThemes = 0);

/// <param name="Marks">How dangerous it is, from 0 to 2.</param>
/// <param name="FromTrip">The first trip it can turn up on.</param>
/// <param name="AfterThemes">How many themes the player has to have finished before.</param>
public sealed record MoodDef(MoodId Id, int Marks, int FromTrip = 1, int AfterThemes = 0);
