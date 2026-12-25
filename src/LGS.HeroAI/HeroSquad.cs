using System.Diagnostics.CodeAnalysis;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.HeroAI;

/// <summary>What heroes could notice about the goblin right now.</summary>
/// <param name="Visibility">From <see cref="DetectionRules.Visibility"/>.</param>
/// <param name="NoiseRadiusM">From <see cref="NoiseRules"/>.</param>
/// <param name="PlayingDead">
/// Lying still as a "dead goblin", which fools heroes who are not hunting, except a Rogue who is close.
/// </param>
public sealed record GoblinPresence(
    WorldPoint Position, double Visibility, double NoiseRadiusM, bool PlayingDead = false)
{
    /// <summary>Heroes this close lose their light for a while. 0 for a goblin that carries no such curse.</summary>
    public double PutsOutLightM { get; init; }

    /// <summary>How fast it is noticed outside bright light, compared with other goblins.</summary>
    public double ShadowSightMult { get; init; } = 1;

    /// <summary>Light it gives off itself, on the scale of B_tile. 0 for most goblins.</summary>
    public double Glow { get; init; }

    /// <summary>True for a spot from which smoke hides the goblin. Whoever stands there can still hear it.</summary>
    public Predicate<WorldPoint> IsHiddenFrom { get; init; } = _ => false;

    /// <summary>True for a goblin that nobody sees outside bright light until they hunt it.</summary>
    public bool OneWithTheShadows { get; init; }

    /// <summary>Heroes this close who could see the goblin always notice it, however dark or quiet it is. 0 for most goblins.</summary>
    public double SmelledWithinM { get; init; }

    /// <summary>
    /// Asked when a hero's blow is about to land, and true when the goblin wards it off. Heroes raise their weapon
    /// before they hit a goblin that can do that. Null for one that cannot, which they hit at once.
    /// </summary>
    public Func<Hero, bool>? Parries { get; init; }
}

/// <summary>A hero struck the goblin.</summary>
public sealed record HeroHit(HeroClassId By, int Damage);

/// <summary>
/// Heroes who walk the main route in line. In each main room they fight, take the best
/// item, and rest if it is the camp and they need it. Each has their own suspicion.
/// Who they are and what sets them apart depends on <see cref="Squad"/>.
/// A suspicious hero walks over to check the last place they noticed the goblin while the others carry on. A
/// hunting hero chases it, hits it when it is in reach, and shouts once so that squadmates nearby come and look.
/// </summary>
public partial class HeroSquad
{
    private protected const double SlackM = 1e-6;

    private protected readonly Tuning _tuning;
    private protected readonly double _routeSpeed;
    private protected int _nextRoom;
    private protected double _activitySeconds;

    private readonly IHeroWorld? _world;
    private readonly HeroRules _rules;
    private readonly DetectionRules _detection;
    private readonly double _spacing;

    // Until a long line has walked far enough, it is close together. This is where its first hero starts, or 0.
    private readonly double _lineFromM;
    private readonly double _closeUpM;
    private readonly double _brightM;
    private readonly double _dimM;
    private readonly double _shoutM;
    private readonly double _shoutMeter;
    private readonly double _searchSeconds;
    private readonly double _decay;
    private readonly double _wall;
    private readonly double _openAir;
    private readonly bool _canCutOff;
    private readonly bool _fights;

    // The Hound does not go home without the goblin. He waits at the end of the route.
    private readonly bool _stays;
    private readonly double _hearing;
    private readonly double _panicFallen;
    private readonly double _itemsPerRoom;
    private readonly double _huntSpeed;
    private Dungeon _dungeon;
    private HeroMap _map;
    private double[] _routeM;
    private HashSet<GridPoint> _flooded;
    private int _tookHere;
    private Hero? _looter;
    private HeroLoot? _wanted;

