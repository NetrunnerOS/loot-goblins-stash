using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>
/// What squads, moods and prizes are called and do, in words for the player: one short line for the card of a way, and
/// the details for its hint. The numbers come from the game's own data.
/// </summary>
public sealed class WayText(Tuning tuning)
{
    private readonly WayRules _rules = new(tuning);

    public static string PictureOf(MoodId mood) => $"ui.mood.{Key(mood.ToString())}";

    public static string PictureOf(PrizeId prize) => $"ui.prize.{Key(prize.ToString())}";

    /// <summary>One head for each hero, in walking order.</summary>
    public static IEnumerable<string> HeadsOf(SquadId squad) => squad == SquadId.HOUND
        ? ["ui.head.hound"]
        : WayRules.Of(squad).Members.Select(member => $"ui.head.{Key(member.ToString())}");

    public static string Name(SquadId squad) => squad switch
    {
        SquadId.ROOKIES => "Rookies",
        SquadId.TIN_LIDS => "Tin Lids",
        SquadId.CANDLE_CLUB => "Candle Club",
        SquadId.GOLD_DIGGERS => "Gold Diggers",
        SquadId.QUIET_KNIVES => "Quiet Knives",
        SquadId.HOUND => "The Hound",
        SquadId.VETERANS => "Veterans",
        _ => "The Usual Four",
    };

    public string Short(SquadId squad) => squad switch
    {
        SquadId.ROOKIES => $"Weak. If {(N("squad.rookies.panicFallen") == 1 ? "one falls" : $"{Of("squad.rookies.panicFallen")} fall")}, they all run.",
        SquadId.TIN_LIDS => "Tough, but no light.",
        SquadId.CANDLE_CLUB => "Three bright lights.",
        SquadId.GOLD_DIGGERS => "Fast, and they grab more loot.",
        SquadId.QUIET_KNIVES => "They hear everything.",
        SquadId.HOUND => "He always finds you. Slowly.",
        SquadId.VETERANS => $"{Of("squad.veterans.levels")} levels higher.",
        _ => "One of each.",
    };

    public string Of(SquadId squad) => squad switch
    {
        SquadId.ROOKIES =>
            $"Six heroes with {Share("squad.rookies.healthMult")} of the usual health. Once {(N("squad.rookies.panicFallen") == 1 ? "the first of them falls" : $"{Of("squad.rookies.panicFallen")} have fallen")}, all the others run.",
        SquadId.TIN_LIDS => "Three Vanguards and a Cleric. Nothing knocks a Vanguard over, but none of them carries a light.",
        SquadId.CANDLE_CLUB => $"Three Mages and a Cleric, {Of("squad.candleClub.levels")} level higher. Every Mage carries a light.",
        SquadId.GOLD_DIGGERS =>
            $"One hero of each class. They walk {More("squad.goldDiggers.speedMult")} faster and take up to {Of("squad.goldDiggers.itemsPerRoom")} things from every room, so be there first.",
        SquadId.QUIET_KNIVES =>
            $"Three Rogues in the dark, {Of("squad.quietKnives.spacingM")} m apart. They hear you from {Of("squad.quietKnives.hearingMult")} times as far, and walk past monsters.",
        SquadId.HOUND =>
            $"One Rogue. After {Clock("squad.hound.knownSeconds")} he always knows where you are. You walk faster than he does, and he can't follow you into tunnels. " +
            "Being followed doesn't count as being hunted until he hits you.",
        SquadId.VETERANS => $"One hero of each class, {Of("squad.veterans.levels")} levels higher than others on this floor.",
        _ => "One hero of each class: Vanguard, Rogue, Mage and Cleric.",
    };

    public static string Name(MoodId mood) => mood switch
    {
        MoodId.RAT_WARREN => "Rat Warren",
        MoodId.BRIGHT_LIGHTS => "Bright Lights",
        MoodId.HAUL_DAY => "Haul Day",
        MoodId.SHORT_CANDLE => "Short Candle",
        MoodId.ECHO => "Echo",
        MoodId.FLOODED => "Flooded",
        MoodId.FULL_HOUSE => "Full House",
        MoodId.NO_WAY_HOME => "No Way Home",
        MoodId.TWO_PARTIES => "Two Parties",
        _ => "Calm",
    };

    public string Short(MoodId mood) => mood switch
    {
        MoodId.RAT_WARREN => $"{Of("mood.ratWarren.dens")} dens hold {Share("mood.ratWarren.lootShare")} of the gold.",
        MoodId.BRIGHT_LIGHTS => "Every room is lit.",
        MoodId.HAUL_DAY => $"{Share("mood.haulDay.campShare")} of the gold is in their camp.",
        MoodId.SHORT_CANDLE => $"Overtime after {Clock("mood.shortCandle.overtimeSeconds")}.",
        MoodId.ECHO => $"You are heard {More("mood.echo.noiseMult")} further.",
        MoodId.FLOODED => "Slow corridors, dry tunnels.",
        MoodId.FULL_HOUSE => "More monsters.",
        MoodId.NO_WAY_HOME => "The dumbwaiter is broken.",
        MoodId.TWO_PARTIES => "A second squad, behind you.",
        _ => "Nothing odd.",
    };

