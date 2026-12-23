using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// PROPOSED: supplies that the goblin throws, lays or puts on another item, and what they leave on the floor. That
/// takes no time, so it also works while running. Food and drinks go through <see cref="GoblinOnFloor.Consume"/>.
/// Each floor has its own.
/// </summary>
public sealed class Supplies
{
    /// <summary>How closely a line of sight is checked for smoke.</summary>
    private const double SmokeStepM = 0.5;

    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly GoblinOnFloor _goblin;
    private readonly IReadOnlyList<HeroSquad> _squads;
    private readonly MonstersOnFloor _monsters;
    private readonly Tuning _tuning;
    private readonly Action<FloorNoise> _hear;
    private readonly Action _changed;
    private readonly List<FloorHazard> _hazards;

    /// <param name="squads">The floor's own list, so that a squad that comes later counts too.</param>
    /// <param name="hear">Passes a noise on to the heroes.</param>
    /// <param name="changed">Saves the floor.</param>
    internal Supplies(
        Run run,
        RunFloor floor,
        GoblinOnFloor goblin,
        IReadOnlyList<HeroSquad> squads,
        MonstersOnFloor monsters,
        Tuning tuning,
        Action<FloorNoise> hear,
        Action changed)
    {
        _run = run;
        _floor = floor;
        _goblin = goblin;
        _squads = squads;
        _monsters = monsters;
        _tuning = tuning;
        _hear = hear;
        _changed = changed;
        _hazards = [.. run.FloorNow?.Hazards ?? []];
        _goblin.IsHiddenFrom = HidesFrom;
        SpreadStench();
    }

    /// <summary>What lies or hangs on the floor.</summary>
    public IReadOnlyList<FloorHazard> Hazards => _hazards.AsReadOnly();

    /// <summary>Goes up when something on the floor has caught someone.</summary>
    internal int Changes { get; private set; }

    /// <summary>True for supplies that <see cref="Use"/> throws or lays.</summary>
    public static bool IsThrown(string defId) => defId is SupplyIds.FlashEgg or SupplyIds.DecoyCracker or
        SupplyIds.HolyWater || HazardFrom(defId) is not null;

    /// <summary>True for supplies that <see cref="UseOn"/> puts on another item in the sack.</summary>
    public static bool IsPutOn(string defId) =>
        defId is SupplyIds.MuffleWax or SupplyIds.SilkWrap or SupplyIds.HolyWater;

    /// <summary>What a thrown or laid supply leaves on the floor, or null when it leaves nothing.</summary>
    public static HazardKind? HazardFrom(string defId) => defId switch
    {
        SupplyIds.SmokeBomb => HazardKind.SMOKE,
        SupplyIds.StenchGourd => HazardKind.STENCH,
        SupplyIds.BatGrease => HazardKind.GREASE,
        SupplyIds.TarBladder => HazardKind.TAR,
        SupplyIds.PianoWire => HazardKind.WIRE,
        _ => null,
    };

    public double RadiusM(HazardKind kind) => _tuning.Value(kind switch
    {
        HazardKind.SMOKE => "use.smoke.radiusM",
        HazardKind.STENCH => "use.stench.radiusM",
        HazardKind.GREASE => "use.grease.radiusM",
        HazardKind.TAR => "use.tar.radiusM",
        _ => "use.wire.radiusM",
    });

    /// <summary>Where something thrown at a spot comes down: as far as the goblin can throw, and in front of any wall.</summary>
    public WorldPoint LandingSpot(WorldPoint aim) =>
        _goblin.Map.LastOpenSpot(_goblin.Position, _goblin.Position.Toward(aim, _tuning.Value("use.throwM")));

    /// <summary>True when a spot is close enough to a hazard, with nothing solid in between.</summary>
    public bool Covers(FloorHazard hazard, WorldPoint spot) =>
        hazard.At.DistanceTo(spot) <= RadiusM(hazard.Kind) && _goblin.Map.CanSee(hazard.At, spot);