    /// <param name="level">From <see cref="HeroRules.Level"/>.</param>
    /// <param name="startRoom">The main room whose middle the front of the line starts from.</param>
    /// <param name="searching">Only looks for the goblin, in side rooms too, and never leaves.</param>
    /// <param name="world">Null for heroes who find neither monsters nor loot.</param>
    /// <param name="squad">Its extra levels are not added here, see <see cref="HeroRules.ExtraLevels"/>.</param>
    public HeroSquad(
        Dungeon dungeon,
        IReadOnlyDictionary<HeroClassId, HeroClassDef> classes,
        int level,
        Tuning tuning,
        int startRoom = 0,
        IHeroWorld? world = null,
        bool searching = false,
        SquadId squad = SquadId.USUAL_FOUR)
    {
        Squad = squad;
        Searching = searching;
        _world = world;
        _tuning = tuning;
        _rules = new HeroRules(tuning);
        _detection = new DetectionRules(tuning);
        _routeSpeed = tuning.Value("movement.walkMetresPerSecond") * tuning.Value("hero.routeSpeedPct") / 100 *
            (squad == SquadId.GOLD_DIGGERS ? tuning.Value("squad.goldDiggers.speedMult") : 1);
        _spacing = tuning.Value(squad == SquadId.QUIET_KNIVES ? "squad.quietKnives.spacingM" : "hero.spacingM");
        _hearing = squad == SquadId.QUIET_KNIVES ? tuning.Value("squad.quietKnives.hearingMult") : 1;
        _panicFallen = tuning.Value(squad == SquadId.ROOKIES ? "squad.rookies.panicFallen" : "hero.panicFallen");
        _itemsPerRoom = squad == SquadId.GOLD_DIGGERS ? tuning.Value("squad.goldDiggers.itemsPerRoom") : 1;
        _huntSpeed = squad == SquadId.HOUND ? tuning.Value("squad.hound.speedMult") : 1;
        _fights = squad is not (SquadId.QUIET_KNIVES or SquadId.HOUND);
        _stays = squad == SquadId.HOUND;
        _brightM = tuning.Value("hero.light.brightM");
        _dimM = tuning.Value("hero.light.dimM");
        _shoutM = tuning.Value("hero.shout.radiusM");
        _shoutMeter = tuning.Value("hero.shout.minD");
        _searchSeconds = tuning.Value("hero.searchSeconds");
        _decay = tuning.Value("detection.decayPerSecond");
        _wall = tuning.Value("noise.occlusion.closed");
        _openAir = tuning.Value("noise.occlusion.openAir");
        _canCutOff = dungeon.FloorNumber >= tuning.Value("hero.cutOff.firstFloor");

        Enter(dungeon);
        Level = level;
        Heroes = [.. WayRules.Of(squad).Members.Select(id => new Hero(
            classes[id],
            _rules.MaxHealth(classes[id], level, squad),
            _rules.ChaseMetresPerSecond(classes[id]),
            _map.Route[0]))];

        // The last of a long line would start right behind the goblin, so they catch up with their places instead.
        var tailM = (WayRules.Of(SquadId.USUAL_FOUR).Members.Count - 1) * tuning.Value("hero.spacingM");
        if ((Heroes.Count - 1) * _spacing > tailM)
        {
            (_lineFromM, _closeUpM) = (StopM(Math.Min(1, _map.Stops.Count - 1)), tailM / (Heroes.Count - 1));
        }

        _nextRoom = startRoom;
        ProgressM = StopM(startRoom);
        for (var i = 0; i < Heroes.Count; i++)
        {
            Heroes[i].OnRoute = SlotM(i);
            MoveTo(Heroes[i], RoutePoint(SlotM(i)));
        }
    }

    /// <summary>Carries on from a save.</summary>
    public HeroSquad(
        Dungeon dungeon,
        IReadOnlyDictionary<HeroClassId, HeroClassDef> classes,
        SquadSnapshot saved,
        Tuning tuning,
        IHeroWorld? world = null)
        : this(dungeon, classes, saved.Level, tuning, world: world, searching: saved.Searching, squad: saved.Squad)
    {
        _tookHere = saved.TookHere;
        ProgressM = Math.Min(saved.ProgressM, RouteLengthM);
        Activity = saved.Activity;
        _activitySeconds = saved.ActivitySeconds;
        _nextRoom = Math.Min(saved.NextRoom, _map.Stops.Count - 1);
        foreach (var (hero, state) in Heroes.Zip(saved.Heroes))
        {
            hero.Restore(state);
            if (hero.Alert is null && hero.OnRoute is null)
            {
                SetPath(hero, RoutePoint(hero.RejoinAt));
            }
        }
    }

    public SquadId Squad { get; }

    public int Level { get; }

    public bool Searching { get; }

    /// <summary>Called when a hero is knocked down, knocked out or beaten.</summary>
    public Action<Hero>? Fell { get; set; }

    /// <summary>In walking order.</summary>
    public IReadOnlyList<Hero> Heroes { get; }

    /// <summary>What heroes with nothing suspicious to check are doing.</summary>
    public HeroState Activity { get; private protected set; } = HeroState.DELVE;

    /// <summary>How far the front of the line has got, in metres.</summary>
    public double ProgressM { get; private protected set; }

    public double RouteLengthM => _routeM[^1];

    public bool IsHunting => Heroes.Any(hero => hero.Active && hero.Alert == HeroState.GOBLIN_HUNT);

    public HeroState StateOf(Hero hero) => hero.Alert ?? Activity;

    /// <summary>True once nobody is left on the floor who can still walk.</summary>
    public bool IsOver => !Heroes.Any(hero => hero.Active);

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <param name="goblin">Null when there is no goblin on this floor.</param>
    /// <param name="known">True when every hero knows where the goblin is, whatever they see or hear.</param>
    /// <returns>The hits that landed on the goblin during this step.</returns>
    public virtual IReadOnlyList<HeroHit> Step(double seconds, GoblinPresence? goblin, bool known = false)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        PutOutLights(goblin, seconds);

