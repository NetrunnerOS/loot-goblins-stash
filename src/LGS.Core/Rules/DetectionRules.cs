using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum TileLight { DARK, DIM, TORCHLIT }

/// <summary>NONE means out of the hero's view, or behind something solid.</summary>
public enum ViewZone { NONE, PERIPHERAL, CENTER }

public enum Posture { CROUCH, STAND, LIMP }

public enum AlertLevel { CALM, SUSPICIOUS, HUNTING }

/// <summary>
/// PROPOSED hero detection, built around the GDD §11 constants. Each hero has a meter D
/// from 0 to detection.huntThreshold:
/// <c>dD/dt = kVis * K_angle * B_tile * visibility * sight(level) / d^2 - decay</c>.
/// A noise the hero hears raises D to at least detection.audioInterruptMinD.
/// </summary>
public sealed class DetectionRules
{
    private readonly Tuning _tuning;
    private readonly double _suspicion;
    private readonly double _hunt;

    public DetectionRules(Tuning tuning)
    {
        _tuning = tuning;
        _suspicion = tuning.Value("detection.suspicionThreshold");
        _hunt = tuning.Value("detection.huntThreshold");
    }

    public static double Visibility(GoblinVariantDef variant, Posture posture) => posture switch
    {
        Posture.CROUCH => variant.Stance.VisibilityCrouch,
        Posture.STAND => variant.Stance.VisibilityStand,
        Posture.LIMP => variant.Stance.VisibilityLimp,
        _ => throw new ArgumentOutOfRangeException(nameof(posture), posture, null),
    };

    /// <param name="degreesOffFacing">Angle between where the hero faces and the goblin, 0 to 180.</param>
    public ViewZone Zone(double degreesOffFacing)
    {
        RequireNotNegative(degreesOffFacing, nameof(degreesOffFacing));
        return degreesOffFacing <= _tuning.Value("detection.view.centerDegrees") / 2 ? ViewZone.CENTER
            : degreesOffFacing <= _tuning.Value("detection.view.fullDegrees") / 2 ? ViewZone.PERIPHERAL
            : ViewZone.NONE;
    }

    /// <summary>Meter gained per second from sight, before decay.</summary>
    /// <param name="glow">Light the goblin gives off itself, on the scale of B_tile. It only shows where it is darker.</param>
    public double SightPerSecond(
        int heroLevel, ViewZone zone, TileLight light, double visibility, double distanceM, double glow = 0)
    {
        RequireNotNegative(visibility, nameof(visibility));
        RequireNotNegative(distanceM, nameof(distanceM));
        RequireNotNegative(glow, nameof(glow));
        var levelFactor = LevelFactor(heroLevel, "detection.heroLevel.sightBonus");

        var angle = zone switch
        {
            ViewZone.NONE => 0,
            ViewZone.PERIPHERAL => _tuning.Value("detection.kAngle.peripheral"),
            ViewZone.CENTER => _tuning.Value("detection.kAngle.center"),
            _ => throw new ArgumentOutOfRangeException(nameof(zone), zone, null),
        };
        var brightness = Math.Max(glow, _tuning.Value(light switch
        {
            TileLight.DARK => "detection.tileIllumination.dark",
            TileLight.DIM => "detection.tileIllumination.dim",
            TileLight.TORCHLIT => "detection.tileIllumination.torchlit",
            _ => throw new ArgumentOutOfRangeException(nameof(light), light, null),
        }));
        var distance = Math.Max(distanceM, _tuning.Value("detection.minDistanceM"));

        return _tuning.Value("detection.kVis") * levelFactor * angle * brightness * visibility
            / (distance * distance);
    }

    /// <summary>Moves the meter forward in time. Decay always applies, so faint sightings fade.</summary>
    public double Step(double meter, double sightPerSecond, double seconds)
    {
        RequireNotNegative(meter, nameof(meter));
        RequireNotNegative(sightPerSecond, nameof(sightPerSecond));
        RequireNotNegative(seconds, nameof(seconds));

        var change = (sightPerSecond - _tuning.Value("detection.decayPerSecond")) * seconds;
        return Math.Clamp(meter + change, 0, _hunt);
    }

    /// <summary>
    /// <see cref="Step"/> for a hero who is not hunting yet. Once suspicious, the meter climbs no
    /// faster than detection.suspicionClimbPerSecond, so that a goblin has time to react.
    /// Higher levels climb faster, by the same bonus as their sight.
    /// </summary>
    public double StepBeforeHunt(double meter, double sightPerSecond, int heroLevel, double seconds)
    {
        var uncapped = Step(meter, sightPerSecond, seconds);
        var climb = _tuning.Value("detection.suspicionClimbPerSecond")
            * LevelFactor(heroLevel, "detection.heroLevel.sightBonus");
        var gain = sightPerSecond - _tuning.Value("detection.decayPerSecond");
        if (gain <= climb || uncapped <= _suspicion)
        {
            return uncapped;
        }

        var start = Math.Max(meter, _suspicion);
        var secondsSuspicious = seconds - ((start - meter) / gain);
        return Math.Min(start + (climb * secondsSuspicious), _hunt);
    }

    /// <param name="noiseRadiusM">The goblin's R_noise from <see cref="NoiseRules"/>.</param>
    /// <param name="blocked">True when a closed door or wall is in the way.</param>
    public bool Hears(int heroLevel, double noiseRadiusM, double distanceM, bool blocked)
    {
        RequireNotNegative(noiseRadiusM, nameof(noiseRadiusM));
        RequireNotNegative(distanceM, nameof(distanceM));
        var reach = noiseRadiusM * LevelFactor(heroLevel, "detection.heroLevel.hearingBonus");
        var occlusion = _tuning.Value(blocked ? "noise.occlusion.closed" : "noise.occlusion.openAir");

        return noiseRadiusM > 0 && distanceM * occlusion <= reach;
    }

    public double AfterHearing(double meter) => Math.Max(meter, _tuning.Value("detection.audioInterruptMinD"));

    public AlertLevel Alert(double meter) =>
        meter >= _hunt ? AlertLevel.HUNTING
        : meter >= _suspicion ? AlertLevel.SUSPICIOUS
        : AlertLevel.CALM;

    private double LevelFactor(int heroLevel, string bonusKey)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(heroLevel, 1);
        return 1 + (_tuning.Value(bonusKey) * (heroLevel - 1));
    }

    private static void RequireNotNegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, value, "Must be finite and not negative.");
        }
    }
}
