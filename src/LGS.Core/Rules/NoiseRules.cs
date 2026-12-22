using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum Stance { STILL, CROUCH, WALK, SPRINT }

/// <summary>
/// PROPOSED acoustic radius, built around the GDD §6 constants:
/// <c>R_noise = (load base + variant bonus + clinkCoefficient * total clink
/// + unpaddedContactCoefficient * unpadded contacts) * stance</c>.
/// Walls and doors (M_occlusion) belong to hero detection, not to this radius.
/// </summary>
public sealed class NoiseRules
{
    private readonly double _clinkCoefficient;
    private readonly double _contactCoefficient;
    private readonly double _still;
    private readonly double _walk;
    private readonly double _sprint;

    public NoiseRules(Tuning tuning)
    {
        _clinkCoefficient = tuning.Value("noise.clinkCoefficient");
        _contactCoefficient = tuning.Value("noise.unpaddedContactCoefficient");
        _still = tuning.Value("noise.stance.still");
        _walk = tuning.Value("noise.stance.walk");
        _sprint = tuning.Value("noise.stance.sprint");
    }

    /// <summary>Noise radius in metres. The crouch multiplier comes from the goblin variant.</summary>
    public double RadiusM(LoadProfile load, SackContactReport sack, GoblinVariantDef variant, Stance stance)
    {
        var multiplier = stance switch
        {
            Stance.STILL => _still,
            Stance.CROUCH => variant.Stance.CrouchNoiseMult,
            Stance.WALK => _walk,
            Stance.SPRINT => _sprint,
            _ => throw new ArgumentOutOfRangeException(nameof(stance), stance, null),
        };

        return multiplier * (load.BaseNoiseM + variant.BaseNoiseBonusM
            + (_clinkCoefficient * sack.TotalClink)
            + (_contactCoefficient * sack.UnpaddedContacts.Count));
    }
}