        // Everyone looks before anyone moves or shouts, so walking order gives no advantage.
        var light = goblin is null ? TileLight.DARK : LightAt(goblin.Position);
        var noticed = Heroes.Select(hero => hero.Active && Notice(hero, goblin, light, seconds)).ToArray();
        if (goblin is not null)
        {
            if (known && Activity != HeroState.PANIC)
            {
                Reveal(goblin, noticed);
            }

            FollowCalls(goblin.Position, noticed);
        }

        for (var i = 0; i < noticed.Length; i++)
        {
            if (Heroes[i].Awake)
            {
                UpdateAlert(Heroes[i], noticed[i], SlotM(i));
            }
        }

        Delve(seconds);

        var hits = new List<HeroHit>();
        for (var i = 0; i < Heroes.Count; i++)
        {
            var hero = Heroes[i];
            hero.SteadySeconds = Math.Max(0, hero.SteadySeconds - seconds);
            hero.NextHitSeconds = Math.Max(0, hero.NextHitSeconds - seconds);
            hero.SlowSeconds = Math.Max(0, hero.SlowSeconds - seconds);
            hero.BlindSeconds = Math.Max(0, hero.BlindSeconds - seconds);
            hero.StuckSeconds = Math.Max(0, hero.StuckSeconds - seconds);
            hero.BaitedSeconds = Math.Max(0, hero.BaitedSeconds - seconds);
            hero.OffBalanceSeconds = Math.Max(0, hero.OffBalanceSeconds - seconds);
            var raised = hero.RaiseSeconds;
            hero.RaiseSeconds = null;
            if (!hero.Active)
            {
                continue;
            }

            if (hero.KnockedOut)
            {
                LieStill(hero, seconds);
                continue;
            }

            CalmDown(hero, SlotM(i), seconds);
            if (hero.Staggered)
            {
                hero.StaggeredSeconds = Math.Max(0, hero.StaggeredSeconds - seconds);
                continue;
            }

            if (hero.Baited)
            {
                continue;
            }

            if (hero.Raging)
            {
                Brawl(hero, seconds);
                continue;
            }

            if (IsHeld(hero))
            {
                continue;
            }

            if (hero.Alert is null)
            {
                if (!hero.Stuck)
                {
                    Carry(hero, SlotM(i), seconds);
                }

                continue;
            }

            GoToGoblin(hero, noticed[i], seconds);
            if (goblin?.Parries is not null)
            {
                if (Swing(hero, goblin, noticed[i], raised, seconds))
                {
                    hits.Add(new HeroHit(hero.Def.Id, _rules.HitDamage(hero.Def, Level)));
                }
            }
            else if (noticed[i] && hero.Alert == HeroState.GOBLIN_HUNT && hero.NextHitSeconds <= SlackM &&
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
            .Where(hero => hero.Active && IsInReach(hero, from, _tuning.Value("shiv.reachM")))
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

            Provoke(hero, from);
        }
        else
        {
            Fall(hero);
        }

        Hear(from, _tuning.Value("shiv.noiseM"));
        return hero;
    }

    /// <summary>The goblin runs a hero over. They lose something, and hunt it once they are back on their feet.</summary>
    /// <param name="loses">Something they carry, or null.</param>
    public void KnockOver(Hero hero, WorldPoint from, double seconds, ItemInstance? loses)
    {
        Trip(hero, seconds, loses);
        Provoke(hero, from);
    }

    /// <summary>A hero falls and has to get up again. They don't know why.</summary>
    /// <param name="loses">Something they carry that falls out of their hands, or null.</param>
    public void Trip(Hero hero, double seconds, ItemInstance? loses = null)
    {
        if (loses is not null)
        {
            LetFall(hero, loses);
        }

        hero.StaggeredSeconds = Math.Max(hero.StaggeredSeconds, seconds);
        hero.SteadySeconds = _tuning.Value("shiv.staggerEverySeconds");
        Fell?.Invoke(hero);
    }

    /// <summary>A hero drops something they carry where they stand.</summary>
    public void LetFall(Hero hero, ItemInstance item)
    {
        if (hero.Loot.Remove(item))
        {
            _world!.Drop(item, hero.Position.Tile);
        }
    }

    /// <summary>Everyone loses all trace of the goblin, notices nothing for a while, and goes back to the line.</summary>
    public void Forget(double seconds)
    {
        for (var i = 0; i < Heroes.Count; i++)
        {
            var hero = Heroes[i];
            hero.DazedSeconds = Math.Max(hero.DazedSeconds, seconds);
            hero.Meter = 0;
            if (hero.Awake && hero.Alert is not null)
            {
                hero.Alert = null;
                hero.CuttingOff = false;
                StartReturn(hero, SlotM(i));
            }
        }
    }