    /// <summary>
    /// Throws a carried supply at a spot, or lays it at the goblin's feet. It is used up, whether it hits anyone or
    /// not. Drops any task.
    /// </summary>
    /// <returns>False when the item cannot be thrown or laid, or it is too soon after the last one.</returns>
    public bool Use(string instanceId, WorldPoint aim)
    {
        if (!double.IsFinite(aim.X) || !double.IsFinite(aim.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(aim), aim, "Must be finite.");
        }

        if (Carried(instanceId) is not { } id || !IsThrown(id) || !_goblin.StartUse())
        {
            return false;
        }

        _run.Use(instanceId);
        var spot = LandingSpot(aim);
        switch (id)
        {
            case SupplyIds.FlashEgg:
                Flash(_goblin.Position.DirectionTo(aim));
                break;
            case SupplyIds.DecoyCracker:
                _hear(new FloorNoise(spot, _tuning.Value("use.decoy.noiseM")));
                break;
            case SupplyIds.HolyWater:
                Splash(spot);
                break;
            default:
                Leave(HazardFrom(id)!.Value, spot);
                break;
        }

        _changed();
        return true;
    }

    /// <summary>True when a carried supply would do something to another carried item.</summary>
    public bool CanUseOn(string instanceId, string targetId) =>
        _run.CanWrap(instanceId, targetId) || _run.CanCalmCurse(instanceId, targetId);

    /// <summary>
    /// Uses up a wrap to silence another item until it comes home, or Holy Water to put its curse to sleep. Drops any task.
    /// </summary>
    /// <returns>False when that would do nothing, or it is too soon after the last supply.</returns>
    public bool UseOn(string instanceId, string targetId) => CanUseOn(instanceId, targetId) && _goblin.StartUse() &&
        (_run.Wrap(instanceId, targetId) || _run.CalmCurse(instanceId, targetId, _tuning.Value("use.holy.curseSleepSeconds")));

    /// <summary>Call this after the goblin has moved and before the heroes and monsters do.</summary>
    internal void Step(double seconds)
    {
        for (var i = _hazards.Count - 1; i >= 0; i--)
        {
            var hazard = Catch(_hazards[i]);
            hazard = hazard with { SecondsLeft = hazard.SecondsLeft is { } left ? Math.Round(left - seconds, 6) : null };
            _hazards[i] = hazard;

            // A wire is gone once it has tripped someone.
            if (hazard.SecondsLeft <= 0 || (hazard.Kind == HazardKind.WIRE && hazard.Caught.Count > 0))
            {
                _hazards.RemoveAt(i);
            }
        }

        SpreadStench();
    }

    /// <summary>True when smoke is somewhere between a spot and the goblin.</summary>
    private bool HidesFrom(WorldPoint eye) => _hazards.Exists(hazard =>
    {
        if (hazard.Kind != HazardKind.SMOKE)
        {
            return false;
        }

        var steps = Math.Max(1, (int)Math.Ceiling(eye.DistanceTo(_goblin.Position) / SmokeStepM));
        return Enumerable.Range(0, steps + 1).Any(step => Covers(hazard, new WorldPoint(
            eye.X + ((_goblin.Position.X - eye.X) * step / steps), eye.Y + ((_goblin.Position.Y - eye.Y) * step / steps))));
    });

    private void Flash(double degrees)
    {
        var (range, cone) = (_tuning.Value("use.flash.rangeM"), _tuning.Value("use.flash.coneDegrees"));
        var seconds = _tuning.Value("use.flash.blindSeconds");
        foreach (var (squad, hero, _) in HeroesUp.Where(entry => IsInFlash(entry.Hero.Position)))
        {
            squad.Blind(hero, seconds);
        }

        foreach (var monster in _monsters.All.Where(monster =>
            monster.Mood == MonsterMood.ANGRY && IsInFlash(monster.Position)))
        {
            _monsters.Stun(monster, seconds);
        }

        _hear(new FloorNoise(_goblin.Position, _tuning.Value("use.flash.noiseM")));

        bool IsInFlash(WorldPoint spot) => _goblin.CanSee(spot, range) &&
            Math.Abs(Math.IEEERemainder(_goblin.Position.DirectionTo(spot) - degrees, 360)) <= cone / 2;
    }

