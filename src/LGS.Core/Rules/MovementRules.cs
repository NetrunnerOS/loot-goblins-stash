using LGS.Core.Data;

namespace LGS.Core.Rules;

/// <summary>PROPOSED goblin speeds in metres per second. Load slows every stance alike.</summary>
public sealed class MovementRules
{
    private readonly double _walk;
    private readonly double _sprint;
    private readonly double _crouch;

    public MovementRules(Tuning tuning)
    {
        _walk = tuning.Value("movement.walkMetresPerSecond");
        _sprint = tuning.Value("movement.sprintPct") / 100;
        _crouch = tuning.Value("movement.crouchPct") / 100;
    }

    public double Crouch(LoadProfile load) => Walk(load) * _crouch;

    public double Walk(LoadProfile load) => _walk * load.SpeedPct / 100;

    /// <summary>The same as walking for a goblin too loaded to sprint.</summary>
    public double Sprint(LoadProfile load) => load.CanSprint ? Walk(load) * _sprint : Walk(load);
}
