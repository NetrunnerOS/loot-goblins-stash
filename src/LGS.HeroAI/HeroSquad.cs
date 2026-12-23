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

/// <summary>
/// Four heroes, one of each class, who walk the main route in line. Each has their own suspicion.
/// A suspicious hero walks over to check the last place they noticed the goblin while the others carry on. A
/// hunting hero chases it, and shouts once so that squadmates nearby come and look.
/// </summary>
public sealed class HeroSquad
{
    private const double SlackM = 1e-6;

    private readonly HeroMap _map;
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

    /// <param name="level">From <see cref="HeroRules.Level"/>.</param>
    public HeroSquad(
        Dungeon dungeon, IReadOnlyDictionary<HeroClassId, HeroClassDef> classes, int level, Tuning tuning)
    {
        var rules = new HeroRules(tuning);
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

        _routeM = new double[_map.Route.Count];
        for (var i = 1; i < _routeM.Length; i++)
        {
            _routeM[i] = _routeM[i - 1] + _map.Route[i - 1].DistanceTo(_map.Route[i]);
        }

        Level = level;
        Heroes = [.. Enum.GetValues<HeroClassId>().Select(id => new Hero(
            classes[id],
            rules.MaxHealth(classes[id], level),
            rules.ChaseMetresPerSecond(classes[id]),
            _map.Route[0]))];
    }

    public int Level { get; }

    /// <summary>In walking order.</summary>
    public IReadOnlyList<Hero> Heroes { get; }

    /// <summary>What heroes with nothing suspicious to check are doing.</summary>
    public HeroState Activity { get; } = HeroState.DELVE;

    /// <summary>How far the front of the line has got, in metres.</summary>
    public double ProgressM { get; private set; }

    public double RouteLengthM => _routeM[^1];

    public HeroState StateOf(Hero hero) => hero.Alert ?? Activity;

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <param name="goblin">Null when there is no goblin on this floor.</param>
    public void Step(double seconds, GoblinPresence? goblin)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        // Everyone looks before anyone moves or shouts, so walking order gives no advantage.
        var light = goblin is null ? TileLight.DARK : LightAt(goblin.Position);
        var noticed = Heroes.Select(hero => Notice(hero, goblin, light, seconds)).ToArray();
        for (var i = 0; i < noticed.Length; i++)
        {
            UpdateAlert(Heroes[i], noticed[i], SlotM(i));
        }

        // The line only waits when nobody is left in it.
        if (Heroes.Where((hero, index) => hero.Alert is null && hero.OnRoute >= SlotM(index) - SlackM).Any())
        {
            ProgressM = Math.Min(ProgressM + (_routeSpeed * seconds), RouteLengthM);
        }

        for (var i = 0; i < Heroes.Count; i++)
        {
            if (Heroes[i].Alert is null)
            {
                FollowRoute(Heroes[i], SlotM(i), seconds);
            }
            else
            {
                GoToGoblin(Heroes[i], noticed[i], seconds);
            }
        }
    }

    /// <summary>
    /// A single sound that is not the goblin itself, such as the dumbwaiter's bell. Heroes who hear
    /// it go and look, unless they are already hunting.
    /// </summary>
    public void Hear(WorldPoint source, double radiusM)
    {
        foreach (var hero in Heroes.Where(hero => hero.Alert != HeroState.GOBLIN_HUNT))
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

    /// <summary>Only a hero who carries a light and is not blinded lights the floor.</summary>
    public TileLight LightAt(WorldPoint point)
    {
        var nearest = Heroes
            .Where(hero => hero.Def.CarriesLight && !hero.Blinded && _map.CanSee(hero.Position, point))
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
            hero.Alert = HeroState.GOBLIN_HUNT;
            hero.OnRoute = null;
            Shout(hero);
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

    private static void StartSearch(Hero hero)
    {
        hero.Alert = HeroState.INVESTIGATE;
        hero.OnRoute = null;
        hero.SearchedSeconds = 0;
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
        foreach (var hero in Heroes.Where(hero => hero.Alert != HeroState.GOBLIN_HUNT && hero != shouter))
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

    private void SetPath(Hero hero, WorldPoint goal)
    {
        // The goblin's tile is close enough, and saves finding a new path at every step.
        if (hero.PathGoal is { } current && current.Tile == goal.Tile)
        {
            return;
        }

        hero.PathGoal = goal;
        hero.Path = new Queue<WorldPoint>(_map.FindPath(hero.Position, goal));

        // The path starts at the nearest spot, which may be a step back.
        if (hero.Path.Count > 1 && hero.Path.ElementAt(1) is var second &&
            hero.Position.DistanceTo(second) <= hero.Path.Peek().DistanceTo(second))
        {
            hero.Path.Dequeue();
        }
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