    /// <summary>Holds a hero where they are. They can still turn and hit.</summary>
    public void Hold(Hero hero, double seconds) => hero.StuckSeconds = Math.Max(hero.StuckSeconds, seconds);

    /// <summary>A hero stops to pick up gold teeth. They neither move nor hit until they are done.</summary>
    public void Bait(Hero hero, double seconds) => hero.BaitedSeconds = Math.Max(hero.BaitedSeconds, seconds);

    /// <summary>Everyone hits whoever of the squad is nearest for a while. Nothing makes heroes who panic do that.</summary>
    public void Enrage(double seconds)
    {
        foreach (var hero in Heroes.Where(hero => hero.Active && Activity != HeroState.PANIC))
        {
            hero.RageSeconds = Math.Max(hero.RageSeconds, seconds);
        }
    }

    /// <summary>A blinded hero sees nothing for a while, and one who carries the light loses it. They still hear.</summary>
    public void Blind(Hero hero, double seconds) => hero.BlindSeconds = Math.Max(hero.BlindSeconds, seconds);

    /// <summary>True for a hero who chases the goblin, or runs from the floor.</summary>
    public bool IsRunning(Hero hero) => hero.Awake && (hero.Alert == HeroState.GOBLIN_HUNT || Activity == HeroState.PANIC);

    /// <summary>True for a hero who fights monsters or rests, and does not feel a hand in their bag.</summary>
    public bool IsBusy(Hero hero) => hero.Active && hero.Alert != HeroState.GOBLIN_HUNT &&
        (IsHeld(hero) || (hero.Alert is null && (Activity == HeroState.COMBAT_ENGAGED || IsResting)));

    /// <summary>The goblin takes something out of a hero's bag.</summary>
    public void Rob(Hero hero, ItemInstance item)
    {
        if (!hero.Loot.Remove(item))
        {
            throw new ArgumentException($"The hero does not carry '{item.InstanceId}'.", nameof(item));
        }

        hero.Robbed = true;
    }

    /// <summary>Puts a hero's light out. They light it again after a while.</summary>
    public void PutOutLight(Hero hero, double seconds) => hero.LightOutSeconds = Math.Max(hero.LightOutSeconds, seconds);

    /// <summary>Makes a hero walk and run slower for a while.</summary>
    public void Slow(Hero hero, double seconds) => hero.SlowSeconds = Math.Max(hero.SlowSeconds, seconds);

    /// <summary>Something other than the goblin hurts a hero, such as a trap.</summary>
    public void Hurt(Hero hero, int damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        if (!hero.Active)
        {
            return;
        }

        hero.Health = Math.Max(0, hero.Health - damage);
        if (hero.Fallen)
        {
            Fall(hero);
        }
    }

    /// <summary>The main room whose monsters they are fighting, or null.</summary>
    public int? FightingIn => Activity == HeroState.COMBAT_ENGAGED ? _nextRoom : null;

    /// <summary>The main room they have made camp in, or null.</summary>
    public int? CampingIn => Activity == HeroState.CAMP_RECOVERY ? _nextRoom : null;

    /// <summary>
    /// Set this while a stench fills their camp. They wait outside, and rest on once it is gone. It is not saved.
    /// </summary>
    public bool CampStinks { get; set; }

    public SquadSnapshot Snapshot() => new(Level, ProgressM, [.. Heroes.Select(hero => hero.Snapshot())])
    {
        Activity = Activity,
        ActivitySeconds = _activitySeconds,
        NextRoom = _nextRoom,
        Searching = Searching,
        Squad = Squad,
        TookHere = _tookHere,
    };

    /// <summary>
    /// A single sound that is not the goblin itself, such as the dumbwaiter's bell. Heroes who hear
    /// it go and look, unless they are already hunting.
    /// </summary>
    /// <returns>How many go.</returns>
    public int Hear(WorldPoint source, double radiusM)
    {
        return SendToLook(source, hero => _detection.Hears(
            Level, radiusM * _hearing, hero.Position.DistanceTo(source), blocked: !_map.CanSee(hero.Position, source)));
    }

    /// <summary>Something strange makes all of them go and look, unless they are already hunting.</summary>
    /// <returns>How many go.</returns>
    public int Lure(WorldPoint spot) => SendToLook(spot, _ => true);

    private int SendToLook(WorldPoint spot, Predicate<Hero> notices)
    {
        var sent = Activity == HeroState.PANIC ? [] : Heroes.Where(hero =>
            hero.Awake && !hero.Raging && hero.Alert != HeroState.GOBLIN_HUNT && notices(hero)).ToArray();
        foreach (var hero in sent)
        {
            hero.Meter = _detection.AfterHearing(hero.Meter);
            hero.LastKnown = spot;
            StartSearch(hero);
        }

        return sent.Length;
    }

