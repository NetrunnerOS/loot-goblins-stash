using LGS.Core.Model;
using LGS.HeroAI;

namespace LGS.Goblins;

/// <summary>What a bribed monster does.</summary>
public enum MonsterDeal
{
    /// <summary>Orcs hold up heroes who come into their room.</summary>
    GUARD,

    /// <summary>Skeletons leave the goblin alone.</summary>
    IGNORE,

    /// <summary>Skeletons, orcs or the Tax-Custodian go and fight the heroes.</summary>
    ATTACK_HEROES,

    /// <summary>A trapsmith lays a trap for a hero where the goblin stands.</summary>
    TRAP,

    /// <summary>The ooze raises one item's condition by a step.</summary>
    IMPROVE,

    /// <summary>Vespera hands over a silk wrap.</summary>
    SILK_WRAP,

    /// <summary>Murk takes loot home, where getting caught cannot lose it.</summary>
    FERRY,

    /// <summary>The Rooks hand over a rare gem.</summary>
    GEM,

    /// <summary>The Hex-Weaver lifts one item's curse.</summary>
    LIFT_CURSE,
}

public enum BribeResult
{
    OK,
    TOO_FAR,

    /// <summary>It has made its deal for this floor, or is busy or beaten.</summary>
    NO_DEAL,

    /// <summary>It does not want this item, or a curse keeps the item in the sack.</summary>
    NOT_ACCEPTED,
    CANNOT_AFFORD,

    /// <summary>The deal would do nothing for the chosen items.</summary>
    NO_USE,
}

/// <summary>One group of ordinary monsters, or a lair's owner.</summary>
public sealed class Monster
{
    private Queue<WorldPoint> _path = new();
    private GridPoint? _goal;

    internal Monster(DenizenDef def, int room, WorldPoint home)
    {
        Def = def;
        Room = room;
        Home = home;
        Position = home;
        Anchor = home;
    }

    public DenizenDef Def { get; }

    public int Room { get; }

    public WorldPoint Home { get; }

    public WorldPoint Position { get; private set; }

    public MonsterMood Mood { get; private set; }

    /// <summary>It makes one deal per floor, and then leaves the goblin alone.</summary>
    public bool Bribed { get; internal set; }

    /// <summary>Its guard lasts longer, because it was fed the Alchemist's stew.</summary>
    public bool LongGuard { get; internal set; }

    /// <summary>Time in this mood. For calm orcs, how long the goblin has kept them waiting for the toll.</summary>
    public double Seconds { get; internal set; }

    /// <summary>Blinded, stuck or stunned: it stands there and does nothing.</summary>
    public bool Stunned => StunSeconds > 0;

    internal double StunSeconds { get; set; }

    /// <summary>The hero it goes for first, by the name that hazards use too, or null for whoever is nearest.</summary>
    public string? Prey { get; internal set; }

    internal WorldPoint Anchor { get; private set; }

    internal double NextHitSeconds { get; set; }

    internal void Turn(MonsterMood mood, WorldPoint? anchor = null)
    {
        Mood = mood;
        Seconds = 0;
        NextHitSeconds = 0;
        Anchor = anchor ?? Position;
    }

    internal void Walk(HeroMap map, WorldPoint goal, double metres)
    {
        if (_goal != goal.Tile)
        {
            _goal = goal.Tile;
            _path = HeroMap.WithoutStepBack(Position, map.FindPath(Position, goal));
        }

        while (metres > 0 && _path.TryPeek(out var next))
        {
            var distance = Position.DistanceTo(next);
            Position = Position.Toward(next, metres);
            if (distance > metres)
            {
                return;
            }

            metres -= distance;
            _path.Dequeue();
        }
    }

    internal MonsterSnapshot Snapshot() => new(Mood, Position, Bribed)
    {
        Anchor = Anchor, Seconds = Seconds, NextHitSeconds = NextHitSeconds, LongGuard = LongGuard, StunSeconds = StunSeconds,
        Prey = Prey,
    };

    internal void Restore(MonsterSnapshot saved)
    {
        (Mood, Position, Bribed) = (saved.Mood, saved.Position, saved.Bribed);
        (Anchor, Seconds, NextHitSeconds) = (saved.Anchor, saved.Seconds, saved.NextHitSeconds);
        (LongGuard, StunSeconds, Prey) = (saved.LongGuard, saved.StunSeconds, saved.Prey);
    }
}
