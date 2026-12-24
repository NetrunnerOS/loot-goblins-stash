using Godot;
using LGS.Core.Data;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;

namespace LGS.Game;

/// <summary>Which picture shows the Hobgoblin striking or warding off a blow, for as long as that lasts.</summary>
public sealed class Blows(Tuning tuning)
{
    /// <summary>
    /// In seconds since the key press. The hit counts at once in the rules, so the swing starts halfway, and pictures 0 and 1,
    /// the wind-up, are not used.
    /// </summary>
    private static readonly (double Until, int Number)[] Swing = [(0.05, 2), (0.16, 3), (0.34, 4), (0.48, 5)];

    /// <summary>In seconds since a blow landed on the shield.</summary>
    private static readonly (double Until, int Number)[] Stopped = [(0.18, 2), (0.34, 3), (0.42, 0)];

    /// <summary>How long the shield takes to come up.</summary>
    private const double RaiseSeconds = 0.05;

    /// <summary>He turns to whoever is this close.</summary>
    private const double NearM = 5;

    private readonly double _strikeEvery = tuning.Value("knockOut.everySeconds");
    private readonly double _parryEvery = tuning.Value("parry.everySeconds");
    private double _knockOutLeft;
    private double _parryLeft;
    private double _sinceStopped = double.PositiveInfinity;

    /// <summary>Call this after every step.</summary>
    /// <returns>The hero he has just turned to, or null.</returns>
    public Hero? Step(IGoblinPlay play)
    {
        var moves = play.Moves;
        var started = moves.KnockOutSeconds > _knockOutLeft || moves.ParrySeconds > _parryLeft;
        (_knockOutLeft, _parryLeft) = (moves.KnockOutSeconds, moves.ParrySeconds);
        if (moves.JustParried is { } stopped)
        {
            _sinceStopped = 0;
            return stopped;
        }

        return !started ? null : play.Squads
            .SelectMany(squad => squad.Heroes)
            .Where(hero => !hero.Gone && hero.Position.DistanceTo(play.Goblin.Position) <= NearM)
            .MinBy(hero => hero.Position.DistanceTo(play.Goblin.Position));
    }

    /// <param name="delta">Time since the last picture, in seconds.</param>
    public void Pass(double delta) => _sinceStopped += delta;

    /// <summary>Null when he does neither, or when there are no pictures of it.</summary>
    /// <param name="who">The start of his pictures' keys.</param>
    /// <param name="heading">Where he looks, on the screen.</param>
    /// <param name="between">How far time is between the last two steps, from 0 to 1.</param>
    public string? KeyOf(GameData data, string who, HobgoblinMoves moves, Vector2 heading, float between)
    {
        var late = between * HeadlessRun.TickSeconds;
        var view = BodySprite.FrontOrBack(heading);
        var name = Numbered($"parry.{view}", Stopped, _sinceStopped)
            ?? (moves.Parrying ? $"parry.{view}.{(moves.ParrySeconds > _parryEvery - RaiseSeconds ? 0 : 1)}" : null)
            ?? (moves.KnockOutSeconds > 0 ? Numbered($"sap.{view}", Swing, _strikeEvery - moves.KnockOutSeconds + late) : null);
        return name is not null && data.HasPicture($"{who}.{name}") ? $"{who}.{name}" : null;
    }

    private static string? Numbered(string move, (double Until, int Number)[] pictures, double since)
    {
        foreach (var (until, number) in pictures)
        {
            if (since < until)
            {
                return $"{move}.{number}";
            }
        }

        return null;
    }
}
