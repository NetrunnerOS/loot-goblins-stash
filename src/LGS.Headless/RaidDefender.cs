using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;
using LGS.StashRaid;

namespace LGS.Headless;

/// <param name="TimingSeconds">How far off its pulls can be, early or late.</param>
/// <param name="LiveTraps">How many traps it sets at most while the raid runs.</param>
public sealed record DefenderSkill(double TimingSeconds, int LiveTraps)
{
    /// <summary>Catches about one raider in three with a rope.</summary>
    public static readonly DefenderSkill Clumsy = new(3.5, 1);

    /// <summary>Catches more than half of them.</summary>
    public static readonly DefenderSkill Average = new(1.5, 3);

    /// <summary>Catches nearly all of them.</summary>
    public static readonly DefenderSkill Good = new(0.4, 6);
}

/// <summary>
/// A simple test player for raids. It never leaves the wall tunnels: it waits at the next rope that raiders will pass,
/// pulls it when enough of them stand there, and sets new traps while they are busy with the hidden door. It throws
/// nothing. Good for comparing numbers, not for judging how a person would do.
/// </summary>
public sealed class RaidDefender
{
    // Down the shaft, along the tunnel, and beneath each rope.
    private static readonly WorldPoint Corner = new(20, 4);

    private readonly RaidPlay _raid;
    private readonly DefenderSkill _skill;
    private readonly RandomStream _random;
    private readonly bool _onlyGold;
    private readonly double _raiderSpeed;
    private int _set;
    private double? _late;
    private double _waited;

    /// <param name="onlyGold">Never uses parts from the stash.</param>
    public RaidDefender(RaidPlay raid, DefenderSkill skill, Tuning tuning, long seed, bool onlyGold = false)
    {
        _raid = raid;
        _skill = skill;
        _random = new RandomStream(seed, "defender");
        _onlyGold = onlyGold;
        _raiderSpeed = tuning.Value("movement.walkMetresPerSecond") * tuning.Value("hero.routeSpeedPct") / 100;
    }

    /// <summary>Plays to the end.</summary>
    public RaidResult Play()
    {
        for (var tick = 0; _raid.Result is null; tick++)
        {
            if (tick > 1800 * HeadlessRun.TicksPerSecond)
            {
                throw new InvalidOperationException("The raid does not end.");
            }

            _raid.Step(HeadlessRun.TickSeconds, _raid.GoblinIsOut ? GoblinInput.Wait : Decide());
        }

        return _raid.Result;
    }

    private GoblinInput Decide()
    {
        if (_raid.Goblin.Task == GoblinTask.SET_TRAP)
        {
            return GoblinInput.Wait;
        }

        if (Goal is not { } place)
        {
            return GoblinInput.Wait;
        }

        var rope = WorldPoint.MiddleOf(place.Rope);
        if (_raid.AtRope != place || _raid.Goblin.Position.DistanceTo(rope) > 1.5)
        {
            _late = null;
            return Toward(rope);
        }

        if (_raid.Fight.Traps[place.Index] is null)
        {
            Set(place);
        }
        else
        {
            PullInTime(place);
        }

        return GoblinInput.Wait;
    }

    /// <summary>The rope to be at now, or null when there is nothing left to do.</summary>
    private TrapPlace? Goal
    {
        get
        {
            var raiders = _raid.Raiders;
            var ahead = raiders.Heroes.Where(hero => !hero.Fallen && !hero.Gone).Select(hero => hero.Position.X).DefaultIfEmpty(0).ToArray();
            var reach = 3.5;
            var goesOut = raiders.Activity is HeroState.EXTRACT or HeroState.PANIC;
            var canSet = _set < _skill.LiveTraps;
            if (raiders.Activity == HeroState.BREAK_IN)
            {
                // Two of them stand under the last trap until the door gives way. After that, get ready for the way out.
                var last = _raid.Places[^1];
                return HasRopeAt(last) || (canSet && Choose(last) is not null)
                    ? last
                    : canSet ? _raid.Places.Reverse().FirstOrDefault(IsEmpty) : null;
            }

            var isInHoard = raiders.DoorBroken && !goesOut;
            TrapPlace[] toPass = goesOut || isInHoard
                ? [.. _raid.Places.Reverse().Where(place => isInHoard || ahead.Max() > place.At.X - reach)]
                : [.. _raid.Places.Where(place => raiders.Activity == HeroState.LOOT ? place.Zone == RaidZone.FALSE_VAULT : ahead.Min() < place.At.X + reach)];
            return (isInHoard || raiders.Activity == HeroState.LOOT) && canSet && toPass.FirstOrDefault(IsEmpty) is { } empty
                ? empty
                : toPass.FirstOrDefault(HasRopeAt);
        }
    }

    private bool HasRopeAt(TrapPlace place) => _raid.Fight.Traps[place.Index] is { } trap && RaidRules.HasRope(trap.Kind);

    private bool IsEmpty(TrapPlace place) => _raid.Fight.Traps[place.Index] is null && Choose(place) is not null;

    private void Set(TrapPlace place)
    {
        if (Choose(place) is { } choice && _raid.SetTrap(choice.Kind, choice.WithGold) == TrapResult.OK)
        {
            _set++;
        }
    }

    /// <summary>The first trap it can pay for, with a part if it has one.</summary>
    private (RaidTrapKind Kind, bool WithGold)? Choose(TrapPlace place)
    {
        RaidTrapKind[] kinds = place.Zone == RaidZone.MUD_CHUTE
            ? [RaidTrapKind.CRISPY_BOOTLEG, RaidTrapKind.OOZE_GRATE]
            : [RaidTrapKind.ROOK_NEST_CHANDELIER];
        foreach (var withGold in _onlyGold ? [true] : new[] { false, true })
        {
            foreach (var kind in kinds)
            {
                if (_raid.CanSet(place, kind, withGold) == TrapResult.OK)
                {
                    return (kind, withGold);
                }
            }
        }

        return null;
    }

    /// <summary>Pulls when the middle of the line walks through, or once two of them stand there. Its hand is a little early or late.</summary>
    private void PullInTime(TrapPlace place)
    {
        if (_late is null)
        {
            (_late, _waited) = (((_random.NextDouble() * 2) - 1) * _skill.TimingSeconds, 0);
        }

        var activity = _raid.Raiders.Activity;
        var up = _raid.Raiders.Heroes.Where(hero => !hero.Fallen && !hero.Gone).ToArray();
        bool isTime;
        if (activity is HeroState.DELVE or HeroState.EXTRACT or HeroState.PANIC)
        {
            var past = (up.Average(hero => hero.Position.X) - place.At.X) / _raiderSpeed;
            isTime = (activity == HeroState.DELVE ? past : -past) >= _late;
        }
        else
        {
            _waited += _raid.InTrap(place).Count >= 2 ? HeadlessRun.TickSeconds : 0;
            isTime = _waited > Math.Abs(_late.Value);
        }

        if (isTime)
        {
            _raid.PullRope();
            _late = null;
        }
    }

    private GoblinInput Toward(WorldPoint rope)
    {
        var at = _raid.Goblin.Position;

        // The chute's ropes hang in the shaft, the others along the tunnel.
        var inShaft = at.Y > Corner.Y + 1;
        var next = (inShaft && rope.X > Corner.X + 3) || (!inShaft && rope.X < Corner.X + 3 && at.X > Corner.X + 0.5) ? Corner : rope;
        return new GoblinInput(next.X - at.X, next.Y - at.Y, Stance.SPRINT);
    }
}
