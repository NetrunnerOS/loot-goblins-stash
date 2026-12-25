using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>PROPOSED: the ways into a floor, how dangerous each is, and what the dangerous ones pay.</summary>
public sealed class WayRules(Tuning tuning)
{
    /// <summary>A way with this many marks or more pays a prize.</summary>
    public const int DangerousMarks = 2;

    /// <summary>A way with more marks than this is too hard to offer.</summary>
    public const int MaxMarks = 3;

    /// <summary>The first trip with ways to choose from.</summary>
    public const int FirstTrip = 2;

    private static readonly HeroClassId[] OneOfEach =
        [HeroClassId.VANGUARD, HeroClassId.ROGUE, HeroClassId.MAGE, HeroClassId.CLERIC];

    public static IReadOnlyList<SquadDef> Squads { get; } =
    [
        new(SquadId.USUAL_FOUR, OneOfEach, 1),
        new(
            SquadId.ROOKIES,
            [HeroClassId.VANGUARD, HeroClassId.ROGUE, HeroClassId.MAGE, HeroClassId.CLERIC, HeroClassId.ROGUE, HeroClassId.VANGUARD],
            0,
            FromTrip: 2),
        new(
            SquadId.TIN_LIDS,
            [HeroClassId.VANGUARD, HeroClassId.VANGUARD, HeroClassId.VANGUARD, HeroClassId.CLERIC],
            0,
            FromTrip: 2,
            AfterThemes: 1),
        new(SquadId.CANDLE_CLUB, [HeroClassId.MAGE, HeroClassId.MAGE, HeroClassId.MAGE, HeroClassId.CLERIC], 1, FromTrip: 2),
        new(SquadId.GOLD_DIGGERS, OneOfEach, 1, FromTrip: 2),
        new(SquadId.QUIET_KNIVES, [HeroClassId.ROGUE, HeroClassId.ROGUE, HeroClassId.ROGUE], 2, FromTrip: 2, AfterThemes: 1),
        new(SquadId.HOUND, [HeroClassId.ROGUE], 2, FromTrip: 2, AfterThemes: 1),
        new(SquadId.VETERANS, OneOfEach, 2, FromTrip: 2, AfterThemes: 2),
    ];

    public static IReadOnlyList<MoodDef> Moods { get; } =
    [
        new(MoodId.CALM, 0),
        new(MoodId.RAT_WARREN, 0, FromTrip: 2),
        new(MoodId.BRIGHT_LIGHTS, 1, FromTrip: 2),
        new(MoodId.HAUL_DAY, 1, FromTrip: 2),
        new(MoodId.SHORT_CANDLE, 1, FromTrip: 2),
        new(MoodId.ECHO, 1, FromTrip: 2, AfterThemes: 1),
        new(MoodId.FLOODED, 1, FromTrip: 2, AfterThemes: 1),
        new(MoodId.FULL_HOUSE, 1, FromTrip: 2, AfterThemes: 1),
        new(MoodId.NO_WAY_HOME, 1, FromTrip: 2, AfterThemes: 2),
        new(MoodId.TWO_PARTIES, 2, FromTrip: 2, AfterThemes: 2),
    ];

    public static SquadDef Of(SquadId squad) => Squads.First(def => def.Id == squad);

    public static MoodDef Of(MoodId mood) => Moods.First(def => def.Id == mood);

    /// <summary>How dangerous a way is: the squad's marks and the mood's together.</summary>
    public static int Marks(Way way) => Of(way.Squad).Marks + Of(way.Mood).Marks;

    /// <summary>
    /// How much of its prize a way pays: a share on top of the floor's gold, tricks to pick from, treasures, Cogs, Heat
    /// that goes, or a share on top of the trip's XP. 0 without a prize.
    /// </summary>
    public double Amount(Way way)
    {
        var big = Marks(way) >= MaxMarks;
        return way.Prize switch
        {
            null => 0,
            PrizeId.RICH_FLOOR => tuning.Value(big ? "prize.richFloor.three" : "prize.richFloor.two"),
            PrizeId.SPARE_TRICK => tuning.Value(big ? "prize.spareTrick.three" : "prize.spareTrick.two"),
            PrizeId.TREASURE => tuning.Value(big ? "prize.treasure.three" : "prize.treasure.two"),
            PrizeId.COGS => tuning.Value(big ? "prize.cogs.three" : "prize.cogs.two"),
            PrizeId.COLD_TRAIL => tuning.Value(big ? "prize.coldTrail.three" : "prize.coldTrail.two"),
            PrizeId.FAME => tuning.Value(big ? "prize.fame.three" : "prize.fame.two"),
            _ => throw new ArgumentOutOfRangeException(nameof(way), way.Prize, null),
        };
    }

    /// <summary>
    /// The two ways to choose from: a calm one without a prize, and then a dangerous one with a prize. They share neither
    /// squad nor mood.
    /// </summary>
    /// <param name="random">A stream of its own for each floor, so that quitting never changes an offer.</param>
    /// <param name="trip">Counted from 1.</param>
    /// <param name="finishedThemes">From 0 to 4.</param>
    /// <param name="last">The squad of the floor before, which does not come again at once. Null for a new game.</param>
    /// <param name="lastFloor">True for a theme's third floor, which can only be left for home.</param>
    /// <param name="prizes">Those the player has a use for.</param>
    public static IReadOnlyList<Way> Offer(
        RandomStream random, int trip, int finishedThemes, SquadId? last, bool lastFloor, IReadOnlyList<PrizeId> prizes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(trip, FirstTrip);
        ArgumentOutOfRangeException.ThrowIfZero(prizes.Count, nameof(prizes));
        var squads = Squads.Where(def => def.Id != last && trip >= def.FromTrip && finishedThemes >= def.AfterThemes).ToArray();
        var moods = Moods.Where(def => trip >= def.FromTrip && finishedThemes >= def.AfterThemes &&
            !(lastFloor && def.Id == MoodId.NO_WAY_HOME)).ToArray();

        // The squad first and then a mood that suits it, so that a squad with few moods turns up as often as the others.
        var danger = Pick(squads, moods, marks => marks is >= DangerousMarks and <= MaxMarks) with
        {
            Prize = prizes[random.Next(0, prizes.Count - 1)],
        };
        var calm = Pick(
            [.. squads.Where(def => def.Id != danger.Squad)],
            [.. moods.Where(def => def.Id != danger.Mood)],
            marks => marks < DangerousMarks);
        return [calm, danger];

        Way Pick(SquadDef[] squads, MoodDef[] moods, Predicate<int> suits)
        {
            var open = squads.Where(squad => moods.Any(mood => suits(squad.Marks + mood.Marks))).ToArray();
            var squad = open[random.Next(0, open.Length - 1)];
            var fitting = moods.Where(mood => suits(squad.Marks + mood.Marks)).ToArray();
            return new Way(squad.Id, fitting[random.Next(0, fitting.Length - 1)].Id);
        }
    }
}
