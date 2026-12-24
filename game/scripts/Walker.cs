using Godot;
using LGS.Core.Model;
using LGS.Headless;

namespace LGS.Game;

/// <summary>How a body is drawn at one moment, in pixels from where it stands. Feet count in half body widths.</summary>
public readonly record struct Pose(Vector2 Body, Vector2 Head, Vector2 LeftFoot, Vector2 RightFoot)
{
    public static readonly Pose Still = new(Vector2.Zero, Vector2.Zero, new Vector2(-FootAside, 0), new Vector2(FootAside, 0));

    /// <summary>How far each foot stands from the middle.</summary>
    public const float FootAside = 0.45f;
}

/// <summary>
/// Turns someone's steps through the rules into a smooth walk on the screen: it glides between two steps,
/// turns the short way round, and steps in time with the distance walked, so that faster looks faster.
/// </summary>
public sealed class Walker(WorldPoint start, double facing = 0)
{
    /// <summary>One foot lands every so many metres.</summary>
    private const double StepM = 0.9;

    private const float BobPixels = 4;
    private const float LeanPixels = 1.1f;

    /// <summary>In half body widths, forward and back.</summary>
    private const float StrideLength = 0.8f;

    /// <summary>How fast a walk starts and settles again, per second.</summary>
    private const double SettleRate = 14;

    /// <summary>Metres per second. Someone who stops for less than a moment keeps walking on the screen.</summary>
    private const double StandingStill = 1;

    /// <summary>How far to the side, as a share of the way, counts as walking to that side.</summary>
    private const float SideShare = 0.3f;

    private WorldPoint _before = start;
    private WorldPoint _now = start;
    private double _facingBefore = facing;
    private double _facing = facing;
    private double _walked;
    private double _lastM;
    private double _cycles;

    /// <summary>Everyone starts out facing the viewer.</summary>
    private Vector2 _heading = new Vector2(-2, 1).Normalized();

    /// <summary>Metres per second, eased, so that nobody snaps between standing and walking.</summary>
    private double _speed;

    /// <summary>Where it goes, or went last, on the screen.</summary>
    public Vector2 Heading => _heading;

    /// <summary>It keeps its side when it walks straight up or down the screen.</summary>
    public bool FacesRight { get; private set; }

    public bool Moving => _lastM > 0 || _speed > StandingStill;

    /// <summary>How many metres one round of the walking pictures covers.</summary>
    public double CycleM { get; set; } = Gait.Walk.CycleM;

    public void Step(WorldPoint now, double facing = 0)
    {
        (_before, _now) = (_now, now);
        (_facingBefore, _facing) = (_facing, facing);
        _lastM = _before.DistanceTo(now);
        _walked += _lastM;
        _cycles += _lastM / CycleM;
        if (_lastM > 0)
        {
            _heading = (Look.ToScreen(_now) - Look.ToScreen(_before)).Normalized();
            FacesRight = Math.Abs(_heading.X) > SideShare ? _heading.X > 0 : FacesRight;
        }
    }

    /// <summary>Turns toward someone without walking there.</summary>
    public void LookAt(WorldPoint who)
    {
        var way = Look.ToScreen(who) - Look.ToScreen(_now);
        if (way != Vector2.Zero)
        {
            FacesRight = way.X > 0;
            _heading = way.Normalized();
        }
    }

    /// <summary>Call this for every picture.</summary>
    public void Settle(double delta) =>
        _speed += ((_lastM / HeadlessRun.TickSeconds) - _speed) * (1 - Math.Exp(-SettleRate * delta));

    /// <param name="between">How far time is between the last two steps, from 0 to 1.</param>
    public Vector2 At(float between) => Look.ToScreen(_before).Lerp(Look.ToScreen(_now), between);

    /// <summary>In degrees.</summary>
    public double FacingAt(float between) => _facingBefore + (Math.IEEERemainder(_facing - _facingBefore, 360) * between);

    /// <summary>How many rounds of the walking pictures it has walked.</summary>
    public double CyclesAt(float between) => _cycles - (_lastM * (1 - between) / CycleM);

    public Pose PoseAt(float between)
    {
        var effort = (float)Math.Min(1, _speed / 2);
        if (effort < 0.02f)
        {
            return Pose.Still;
        }

        var phase = (_walked - (_lastM * (1 - between))) / StepM * Math.PI;
        var up = new Vector2(0, -(float)Math.Abs(Math.Sin(phase)) * BobPixels * effort);
        var stride = _heading * ((float)Math.Cos(phase) * StrideLength * effort);

        // To the side of where it goes, on a floor seen at an angle.
        var aside = new Vector2(1, 0).Lerp(new Vector2(-_heading.Y, _heading.X / 2), effort) * Pose.FootAside;
        var lean = _heading * ((float)_speed * LeanPixels);
        return new Pose(up, up + lean, stride - aside, aside - stride);
    }
}