    /// <summary>
    /// Only a hero on their feet who carries a burning light and is not blinded lights the floor, except where it has
    /// lights of its own.
    /// </summary>
    public TileLight LightAt(WorldPoint point)
    {
        if (_dungeon.IsLit(point.Tile))
        {
            return TileLight.TORCHLIT;
        }

        var nearest = Heroes
            .Where(hero => hero.Def.CarriesLight && hero.Awake && !hero.Blinded && !hero.LightOut && _map.CanSee(hero.Position, point))
            .Select(hero => hero.Position.DistanceTo(point))
            .DefaultIfEmpty(double.PositiveInfinity)
            .Min();
        return nearest <= _brightM ? TileLight.TORCHLIT : nearest <= _dimM ? TileLight.DIM : TileLight.DARK;
    }

    /// <summary>Finds the route through a dungeon, which may have opened up since they came in.</summary>
    [MemberNotNull(nameof(_dungeon), nameof(_map), nameof(_routeM), nameof(_flooded))]
    private protected void Enter(Dungeon dungeon)
    {
        _dungeon = dungeon;
        _flooded = [.. dungeon.Flooded];
        _map = new HeroMap(dungeon, everyRoom: Searching);
        _routeM = new double[_map.Route.Count];
        for (var i = 1; i < _routeM.Length; i++)
        {
            _routeM[i] = _routeM[i - 1] + _map.Route[i - 1].DistanceTo(_map.Route[i]);
        }
    }

    private void PutOutLights(GoblinPresence? goblin, double seconds)
    {
        foreach (var hero in Heroes.Where(hero => hero.Def.CarriesLight && hero.Active))
        {
            hero.LightOutSeconds = goblin is { PutsOutLightM: > 0 } &&
                hero.Position.DistanceTo(goblin.Position) <= goblin.PutsOutLightM && _map.CanSee(hero.Position, goblin.Position)
                ? _tuning.Value("curse.lightOutSeconds")
                : Math.Max(0, hero.LightOutSeconds - seconds);
        }
    }

