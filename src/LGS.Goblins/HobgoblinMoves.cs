using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;

namespace LGS.Goblins;

/// <summary>What the Hobgoblin's fighting key would do right now.</summary>
public enum StrikeResult
{
    KNOCK_OUT,
    PARRY,

    /// <summary>Only the Hobgoblin fights like this.</summary>
    NOT_THIS_GOBLIN,

    /// <summary>Nobody is close enough.</summary>
    NOBODY,

    /// <summary>He has only just done that.</summary>
    TOO_SOON,
    TOO_TIRED,

    /// <summary>Only the Mage is after him, and it takes a shield to ward off a bolt.</summary>
    NEEDS_SHIELD,

    /// <summary>Only the Vanguard is there, who needs a heavier weapon.</summary>
    NEEDS_CUDGEL,

    /// <summary>This hero has been knocked out on this floor before.</summary>
    ONLY_ONCE,
}

/// <param name="Hero">Who it is about, or null for nobody in particular.</param>
public sealed record StrikeCheck(StrikeResult Result, Hero? Hero = null)
{
    public bool IsPossible => Result is StrikeResult.KNOCK_OUT or StrikeResult.PARRY;
}

/// <summary>
/// PROPOSED: how the Hobgoblin fights, with one key. He knocks out a hero who is not hunting him, and wards off the blows
/// of those who do. A hero whose blow he has parried is off balance, and can be knocked out too. What he holds changes
/// both, see <see cref="HandRules"/>. Each floor and raid has its own.
/// </summary>
public sealed class HobgoblinMoves
{
    // Keeps many small steps from ending just short of a limit.
    private const double Tolerance = 1e-9;

    private readonly Run _run;
    private readonly GoblinOnFloor _goblin;
    private readonly IReadOnlyList<HeroSquad> _squads;
    private readonly Tuning _tuning;
    private readonly HandRules _hands;
    private readonly Action<Hero> _knockedOut;
    private double? _parryLeft;
    private HandGear? _parryGear;

    /// <param name="squads">The floor's own list, so that a squad that comes later counts too.</param>
    /// <param name="knockedOut">Called after each knock-out. Saves the floor.</param>
    internal HobgoblinMoves(Run run, GoblinOnFloor goblin, IReadOnlyList<HeroSquad> squads, Tuning tuning, Action<Hero> knockedOut)
    {
        _run = run;
        _goblin = goblin;
        _squads = squads;
        _tuning = tuning;
        _hands = new HandRules(tuning);
        _knockedOut = knockedOut;
        if (IsHis)
        {
            goblin.Parries = WardOff;
        }
    }

    /// <summary>What he can do with what he holds.</summary>
    public HandGear Gear => _hands.Gear(_run.Sack);

    /// <summary>True while a blow that lands would be warded off.</summary>
    public bool Parrying => _parryLeft is not null;

    /// <summary>Until he can parry again.</summary>
    public double ParrySeconds { get; private set; }

    /// <summary>Until he can knock someone out again.</summary>
    public double KnockOutSeconds { get; private set; }

    /// <summary>Whose blow he warded off during the last step, or null.</summary>
    public Hero? JustParried { get; private set; }

    /// <summary>True for a raised weapon that he would parry by striking now.</summary>
    public bool IsInTime(Hero hero) => IsInTime(hero, Gear);

    /// <summary>What <see cref="Strike"/> would do now, or why it would do nothing.</summary>
    public StrikeCheck Check()
    {
        if (!IsHis)
        {
            return new(StrikeResult.NOT_THIS_GOBLIN);
        }

        if (_run.Hp == 0)
        {
            return new(StrikeResult.NOBODY);
        }

        var gear = Gear;
        var parry = CheckParry(gear);
        var knockOut = CheckKnockOut(gear);

        // A blow that is about to land comes first. The hero he could knock out is still there after it.
        return parry is { Result: StrikeResult.PARRY, Hero: { } hero } && IsInTime(hero, gear) ? parry
            : knockOut.IsPossible ? knockOut
            : parry.Result != StrikeResult.NOBODY ? parry
            : knockOut;
    }

