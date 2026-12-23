using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.HeroAI;

/// <summary>What heroes could notice about the goblin right now.</summary>
/// <param name="Visibility">From <see cref="DetectionRules.Visibility"/>.</param>
/// <param name="NoiseRadiusM">From <see cref="NoiseRules"/>.</param>
/// <param name="PlayingDead">Lying still as a "dead goblin", which fools most heroes who are not hunting.</param>
public sealed record GoblinPresence(
    WorldPoint Position, double Visibility, double NoiseRadiusM, bool PlayingDead = false);

/// <summary>A hero struck the goblin.</summary>
public sealed record HeroHit(HeroClassId By, int Damage);

/// <summary>
/// Four heroes, one of each class, who walk the main route in line. Each has their own suspicion.
/// A suspicious hero walks over to check the last place they noticed the goblin while the others carry on. A
/// hunting hero chases it, hits it when it is in reach, and shouts once so that squadmates nearby come and look.
/// </summary>
public sealed class HeroSquad
{
    private const double SlackM = 1e-6;

    private readonly HeroMap _map;
    private readonly Tuning _tuning;
    private readonly HeroRules _rules;
    private readonly DetectionRules _detection;
    private readonly double[] _routeM;
    private readonly double _routeSpeed;
    private readonly double _spacing;
    private readonly double _brightM;
    private readonly double _dimM;
    private readonly double _shoutM;
    private readonly double _shoutMeter;
    private readonly double _searchSeconds;
    private readonly double _decay;
    private readonly double _wall;
    private readonly double _openAir;
    private readonly bool _canCutOff;

    /// <param name="level">From <see cref="HeroRules.Level"/>.</param>
    /// <param name="startRoom">The main room whose middle the front of the line starts from.</param>
    public HeroSquad(
        Dungeon dungeon,
        IReadOnlyDictionary<HeroClassId, HeroClassDef> classes,
        int level,
        Tuning tuning,
        int startRoom = 0)
    {
        _tuning = tuning;
        _rules = new HeroRules(tuning);
        _map = new HeroMap(dungeon);
        _detection = new DetectionRules(tuning);
        _routeSpeed = tuning.Value("movement.walkMetresPerSecond") * tuning.Value("hero.routeSpeedPct") / 100;
        _spacing = tuning.Value("hero.spacingM");
        _brightM = tuning.Value("hero.light.brightM");
        _dimM = tuning.Value("hero.light.dimM");
        _shoutM = tuning.Value("hero.shout.radiusM");
        _shoutMeter = tuning.Value("hero.shout.minD");
        _searchSeconds = tuning.Value("hero.searchSeconds");
        _decay = tuning.Value("detection.decayPerSecond");
        _wall = tuning.Value("noise.occlusion.closed");
        _openAir = tuning.Value("noise.occlusion.openAir");
        _canCutOff = dungeon.FloorNumber >= tuning.Value("hero.cutOff.firstFloor");

        _routeM = new double[_map.Route.Count];
        for (var i = 1; i < _routeM.Length; i++)
        {
            _routeM[i] = _routeM[i - 1] + _map.Route[i - 1].DistanceTo(_map.Route[i]);
        }

        Level = level;
        Heroes = [.. Enum.GetValues<HeroClassId>().Select(id => new Hero(
            classes[id],
            _rules.MaxHealth(classes[id], level),
            _rules.ChaseMetresPerSecond(classes[id]),
            _map.Route[0]))];

        ProgressM = _routeM[_map.Stops[startRoom]];
        for (var i = 0; i < Heroes.Count; i++)
        {
            Heroes[i].OnRoute = SlotM(i);
            MoveTo(Heroes[i], RoutePoint(SlotM(i)));
        }
    }

    /// <summary>Carries on from a save.</summary>
    public HeroSquad(
        Dungeon dungeon, IReadOnlyDictionary<HeroClassId, HeroClassDef> classes, SquadSnapshot saved, Tuning tuning)
        : this(dungeon, classes, saved.Level, tuning)
    {
        ProgressM = Math.Min(saved.ProgressM, RouteLengthM);
        foreach (var (hero, state) in Heroes.Zip(saved.Heroes))
        {
            hero.Restore(state);
            if (hero.Alert is null && hero.OnRoute is null)
            {
                SetPath(hero, RoutePoint(hero.RejoinAt));
            }
        }
    }

    public int Level { get; }

    /// <summary>In walking order.</summary>
    public IReadOnlyList<Hero> Heroes { get; }

    /// <summary>What heroes with nothing suspicious to check are doing.</summary>
    public HeroState Activity { get; } = HeroState.DELVE;

    /// <summary>How far the front of the line has got, in metres.</summary>
    public double ProgressM { get; private set; }

    public double RouteLengthM => _routeM[^1];

