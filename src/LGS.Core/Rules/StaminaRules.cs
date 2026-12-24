using LGS.Core.Data;

namespace LGS.Core.Rules;

/// <param name="Value">0 to the maximum.</param>
/// <param name="RestedSeconds">Time since the goblin last sprinted.</param>
/// <param name="WornOut">Ran out, and has not caught its breath yet.</param>
public sealed record Stamina(double Value, double RestedSeconds, bool WornOut);

/// <summary>
/// PROPOSED stamina. Sprinting uses it, faster under a heavier load, and so does a parry. It comes back after a
/// short pause, and slower while walking. A goblin that runs out must recover a little first.
/// </summary>
public sealed class StaminaRules
{
    // Keeps many small steps from ending just short of a limit.
    private const double Tolerance = 1e-9;

    private readonly double _max;
    private readonly double _sprint;
    private readonly double _rest;
    private readonly double _walk;
    private readonly double _delay;
    private readonly double _recovered;

    public StaminaRules(Tuning tuning)
    {
        _max = tuning.Value("stamina.max");
        _sprint = tuning.Value("stamina.sprintPerSecond");
        _rest = tuning.Value("stamina.restPerSecond");
        _walk = tuning.Value("stamina.walkPerSecond");
        _delay = tuning.Value("stamina.delaySeconds");
        _recovered = tuning.Value("stamina.recoveredAt");
    }

    public Stamina Full => new(_max, _delay, false);

    public static bool CanSprint(Stamina stamina, LoadProfile load) => load.CanSprint && !stamina.WornOut;

    /// <param name="stance">What the goblin really did. A goblin that cannot sprint walks instead.</param>
    /// <param name="regenMult">From the goblin variant.</param>
    public Stamina Step(Stamina stamina, double seconds, Stance stance, LoadProfile load, double regenMult)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and not negative.");
        }

        if (stance == Stance.SPRINT)
        {
            var left = stamina.Value - (_sprint * load.StaminaDrainMult * seconds);
            return left <= Tolerance ? new Stamina(0, 0, true) : new Stamina(left, 0, stamina.WornOut);
        }

        var rested = stamina.RestedSeconds + seconds;
        var recovering = Math.Clamp(rested - _delay, 0, seconds);
        var rate = (stance == Stance.WALK ? _walk : _rest) * regenMult;
        var value = Math.Min(_max, stamina.Value + (rate * recovering));
        return new Stamina(value, rested, stamina.WornOut && value < _recovered - Tolerance);
    }

    /// <summary>Takes stamina for a single effort. It keeps coming back in the meantime.</summary>
    /// <returns>Null when there is not enough left.</returns>
    public static Stamina? Spend(Stamina stamina, double amount)
    {
        var left = stamina.Value - amount;
        return left < -Tolerance ? null : left <= Tolerance ? new Stamina(0, 0, true) : stamina with { Value = left };
    }

    /// <summary>Gives some stamina back, whatever the goblin is doing.</summary>
    public Stamina Restore(Stamina stamina, double amount)
    {
        var value = Math.Min(_max, stamina.Value + amount);
        return stamina with { Value = value, WornOut = stamina.WornOut && value < _recovered - Tolerance };
    }
}