    /// <summary>
    /// Knocks out the nearest hero who does not hunt him, or gets ready to ward off a blow. A parry costs stamina whether a
    /// blow comes or not. Drops any task.
    /// </summary>
    /// <returns>False when he can do neither. Then nothing changes.</returns>
    public bool Strike()
    {
        var gear = Gear;
        switch (Check())
        {
            case { Result: StrikeResult.KNOCK_OUT, Hero: { } hero }:
                _goblin.Interrupt();
                KnockOutSeconds = _tuning.Value("knockOut.everySeconds");
                SquadOf(hero).KnockOut(hero, _goblin.Position, gear.KnockOutSeconds);
                foreach (var squad in _squads.Where(squad => squad != SquadOf(hero)))
                {
                    squad.Hear(_goblin.Position, _tuning.Value("knockOut.noiseM"));
                }

                _knockedOut(hero);
                return true;
            case { Result: StrikeResult.PARRY } when _goblin.Exert(_tuning.Value("parry.stamina")):
                (_parryLeft, _parryGear) = (gear.ParryWindowSeconds, gear);
                ParrySeconds = _tuning.Value("parry.everySeconds");
                return true;
            default:
                return false;
        }
    }

    /// <summary>Call this after the goblin has moved and before the heroes do.</summary>
    internal void Step(double seconds)
    {
        JustParried = null;
        KnockOutSeconds = Math.Max(0, KnockOutSeconds - seconds);
        ParrySeconds = Math.Max(0, ParrySeconds - seconds);
        _parryLeft -= seconds;
        if (_parryLeft < -Tolerance)
        {
            _parryLeft = null;
        }
    }

    private bool IsHis => _goblin.Variant.Id == GoblinVariantId.HOBGOBLIN;

    /// <summary>A blow is about to land. Each parry stops one.</summary>
    private bool WardOff(Hero hero)
    {
        if (!Parrying || !Stops(_parryGear!, hero))
        {
            return false;
        }

        _parryLeft = null;
        JustParried = hero;
        SquadOf(hero).Hurt(hero, IsShooter(hero) ? _parryGear!.BoltDamage : _parryGear!.CutDamage);
        return true;
    }

    private StrikeCheck CheckParry(HandGear gear)
    {
        // Whoever strikes first comes first.
        var hunters = Heroes.Where(IsAboutToHit).OrderBy(hero => hero.RaiseSeconds ?? double.PositiveInfinity).ToArray();
        if (Array.Find(hunters, hero => Stops(gear, hero)) is not { } next)
        {
            return new(hunters.Length > 0 ? StrikeResult.NEEDS_SHIELD : StrikeResult.NOBODY, hunters.FirstOrDefault());
        }

        return new(
            ParrySeconds > Tolerance ? StrikeResult.TOO_SOON
            : _goblin.Stamina.Value < _tuning.Value("parry.stamina") - Tolerance ? StrikeResult.TOO_TIRED
            : StrikeResult.PARRY,
            next);
    }

    private StrikeCheck CheckKnockOut(HandGear gear)
    {
        if (Nearest(hero => SquadOf(hero).CanKnockOut(hero, _goblin.Position, gear.FellsVanguard)) is { } target)
        {
            return new(KnockOutSeconds > Tolerance ? StrikeResult.TOO_SOON : StrikeResult.KNOCK_OUT, target);
        }

        return Nearest(hero => !hero.KnockedOut && !IsHunting(hero) &&
            _goblin.CanSee(hero.Position, _tuning.Value("knockOut.reachM"))) switch
        {
            null => new(StrikeResult.NOBODY),
            { WasKnockedOut: true } hero => new(StrikeResult.ONLY_ONCE, hero),
            { Def.CanBeKnockedOver: false } hero when !gear.FellsVanguard => new(StrikeResult.NEEDS_CUDGEL, hero),
            _ => new(StrikeResult.NOBODY),
        };
    }

    private bool IsInTime(Hero hero, HandGear gear) => Stops(gear, hero) && hero.RaiseSeconds <= gear.ParryWindowSeconds + Tolerance;

    /// <summary>True for a hunter whose weapon is up, or who can reach him.</summary>
    private bool IsAboutToHit(Hero hero) => IsHunting(hero) && !hero.Staggered &&
        (hero.RaiseSeconds is not null || _goblin.CanSee(hero.Position, hero.Def.HitReachM));

    private bool IsHunting(Hero hero) => SquadOf(hero).StateOf(hero) == HeroState.GOBLIN_HUNT;

    private static bool Stops(HandGear gear, Hero hero) => gear.StopsBolts || !IsShooter(hero);

    private static bool IsShooter(Hero hero) => hero.Def.Id == HeroClassId.MAGE;

    private IEnumerable<Hero> Heroes => _squads.SelectMany(squad => squad.Heroes).Where(hero => !hero.Fallen && !hero.Gone);

    private Hero? Nearest(Func<Hero, bool> suits) =>
        Heroes.Where(suits).MinBy(hero => hero.Position.DistanceTo(_goblin.Position));

    private HeroSquad SquadOf(Hero hero) => _squads.First(squad => squad.Heroes.Contains(hero));
}