    public bool IsHunting => Heroes.Any(hero => !hero.Fallen && hero.Alert == HeroState.GOBLIN_HUNT);

    public HeroState StateOf(Hero hero) => hero.Alert ?? Activity;

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <param name="goblin">Null when there is no goblin on this floor.</param>
    /// <returns>The hits that landed on the goblin during this step.</returns>
    public IReadOnlyList<HeroHit> Step(double seconds, GoblinPresence? goblin)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        // Everyone looks before anyone moves or shouts, so walking order gives no advantage.
        var light = goblin is null ? TileLight.DARK : LightAt(goblin.Position);
        var noticed = Heroes.Select(hero => !hero.Fallen && Notice(hero, goblin, light, seconds)).ToArray();
        if (goblin is not null)
        {
            FollowCalls(goblin.Position, noticed);
        }

        for (var i = 0; i < noticed.Length; i++)
        {
            if (!Heroes[i].Fallen)
            {
                UpdateAlert(Heroes[i], noticed[i], SlotM(i));
            }
        }

        // The line only waits when nobody is left in it.
        if (Heroes.Where((hero, index) => !hero.Fallen && hero.Alert is null && hero.OnRoute >= SlotM(index) - SlackM).Any())
        {
            ProgressM = Math.Min(ProgressM + (_routeSpeed * seconds), RouteLengthM);
        }

        var hits = new List<HeroHit>();
        for (var i = 0; i < Heroes.Count; i++)
        {
            var hero = Heroes[i];
            hero.SteadySeconds = Math.Max(0, hero.SteadySeconds - seconds);
            hero.NextHitSeconds = Math.Max(0, hero.NextHitSeconds - seconds);
            if (hero.Fallen)
            {
                continue;
            }

            if (hero.Staggered)
            {
                hero.StaggeredSeconds = Math.Max(0, hero.StaggeredSeconds - seconds);
                continue;
            }

            if (hero.Alert is null)
            {
                FollowRoute(hero, SlotM(i), seconds);
                continue;
            }

            GoToGoblin(hero, noticed[i], seconds);
            if (noticed[i] && hero.Alert == HeroState.GOBLIN_HUNT && hero.NextHitSeconds <= SlackM &&
                IsInReach(hero, goblin!.Position, hero.Def.HitReachM))
            {
                hero.NextHitSeconds = _tuning.Value("hero.hit.seconds");
                hits.Add(new HeroHit(hero.Def.Id, _rules.HitDamage(hero.Def, Level)));
            }
        }

