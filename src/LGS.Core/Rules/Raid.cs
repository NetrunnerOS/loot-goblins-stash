using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>
/// A raid on the stash. <see cref="Campaign"/> starts it, sets its traps and ends it. What happens in between comes
/// from the raid simulation, which saves it here.
/// </summary>
public sealed class Raid
{
    private readonly RaidState _start;
    private readonly Action _changed;

    internal Raid(RaidState state, Run defender, Action changed)
    {
        _start = state;
        _changed = changed;
        Defender = defender;
        Fight = state.Fight;
    }

    /// <summary>For every roll in the raid, so that loading a save never rolls one again.</summary>
    public long Seed => _start.Seed;

    /// <summary>The raiders' level.</summary>
    public int Level => _start.Level;

    /// <summary>What the stash was worth when the raid began, without the lockbox.</summary>
    public int WorthGP => _start.WorthGP;

    /// <summary>The bait that sends the raiders home happy. Only show the player <see cref="RaidRules.WantsRange"/>.</summary>
    public int WantsGP => _start.WantsGP;

    /// <summary>Ids of stash items in the lockbox.</summary>
    public IReadOnlyList<string> Locked => _start.Locked;

    public int LockedGold => _start.LockedGold;

    /// <summary>The goblin and its sack. With no health left it is out for the rest of the raid.</summary>
    public Run Defender { get; }

    public RaidFight Fight { get; private set; }

    /// <summary>Saves how the raid is going, so that quitting cannot start it over.</summary>
    public void Keep(RaidFight fight, FloorState burrow)
    {
        Fight = fight;
        Defender.KeepFloor(burrow);
    }

    public void HurtDefender(int damage)
    {
        Defender.Hurt(damage);
        _changed();
    }

    internal void Arm(RaidFight fight) => Fight = fight;

    internal RaidState ToState() => _start with { Defender = Defender.ToState(), Fight = Fight };
}