    private void Splash(WorldPoint spot)
    {
        foreach (var monster in _monsters.All.Where(monster => monster.Def.Id == DenizenId.SKELETON_CREW &&
            monster.Mood is MonsterMood.CALM or MonsterMood.ANGRY &&
            monster.Position.DistanceTo(spot) <= _tuning.Value("use.holy.radiusM") &&
            _goblin.Map.CanSee(spot, monster.Position)))
        {
            _monsters.Stun(monster, _tuning.Value("use.holy.stunSeconds"));
        }
    }

    private void Leave(HazardKind kind, WorldPoint spot) => _hazards.Add(kind switch
    {
        HazardKind.WIRE => new FloorHazard(kind, _goblin.Position, null),
        HazardKind.SMOKE => new FloorHazard(kind, spot, _tuning.Value("use.smoke.seconds")),
        HazardKind.STENCH => new FloorHazard(kind, spot, _tuning.Value("use.stench.seconds")),
        HazardKind.GREASE => new FloorHazard(kind, spot, _tuning.Value("use.grease.seconds")),
        _ => new FloorHazard(kind, spot, _tuning.Value("use.tar.seconds")),
    });

    /// <summary>Trips or holds everyone new in it. A wire only trips the first one.</summary>
    private FloorHazard Catch(FloorHazard hazard)
    {
        if (hazard.Kind is HazardKind.SMOKE or HazardKind.STENCH)
        {
            return hazard;
        }

        var caught = new List<string>(hazard.Caught);
        foreach (var (squad, hero, name) in HeroesUp.Where(entry =>
            !caught.Contains(entry.Name) && Covers(hazard, entry.Hero.Position)))
        {
            switch (hazard.Kind)
            {
                case HazardKind.TAR:
                    squad.Hold(hero, _tuning.Value("use.tar.holdSeconds"));
                    break;
                case HazardKind.GREASE when hero.Def.CanBeKnockedOver && squad.IsRunning(hero):
                    squad.Trip(hero, _tuning.Value("use.grease.fallSeconds"));
                    break;
                case HazardKind.WIRE when hero.Def.CanBeKnockedOver && caught.Count == 0:
                    squad.Trip(hero, _tuning.Value("use.wire.fallSeconds"));
                    break;
                default:
                    continue;
            }

            caught.Add(name);
        }

        if (hazard.Kind != HazardKind.WIRE)
        {
            foreach (var (monster, name) in _monsters.All.Select((monster, index) => (monster, $"monster{index}")).Where(entry =>
                entry.monster.Mood == MonsterMood.ANGRY && !caught.Contains(entry.Item2) && Covers(hazard, entry.monster.Position)))
            {
                _monsters.Stun(
                    monster, _tuning.Value(hazard.Kind == HazardKind.TAR ? "use.tar.holdSeconds" : "use.grease.fallSeconds"));
                caught.Add(name);
            }
        }

        if (caught.Count == hazard.Caught.Count)
        {
            return hazard;
        }

        Changes++;
        return hazard with { Caught = caught };
    }

    private void SpreadStench()
    {
        FloorHazard[] stenches = [.. _hazards.Where(hazard => hazard.Kind == HazardKind.STENCH)];
        _goblin.InStench = Array.Exists(stenches, stench => Covers(stench, _goblin.Position));
        foreach (var squad in _squads)
        {
            squad.CampStinks = stenches.Length > 0 && squad.CampingIn is { } room &&
                _floor.Dungeon.Rooms[room].Floor.Any(tile =>
                    Array.Exists(stenches, stench => Covers(stench, WorldPoint.MiddleOf(tile))));
        }
    }

    private IEnumerable<(HeroSquad Squad, Hero Hero, string Name)> HeroesUp => _squads.SelectMany((squad, index) => squad.Heroes
        .Where(hero => !hero.Fallen && !hero.Gone)
        .Select(hero => (squad, hero, $"hero{index}.{hero.Def.Id}")));

    private string? Carried(string instanceId) =>
        _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId)?.Def.Id;
}