    public string Of(MoodId mood) => mood switch
    {
        MoodId.RAT_WARREN => $"There are {Of("mood.ratWarren.dens")} dens, and {Share("mood.ratWarren.lootShare")} of the floor's gold is in them. Heroes never go in there.",
        MoodId.BRIGHT_LIGHTS => "Main rooms and side rooms are lit, so heroes see you from afar. Corridors, dens and tunnels are as dark as ever.",
        MoodId.HAUL_DAY => $"The heroes have already carried {Share("mood.haulDay.campShare")} of the loot to their camp. Take it all at once, if you dare.",
        MoodId.SHORT_CANDLE =>
            $"The squad that searches every room comes after {Clock("mood.shortCandle.overtimeSeconds")} instead of {Clock("floor.overtimeSeconds")}.",
        MoodId.ECHO => $"Everything you do is heard {More("mood.echo.noiseMult")} further away.",
        MoodId.FLOODED => $"Everyone is {Share("mood.flooded.speedMult")} as fast in the corridors, heroes and monsters too. Tunnels and rooms are dry.",
        MoodId.FULL_HOUSE => $"Monsters in up to {Of("mood.fullHouse.groups")} rooms. They give more to steal, and to bribe.",
        MoodId.NO_WAY_HOME => "The dumbwaiter is broken, so the only way out is down. You can go home from the next floor.",
        MoodId.TWO_PARTIES => $"After {Clock("mood.twoParties.seconds")}, one more squad of four comes in where you did.",
        _ => "A floor like any other.",
    };

    public static string Name(PrizeId prize) => prize switch
    {
        PrizeId.RICH_FLOOR => "Rich floor",
        PrizeId.SPARE_TRICK => "Spare trick",
        PrizeId.TREASURE => "Treasure",
        PrizeId.COGS => "Cogs",
        PrizeId.COLD_TRAIL => "Cold trail",
        _ => "Fame",
    };

    /// <summary>One line on the prize of a way. Empty without one.</summary>
    public string Prize(Way way)
    {
        var amount = _rules.Amount(way);
        return way.Prize switch
        {
            null => "",
            PrizeId.RICH_FLOOR => amount >= 1 ? $"{1 + amount:0.#} times the gold." : $"{amount:0%} more gold.",
            PrizeId.SPARE_TRICK => amount > TrickRules.Offered ? $"One more trick, from {amount:0}." : "One more trick.",
            PrizeId.TREASURE => amount == 1 ? "In a chest, marked for you." : $"{amount:0} chests, marked for you.",
            PrizeId.COGS => $"{amount:0} Cogs.",
            PrizeId.COLD_TRAIL => $"{amount:0} less Heat.",
            _ => $"{amount:0%} more XP.",
        };
    }

    /// <summary>When and how a prize is paid.</summary>
    public string PrizeOf(Way way)
    {
        var amount = _rules.Amount(way);
        return way.Prize switch
        {
            null => "Only the dangerous way pays a prize.",
            PrizeId.RICH_FLOOR => $"There is {amount:0%} more gold on this floor.",
            PrizeId.SPARE_TRICK => $"At the next stairs you pick one more trick, from {amount:0}. You lose it if you go home from this floor.",
            PrizeId.TREASURE => $"{(amount == 1 ? "A treasure that does something lies" : $"{amount:0} treasures that do something lie")} in a side room. An arrow shows you where.",
            PrizeId.COGS => $"{amount:0} Cogs, once you leave this floor on your feet. They are yours even if you are caught later.",
            PrizeId.COLD_TRAIL => $"{amount:0} less Heat once you are home, if you left this floor on your feet.",
            _ => $"{amount:0%} more XP for the whole trip once you are home, if you left this floor on your feet.",
        };
    }

    /// <summary>What a floor has paid by the time the goblin stands at the next stairs. Empty when there is nothing to tell.</summary>
    public string Paid(Way way)
    {
        var amount = _rules.Amount(way);
        return way.Prize switch
        {
            PrizeId.SPARE_TRICK => "Spare trick: pick two!",
            PrizeId.COGS => $"+{amount:0} Cogs, yours for good.",
            PrizeId.COLD_TRAIL => $"{amount:0} less Heat, once you are home.",
            PrizeId.FAME => $"{amount:0%} more XP, once you are home.",
            _ => "",
        };
    }

    private static string Key(string id) => id.ToLowerInvariant().Replace('_', '-');

    private double N(string key) => tuning.Value(key);

    private string Of(string key) => $"{N(key):0.#}";

    private string More(string key) => $"{N(key) - 1:0%}";

    private string Share(string key) => N(key) == 0.5 ? "half" : $"{N(key):0%}";

    private string Clock(string key)
    {
        var seconds = (int)N(key);
        return seconds < 60 ? $"{seconds} s" : seconds == 60 ? "a minute" : $"{seconds / 60}:{seconds % 60:00}";
    }
}