        return hits;
    }

    /// <summary>
    /// The goblin stabs the nearest hero in reach. It hurts more when that hero has noticed nothing. A hero
    /// who survives hunts it at once, and others nearby hear the scuffle.
    /// </summary>
    /// <returns>The hero it struck, or null when nobody is in reach.</returns>
    public Hero? Stab(WorldPoint from)
    {
        var hero = Heroes
            .Where(hero => !hero.Fallen && IsInReach(hero, from, _tuning.Value("shiv.reachM")))
            .MinBy(hero => hero.Position.DistanceTo(from));
        if (hero is null)
        {
            return null;
        }

        var damage = (int)_tuning.Value(hero.Alert is null ? "shiv.surpriseDamage" : "shiv.damage");
        hero.Health = Math.Max(0, hero.Health - damage);
        if (!hero.Fallen)
        {
            if (hero.Def.CanBeKnockedOver && hero.SteadySeconds <= SlackM)
            {
                hero.StaggeredSeconds = _tuning.Value("shiv.staggerSeconds");
                hero.SteadySeconds = _tuning.Value("shiv.staggerEverySeconds");
            }

            hero.LastKnown = from;
            hero.Meter = 100;
            if (hero.Alert != HeroState.GOBLIN_HUNT)
            {
                StartHunt(hero);
            }
        }

        Hear(from, _tuning.Value("shiv.noiseM"));
        return hero;
    }

    public SquadSnapshot Snapshot() => new(Level, ProgressM, [.. Heroes.Select(hero => hero.Snapshot())]);

    /// <summary>
    /// A single sound that is not the goblin itself, such as the dumbwaiter's bell. Heroes who hear
    /// it go and look, unless they are already hunting.
    /// </summary>
    public void Hear(WorldPoint source, double radiusM)
    {
        foreach (var hero in Heroes.Where(hero => !hero.Fallen && hero.Alert != HeroState.GOBLIN_HUNT))
        {
            var blocked = !_map.CanSee(hero.Position, source);
            if (_detection.Hears(Level, radiusM, hero.Position.DistanceTo(source), blocked))
            {
                hero.Meter = _detection.AfterHearing(hero.Meter);
                hero.LastKnown = source;
                StartSearch(hero);
            }
        }
    }

    /// <summary>Only a standing hero who carries a light and is not blinded lights the floor.</summary>
    public TileLight LightAt(WorldPoint point)
    {
        var nearest = Heroes
            .Where(hero => hero.Def.CarriesLight && !hero.Fallen && !hero.Blinded && _map.CanSee(hero.Position, point))
            .Select(hero => hero.Position.DistanceTo(point))
            .DefaultIfEmpty(double.PositiveInfinity)
            .Min();
        return nearest <= _brightM ? TileLight.TORCHLIT : nearest <= _dimM ? TileLight.DIM : TileLight.DARK;
    }

    /// <returns>True when the hero noticed the goblin during this step.</returns>
    private bool Notice(Hero hero, GoblinPresence? goblin, TileLight light, double seconds)
    {
        if (goblin is null)
        {
            hero.Meter = _detection.Step(hero.Meter, 0, seconds);
            return false;
        }

        var distance = hero.Position.DistanceTo(goblin.Position);
        var clear = _map.CanSee(hero.Position, goblin.Position);
        var fooled = goblin.PlayingDead && !hero.Def.SeesThroughPlayingDead && hero.Alert != HeroState.GOBLIN_HUNT;
        var sight = clear && !fooled && !hero.Blinded
            ? hero.Def.SightMult * _detection.SightPerSecond(
                Level, _detection.Zone(DegreesOffFacing(hero, goblin.Position)), light, goblin.Visibility, distance)
            : 0;
        var heard = _detection.Hears(Level, goblin.NoiseRadiusM, distance, blocked: !clear);

        hero.Meter = hero.Alert == HeroState.GOBLIN_HUNT
            ? _detection.Step(hero.Meter, sight, seconds)
            : _detection.StepBeforeHunt(hero.Meter, sight, Level, seconds);
        if (heard)
        {
            hero.Meter = _detection.AfterHearing(hero.Meter);
        }

        // A sighting too faint to outpace the decay does not count.
        var noticed = heard || sight > _decay;
        if (noticed)
        {
            hero.LastKnown = goblin.Position;
        }

        return noticed;
    }

    /// <summary>A hero going around hears from the chasers where the goblin is, for as long as they know.</summary>
    private void FollowCalls(WorldPoint goblin, bool[] noticed)
    {
        foreach (var hero in Heroes.Where(hero => hero.CuttingOff && !hero.Fallen))
        {
            if (Heroes.Where((other, index) => other != hero && noticed[index] && other.Alert == HeroState.GOBLIN_HUNT).Any())
            {
                hero.LastKnown = goblin;
                hero.Meter = 100;
            }
        }
    }

    private void UpdateAlert(Hero hero, bool noticed, double slotM)
    {
        var level = _detection.Alert(hero.Meter);
        if (hero.Alert == HeroState.GOBLIN_HUNT)
        {
            // Out of sight and hearing, the meter needs 5 s to drain this far.
            if (level == AlertLevel.CALM)
            {
                StartSearch(hero);
            }
        }
        else if (level == AlertLevel.HUNTING)
        {
            StartHunt(hero);
        }
        else if (level == AlertLevel.SUSPICIOUS && (noticed || hero.Alert is null))
        {
            StartSearch(hero);
        }
        else if (hero.Alert is not null && hero.SearchedSeconds >= _searchSeconds)
        {
            hero.Alert = null;
            StartReturn(hero, slotM);
        }
    }

    private void StartHunt(Hero hero)
    {
        hero.Alert = HeroState.GOBLIN_HUNT;
        hero.OnRoute = null;
        Shout(hero);
    }

    private static void StartSearch(Hero hero)
    {
        hero.Alert = HeroState.INVESTIGATE;
        hero.OnRoute = null;
        hero.SearchedSeconds = 0;
        hero.CuttingOff = false;
    }

    /// <summary>Heads for where the line is now, to catch up along the route from there.</summary>
    private void StartReturn(Hero hero, double slotM)
    {
        var index = Array.FindLastIndex(_routeM, metres => metres <= slotM + SlackM);
        hero.RejoinAt = _routeM[index];
        SetPath(hero, _map.Route[index]);
    }

    private void Shout(Hero shouter)
    {
        foreach (var hero in Heroes.Where(
            hero => !hero.Fallen && hero.Alert != HeroState.GOBLIN_HUNT && hero != shouter))
        {
            var wall = _map.CanSee(shouter.Position, hero.Position) ? _openAir : _wall;
            if (shouter.Position.DistanceTo(hero.Position) * wall <= _shoutM)
            {
                hero.Meter = Math.Max(hero.Meter, _shoutMeter);
                hero.LastKnown = shouter.LastKnown;
                StartSearch(hero);
            }
        }
    }

    private void GoToGoblin(Hero hero, bool noticed, double seconds)
    {
        var goal = hero.LastKnown!.Value;
        SetPath(hero, goal);
        var speed = hero.Alert == HeroState.GOBLIN_HUNT ? hero.ChaseMetresPerSecond : _routeSpeed;
        var left = Walk(hero, speed * seconds);
        if (hero.Path.Count == 0 && hero.Alert == HeroState.INVESTIGATE && !noticed)
        {
            // Turns once all the way around while searching.
            var searching = left / speed;
            hero.SearchedSeconds += searching;
            hero.FacingDegrees += 360 * searching / _searchSeconds;
        }
        else if (_map.CanSee(hero.Position, goal) && hero.Position != goal)
        {
            hero.FacingDegrees = hero.Position.DirectionTo(goal);
        }
    }

    private void FollowRoute(Hero hero, double slotM, double seconds)
    {
        var metres = hero.ChaseMetresPerSecond * seconds;
        if (hero.OnRoute is null)
        {
            metres = Walk(hero, metres);
            if (hero.Path.Count > 0)
            {
                return;
            }

            hero.OnRoute = hero.RejoinAt;
            hero.PathGoal = null;
        }

        var before = hero.OnRoute.Value;
        var after = before < slotM ? Math.Min(before + metres, slotM) : Math.Max(before - metres, slotM);
        hero.OnRoute = after;
        MoveTo(hero, RoutePoint(after));
    }

    /// <summary>Tunnels count as solid, so nobody can strike into or out of one.</summary>
    private bool IsInReach(Hero hero, WorldPoint point, double metres) =>
        hero.Position.DistanceTo(point) <= metres && _map.CanSee(hero.Position, point);

    private void SetPath(Hero hero, WorldPoint goal)
    {
        // The goblin's tile is close enough, and saves finding a new path at every step.
        if (hero.PathGoal is { } current && current.Tile == goal.Tile)
        {
            return;
        }

        hero.PathGoal = goal;
        var around = WayAround(hero, goal);
        hero.CuttingOff = around is not null;
        hero.Path = new Queue<WorldPoint>(around ?? _map.FindPath(hero.Position, goal));

        // The path starts at the nearest spot, which may be a step back.
        if (hero.Path.Count > 1 && hero.Path.ElementAt(1) is var second &&
            hero.Position.DistanceTo(second) <= hero.Path.Peek().DistanceTo(second))
        {
            hero.Path.Dequeue();
        }
    }

    private IReadOnlyList<WorldPoint>? WayAround(Hero hero, WorldPoint goal)
    {
        if (!_canCutOff || !hero.Def.CutsOff || hero.Alert != HeroState.GOBLIN_HUNT)
        {
            return null;
        }

        var chaser = Heroes
            .Where(other => other != hero && !other.Fallen && other.Alert == HeroState.GOBLIN_HUNT)
            .MinBy(other => other.Position.DistanceTo(goal));
        // One who is closest to it already keeps chasing, until a longer way has begun.
        if (chaser is null ||
            (!hero.CuttingOff && hero.Position.DistanceTo(goal) < chaser.Position.DistanceTo(goal)))
        {
            return null;
        }

        var path = _map.FindWayAround(hero.Position, goal, chaser.Position);
        return path is not null && LengthM(path) <= _tuning.Value("hero.cutOff.maxM") ? path : null;

        static double LengthM(IReadOnlyList<WorldPoint> path) =>
            path.Zip(path.Skip(1)).Sum(step => step.First.DistanceTo(step.Second));
    }

    /// <returns>Metres left over at the end of the path.</returns>
    private static double Walk(Hero hero, double metres)
    {
        while (metres > 0 && hero.Path.TryPeek(out var next))
        {
            var distance = hero.Position.DistanceTo(next);
            MoveTo(hero, hero.Position.Toward(next, metres));
            if (distance > metres)
            {
                return 0;
            }

            metres -= distance;
            hero.Path.Dequeue();
        }

        return metres;
    }

    private static void MoveTo(Hero hero, WorldPoint point)
    {
        if (point != hero.Position)
        {
            hero.FacingDegrees = hero.Position.DirectionTo(point);
            hero.Position = point;
        }
    }

    private double SlotM(int index) => Math.Max(0, ProgressM - (index * _spacing));

    private WorldPoint RoutePoint(double metres)
    {
        var index = Array.FindLastIndex(_routeM, start => start <= metres);
        return index == _routeM.Length - 1
            ? _map.Route[index]
            : _map.Route[index].Toward(_map.Route[index + 1], metres - _routeM[index]);
    }

    private static double DegreesOffFacing(Hero hero, WorldPoint point) =>
        Math.Abs(Math.IEEERemainder(hero.Position.DirectionTo(point) - hero.FacingDegrees, 360));
}