    /// <returns>True when the hero noticed the goblin during this step.</returns>
    private bool Notice(Hero hero, GoblinPresence? goblin, TileLight light, double seconds)
    {
        hero.DazedSeconds = Math.Max(0, hero.DazedSeconds - seconds);
        if (goblin is null || Activity == HeroState.PANIC || hero.Raging || hero.KnockedOut || hero.Dazed)
        {
            hero.Meter = _detection.Step(hero.Meter, 0, seconds);
            return false;
        }

        var distance = hero.Position.DistanceTo(goblin.Position);
        var clear = _map.CanSee(hero.Position, goblin.Position);
        var hidden = goblin.IsHiddenFrom(hero.Position);
        var fooled = goblin.PlayingDead && hero.Alert != HeroState.GOBLIN_HUNT &&
            !(hero.Def.SeesThroughPlayingDead && distance <= _tuning.Value("perk.possum.rogueM"));
        var visibility = goblin.Visibility * (light == TileLight.TORCHLIT ? 1
            : goblin.OneWithTheShadows && hero.Alert != HeroState.GOBLIN_HUNT ? 0
            : goblin.ShadowSightMult);
        var sight = clear && !hidden && !fooled && !hero.Blinded
            ? Attention(hero) * hero.Def.SightMult * _detection.SightPerSecond(
                Level, _detection.Zone(DegreesOffFacing(hero, goblin.Position)), light, visibility, distance, goblin.Glow)
            : 0;
        var heard = _detection.Hears(Level, goblin.NoiseRadiusM * _hearing, distance, blocked: !clear) ||
            (clear && distance < goblin.SmelledWithinM);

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

    private void Reveal(GoblinPresence goblin, bool[] noticed)
    {
        for (var i = 0; i < noticed.Length; i++)
        {
            var hero = Heroes[i];
            if (!hero.Awake)
            {
                continue;
            }

            hero.LastKnown = goblin.Position;
            hero.Meter = 100;
            hero.Alert = HeroState.GOBLIN_HUNT;
            hero.OnRoute = null;
            noticed[i] = !hero.Blinded && _map.CanSee(hero.Position, goblin.Position) && !goblin.IsHiddenFrom(hero.Position);
        }
    }

    /// <summary>A hero going around hears from the chasers where the goblin is, for as long as they know.</summary>
    private void FollowCalls(WorldPoint goblin, bool[] noticed)
    {
        foreach (var hero in Heroes.Where(hero => hero.CuttingOff && hero.Active))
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
        if (Activity == HeroState.PANIC)
        {
            return;
        }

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

    private void Provoke(Hero hero, WorldPoint from)
    {
        if (Activity == HeroState.PANIC)
        {
            return;
        }

        hero.LastKnown = from;
        hero.Meter = 100;
        if (hero.Alert != HeroState.GOBLIN_HUNT)
        {
            StartHunt(hero);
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
    private protected void StartReturn(Hero hero, double slotM)
    {
        var index = Array.FindLastIndex(_routeM, metres => metres <= slotM + SlackM);
        hero.RejoinAt = _routeM[index];
        hero.PathGoal = null;
        SetPath(hero, _map.Route[index]);
    }

    private void Shout(Hero shouter)
    {
        foreach (var hero in Heroes.Where(
            hero => hero.Awake && hero.Alert != HeroState.GOBLIN_HUNT && hero != shouter))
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
        var speed = hero.Alert == HeroState.GOBLIN_HUNT ? RunSpeed(hero) : WalkSpeed(hero);
        var left = hero.Stuck ? 0 : Walk(hero, speed * seconds);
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

    /// <summary>Once a rage is over, a hero who left the line for it goes back.</summary>
    private void CalmDown(Hero hero, double slotM, double seconds)
    {
        if (!hero.Raging)
        {
            return;
        }

        hero.RageSeconds = Math.Max(0, hero.RageSeconds - seconds);
        if (!hero.Raging && hero.Alert is null && hero.OnRoute is null)
        {
            StartReturn(hero, slotM);
        }
    }

    private void Brawl(Hero hero, double seconds)
    {
        if (Heroes.Where(other => other != hero && other.Active).MinBy(other => other.Position.DistanceTo(hero.Position))
            is not { } victim)
        {
            return;
        }

        if (!IsInReach(hero, victim.Position, hero.Def.HitReachM))
        {
            if (!hero.Stuck)
            {
                hero.OnRoute = null;
                SetPath(hero, victim.Position);
                Walk(hero, RunSpeed(hero) * seconds);
            }

            return;
        }

        if (victim.Position != hero.Position)
        {
            hero.FacingDegrees = hero.Position.DirectionTo(victim.Position);
        }

        if (hero.NextHitSeconds <= SlackM)
        {
            hero.NextHitSeconds = _tuning.Value("hero.hit.seconds");
            Hurt(victim, (int)Math.Round(
                _rules.HitDamage(hero.Def, Level) * _tuning.Value("use.hex.rageDamageMult"), MidpointRounding.AwayFromZero));
        }
    }

    /// <summary>Walks the line on, and works through what there is to do in each main room.</summary>
    private protected virtual void Delve(double seconds)
    {
        // The line waits when nobody is left in it, for anyone in it whom monsters hold up, and for a brawl.
        var line = Heroes.Where((hero, index) =>
            hero.Active && hero.Alert is null && hero.OnRoute >= SlotM(index) - SlackM).ToArray();
        if (line.Length == 0 || line.Any(IsHeld) || Heroes.Any(hero => hero.Active && hero.Raging))
        {
            return;
        }

        switch (Activity)
        {
            case HeroState.DELVE:
                WalkOn(_routeSpeed * GroundMult(line[0]) * seconds);
                break;
            case HeroState.COMBAT_ENGAGED:
                Fight(seconds);
                break;
            case HeroState.CAMP_RECOVERY when IsResting:
                Rest(seconds);
                break;
            case HeroState.EXTRACT:
                if (Heroes.Where((hero, index) => hero.Active &&
                        (hero.Alert is not null || hero.OnRoute is not { } metres || metres < SlotM(index) - SlackM)).Any())
                {
                    break;
                }

                foreach (var hero in Heroes.Where(hero => hero.Active))
                {
                    hero.Gone = true;
                }

                break;
        }
    }

    private void WalkOn(double metres)
    {
        while (metres > 0 && Activity == HeroState.DELVE)
        {
            if (_stays && ProgressM >= RouteLengthM)
            {
                return;
            }

            var stop = Searching ? RouteLengthM : StopM(_nextRoom);
            var before = ProgressM;
            ProgressM = Math.Min(before + metres, stop);
            metres -= ProgressM - before;
            if (Searching || ProgressM < stop)
            {
                return;
            }

            Start(HeroState.COMBAT_ENGAGED);
        }
    }

    /// <summary>In each main room they fight, then loot, then rest. This skips what the room does not call for.</summary>
    private void Start(HeroState activity)
    {
        _activitySeconds = 0;
        if (activity == HeroState.COMBAT_ENGAGED && (!_fights || _world?.MonstersIn(_nextRoom) is null))
        {
            activity = HeroState.LOOT;
        }

        if (activity == HeroState.LOOT && (_wanted = _world?.BestLootIn(_nextRoom)) is null)
        {
            activity = HeroState.CAMP_RECOVERY;
        }

        if (activity == HeroState.CAMP_RECOVERY && !NeedsRest())
        {
            activity = _nextRoom == _map.Stops.Count - 1 && !_stays ? HeroState.EXTRACT : HeroState.DELVE;
            _nextRoom = Math.Min(_nextRoom + 1, _map.Stops.Count - 1);
        }

        Activity = activity;
    }

    private bool NeedsRest() =>
        _dungeon.Rooms[_nextRoom].Archetype == RoomArchetypeId.CAMP_ALCOVE &&
        Heroes.Any(hero => hero.Active && hero.Health < hero.MaxHealth * _tuning.Value("hero.camp.belowHealth"));

    private void Fight(double seconds)
    {
        // The goblin can send them away or to sleep in the middle of a fight.
        if (_world!.MonstersIn(_nextRoom) is null)
        {
            Start(HeroState.LOOT);
            return;
        }

        var every = _tuning.Value("hero.fight.hitSeconds");
        var before = (int)((_activitySeconds + SlackM) / every);
        _activitySeconds += seconds;
        var after = (int)((_activitySeconds + SlackM) / every);
        for (var hit = before; hit < after && Activity == HeroState.COMBAT_ENGAGED; hit++)
        {
            // A stream for each hit, so that loading a save never rolls one again.
            var random = new RandomStream(_dungeon.Seed, $"floor{_dungeon.FloorNumber}.fight{_nextRoom}.{hit}");
            var fighters = Heroes.Where(hero => hero.Active && hero.Alert is null).ToArray();
            if (fighters.Length == 0)
            {
                break;
            }

            var hero = fighters[0].Def.Id == HeroClassId.VANGUARD && random.NextDouble() < _tuning.Value("hero.fight.vanguardShare")
                ? fighters[0]
                : fighters[random.Next(0, fighters.Length - 1)];
            Hurt(hero, _rules.MonsterDamage(Level));
        }

        if (Activity == HeroState.COMBAT_ENGAGED && _activitySeconds >= _tuning.Value("hero.fight.seconds") - SlackM)
        {
            _world.Beat(_nextRoom);
            Start(HeroState.LOOT);
        }
    }

    private void Rest(double seconds)
    {
        _activitySeconds += seconds;
        if (_activitySeconds < _tuning.Value("hero.camp.seconds") - SlackM)
        {
            return;
        }

        if (Heroes.Any(hero => hero.Active && hero.Def.HealsAtCamp))
        {
            foreach (var hero in Heroes.Where(hero => hero.Active))
            {
                hero.Health = hero.MaxHealth;
            }
        }

        // Without the Cleric they are still hurt, but one rest is enough.
        Activity = HeroState.DELVE;
        _nextRoom++;
        _activitySeconds = 0;
    }

    private bool IsResting => Activity == HeroState.CAMP_RECOVERY && !CampStinks;

    /// <summary>The first hero in line who is not the Cleric, who is busy.</summary>
    private Hero? Watch => Heroes.Where(hero => hero.Active && hero.Alert is null).MinBy(hero => hero.Def.HealsAtCamp);

    /// <summary>Held up by monsters. Nothing stops a hero who panics.</summary>
    private bool IsHeld(Hero hero) => Activity != HeroState.PANIC && _world?.IsHeld(hero.Position) == true;

    private double Attention(Hero hero) => hero.Baited || IsHeld(hero) ? _tuning.Value("hero.fight.sightMult") : (hero.Alert, Activity) switch
    {
        (null, HeroState.COMBAT_ENGAGED) => _tuning.Value("hero.fight.sightMult"),
        (null, HeroState.CAMP_RECOVERY) when IsResting => hero == Watch ? 1 : 0,
        _ => 1,
    };

    /// <summary>Loot stays with the body. When too few are left, the rest drop theirs and run.</summary>
    private void Fall(Hero fallen)
    {
        DropLoot(fallen);
        (fallen.BaitedSeconds, fallen.RageSeconds, fallen.KnockedOutSeconds, fallen.OffBalanceSeconds) = (0, 0, 0, 0);
        Fell?.Invoke(fallen);
        if (Activity == HeroState.PANIC || Heroes.Count(hero => hero.Fallen) < _panicFallen)
        {
            return;
        }

        LoseHeart();
    }

    /// <summary>They drop everything and run for the way they came in.</summary>
    private protected void LoseHeart()
    {
        Activity = HeroState.PANIC;
        foreach (var hero in Heroes.Where(hero => hero.Active))
        {
            DropLoot(hero);
            hero.Alert = null;
            hero.OnRoute = null;
            hero.CuttingOff = false;
            hero.Meter = 0;
            hero.PathGoal = null;
            hero.BaitedSeconds = 0;
            hero.RageSeconds = 0;
        }
    }

    private void DropLoot(Hero hero)
    {
        foreach (var item in hero.Loot)
        {
            _world!.Drop(item, hero.Position.Tile);
        }

        hero.Loot.Clear();
    }

    /// <summary>Does this hero's part of what the squad is doing.</summary>
    private protected virtual void Carry(Hero hero, double slotM, double seconds)
    {
        if (Activity == HeroState.PANIC)
        {
            SetPath(hero, _map.Route[0]);
            Walk(hero, RunSpeed(hero) * seconds);
            hero.Gone = hero.Path.Count == 0;
            return;
        }

        if (Activity == HeroState.LOOT && IsLooter(hero))
        {
            FetchLoot(hero, slotM, seconds);
            return;
        }

        FollowRoute(hero, slotM, seconds);
        if (hero.OnRoute is null)
        {
            return;
        }

        if (Activity == HeroState.COMBAT_ENGAGED && _world!.MonstersIn(_nextRoom) is { } monsters && monsters != hero.Position)
        {
            hero.FacingDegrees = hero.Position.DirectionTo(monsters);
        }
        else if (IsResting && hero == Watch)
        {
            hero.FacingDegrees += 360 * seconds / _tuning.Value("hero.camp.watchTurnSeconds");
        }
    }

    /// <summary>Another hero takes over when the one fetching the loot goes after the goblin.</summary>
    private bool IsLooter(Hero hero)
    {
        if (_looter is not { Active: true, Alert: null })
        {
            _looter = hero;
            _activitySeconds = 0;
        }

        return _looter == hero;
    }

    private void FetchLoot(Hero hero, double slotM, double seconds)
    {
        // The goblin may have been quicker.
        var best = _world!.BestLootIn(_nextRoom);
        if (best is not null)
        {
            if (best.Item.InstanceId != _wanted?.Item.InstanceId)
            {
                _wanted = best;
                _activitySeconds = 0;
            }

            hero.RejoinAt = hero.OnRoute ?? hero.RejoinAt;
            hero.OnRoute = null;
            SetPath(hero, WorldPoint.MiddleOf(best.Tile));
            Walk(hero, WalkSpeed(hero) * seconds);
            if (hero.Path.Count > 0)
            {
                return;
            }

            _activitySeconds += seconds;
            if (_activitySeconds < _tuning.Value("hero.loot.seconds") - SlackM)
            {
                return;
            }

            _world.Take(best.Item);
            hero.Loot.Add(best.Item);
            if (++_tookHere < _itemsPerRoom && _world.BestLootIn(_nextRoom) is { } more)
            {
                (_wanted, _activitySeconds) = (more, 0);
                return;
            }
        }

        _tookHere = 0;
        _looter = null;
        if (hero.OnRoute is null)
        {
            StartReturn(hero, slotM);
        }

        Start(HeroState.CAMP_RECOVERY);
    }

    private protected void FollowRoute(Hero hero, double slotM, double seconds)
    {
        var metres = RunSpeed(hero) * seconds;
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

    private protected double WalkSpeed(Hero hero) => _routeSpeed * SlowMult(hero) * GroundMult(hero);

    private double RunSpeed(Hero hero) => hero.ChaseMetresPerSecond * SlowMult(hero) * GroundMult(hero) *
        (hero.Alert == HeroState.GOBLIN_HUNT ? _huntSpeed : 1);

    private double GroundMult(Hero hero) => _flooded.Contains(hero.Position.Tile) ? _tuning.Value("mood.flooded.speedMult") : 1;

    private double SlowMult(Hero hero) => hero.SlowSeconds > 0 ? _tuning.Value("perk.dust.speedMult") : 1;

    /// <summary>Tunnels count as solid, so nobody can strike into or out of one.</summary>
    private bool IsInReach(Hero hero, WorldPoint point, double metres) =>
        hero.Position.DistanceTo(point) <= metres && _map.CanSee(hero.Position, point);

    private protected void SetPath(Hero hero, WorldPoint goal)
    {
        // The goblin's tile is close enough, and saves finding a new path at every step.
        if (hero.PathGoal is { } current && current.Tile == goal.Tile)
        {
            return;
        }

        hero.PathGoal = goal;
        var around = WayAround(hero, goal);
        hero.CuttingOff = around is not null;
        hero.Path = HeroMap.WithoutStepBack(hero.Position, around ?? _map.FindPath(hero.Position, goal));
    }

    private IReadOnlyList<WorldPoint>? WayAround(Hero hero, WorldPoint goal)
    {
        if (!_canCutOff || !hero.Def.CutsOff || hero.Raging || hero.Alert != HeroState.GOBLIN_HUNT)
        {
            return null;
        }

        var chaser = Heroes
            .Where(other => other != hero && other.Active && other.Alert == HeroState.GOBLIN_HUNT)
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
    private protected static double Walk(Hero hero, double metres)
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

    private protected double SlotM(int index) =>
        Math.Max(Math.Clamp(_lineFromM - (index * _closeUpM), 0, ProgressM), (Activity == HeroState.CAMP_RECOVERY && CampStinks ? OutsideCampM : ProgressM) - (index * _spacing));

    /// <summary>How far along the route the middle of a main room is.</summary>
    private protected double StopM(int room) => _routeM[_map.Stops[room]];

    /// <summary>The last spot on the route before the camp's room.</summary>
    private double OutsideCampM
    {
        get
        {
            var index = _map.Stops[_nextRoom];
            while (index > 0 && _dungeon.Rooms[_nextRoom].Contains(_map.Route[index].Tile))
            {
                index--;
            }

            return _routeM[index];
        }
    }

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
