using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// PROPOSED: supplies and treasures that the goblin throws, lays, uses where it stands or puts on another item, and
/// what they leave on the floor. That takes no time, so it also works while running. Food and drinks go through <see cref="GoblinOnFloor.Consume"/>.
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
    private readonly ValuationRules _valuation;
    private readonly Func<FloorNoise, int> _hear;
    private readonly Action _changed;
    private readonly List<FloorHazard> _hazards;
    private readonly List<WorldPoint> _marks;

    /// <param name="squads">The floor's own list, so that a squad that comes later counts too.</param>
    /// <param name="hear">Passes a noise on to the heroes, and says how many go to look.</param>
    /// <param name="changed">Saves the floor.</param>
    internal Supplies(
        Run run,
        RunFloor floor,
        GoblinOnFloor goblin,
        IReadOnlyList<HeroSquad> squads,
        MonstersOnFloor monsters,
        Tuning tuning,
        Func<FloorNoise, int> hear,
        Action changed)
    {
        _run = run;
        _floor = floor;
        _goblin = goblin;
        _squads = squads;
        _monsters = monsters;
        _tuning = tuning;
        _valuation = new ValuationRules(tuning);
        _hear = hear;
        _changed = changed;
        _hazards = [.. run.FloorNow?.Hazards ?? []];
        _marks = [.. run.FloorNow?.Marks ?? []];
        _goblin.IsHiddenFrom = HidesFrom;
        SpreadStench();
    }

    /// <summary>What lies or hangs on the floor.</summary>
    public IReadOnlyList<FloorHazard> Hazards => _hazards.AsReadOnly();

    /// <summary>Spots marked with chalk, the newest last.</summary>
    public IReadOnlyList<WorldPoint> Marks => _marks.AsReadOnly();

    /// <summary>Goes up when something on the floor has caught someone.</summary>
    internal int Changes { get; private set; }

    /// <summary>True for supplies that <see cref="Use"/> throws or lays.</summary>
    public static bool IsThrown(string defId) => defId is SupplyIds.FlashEgg or SupplyIds.DecoyCracker or
        SupplyIds.HolyWater or SupplyIds.LockAcid or TreasureIds.GoldTeeth || HazardFrom(defId) is not null;

    /// <summary>True for things that <see cref="Use"/> uses where the goblin stands, and that are not used up.</summary>
    public static bool IsUsedInPlace(string defId) => defId is SupplyIds.ChalkStub or TreasureIds.Runehammer;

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

    /// <summary>The Ooze that acid thrown at a spot would put to sleep, or null.</summary>
    public Monster? OozeAt(WorldPoint aim) => _monsters.OozeNear(LandingSpot(aim));

    /// <summary>
    /// Throws a carried supply at a spot, lays it at the goblin's feet, or uses it where the goblin stands. What is
    /// thrown or laid is used up, whether it hits anyone or not. Only acid stays in the sack when there is no Ooze to
    /// hit, because it also opens doors. Drops any task.
    /// </summary>
    /// <returns>False when the item cannot be used like that, or it is too soon after the last one.</returns>
    public bool Use(string instanceId, WorldPoint aim)
    {
        if (!double.IsFinite(aim.X) || !double.IsFinite(aim.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(aim), aim, "Must be finite.");
        }

        var spot = LandingSpot(aim);
        if (Carried(instanceId) is not { } id || !(IsThrown(id) || IsUsedInPlace(id)) ||
            (id == SupplyIds.LockAcid && _monsters.OozeNear(spot) is null) ||
            !(id == TreasureIds.Runehammer ? _goblin.StartSlam() : _goblin.StartUse()))
        {
            return false;
        }

        if (IsThrown(id))
        {
            _run.Use(instanceId);
        }

        switch (id)
        {
            case SupplyIds.ChalkStub:
                Mark();
                break;
            case TreasureIds.Runehammer:
                Slam();
                break;
            case TreasureIds.GoldTeeth:
                Scatter(spot);
                break;
            case SupplyIds.LockAcid:
                _monsters.PutToSleep(_monsters.OozeNear(spot)!);
                break;
            case SupplyIds.FlashEgg:
                Flash(_goblin.Position.DirectionTo(aim));
                break;
            case SupplyIds.DecoyCracker:
                Fooled(_hear(new FloorNoise(spot, _tuning.Value("use.decoy.noiseM"))));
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

    /// <summary>True for something carried that the Junk Thrower trick can throw: anything but coins and what a curse holds.</summary>
    public bool IsJunk(SackItem item) => _run.Perks.Has(TrickId.JUNK_THROWER) && !item.Placement.Locked && item.Def.Stack?.Unit != StackUnit.GOLD;

    /// <summary>What the goblin would miss least, or null when it has nothing to throw. Supplies and the secret pocket come last.</summary>
    public SackItem? Junk => _run.Sack.Items.Where(IsJunk)
        .OrderBy(item => item.Area == SackArea.SECRET_POCKET || !Run.HasCondition(item.Def))
        .ThenBy(item => _valuation.GrossGP(new LootItem(item.Def, item.Instance)))
        .FirstOrDefault();

    /// <summary>The first hero in the way of something thrown at a spot, or null.</summary>
    public Hero? HeroInTheWay(WorldPoint aim) => InTheWay(LandingSpot(aim))?.Hero;

    /// <summary>
    /// Throws anything at a spot, see <see cref="IsJunk"/>. The first hero in its way falls, except the Vanguard. The thing
    /// shatters where it lands. Drops any task.
    /// </summary>
    /// <returns>False when it cannot be thrown, or it is too soon after the last one.</returns>
    public bool ThrowJunk(string instanceId, WorldPoint aim)
    {
        var item = _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId);
        if (item is null || !IsJunk(item) || !_goblin.StartUse())
        {
            return false;
        }

        var spot = LandingSpot(aim);
        var hit = InTheWay(spot);
        _run.Smash(instanceId, (hit?.Hero.Position ?? spot).Tile);
        if (hit is { } struck && struck.Hero.Def.CanBeKnockedOver)
        {
            struck.Squad.Trip(struck.Hero, _tuning.Value("trick.junk.downSeconds"));
        }

        _changed();
        return true;
    }

    /// <summary>
    /// Breaks a carried Effigy Hex over the nearest squad, however far away it is. It is used up. Drops any task.
    /// </summary>
    /// <returns>False when it is no hex, it would do nothing, or it is too soon after the last supply.</returns>
    public bool CastHex(string instanceId, HexKind kind)
    {
        if (Carried(instanceId) != SupplyIds.EffigyHex || !CanHex(kind) || !_goblin.StartUse())
        {
            return false;
        }

        var squad = Hexed!;
        var body = BodyNear(squad);
        _run.Use(instanceId);
        switch (kind)
        {
            case HexKind.CORPSE_TWITCH:
                Fooled(squad.Lure(body!.Value));
                break;
            case HexKind.LEAD_MARROW:
                foreach (var hero in squad.Heroes)
                {
                    squad.Slow(hero, _tuning.Value("use.hex.slowSeconds"));
                }

                break;
            default:
                squad.Enrage(_tuning.Value("use.hex.rageSeconds"));
                break;
        }

        _changed();
        return true;
    }

    /// <summary>True when there are heroes left to hex, and for a twitching body also a body.</summary>
    public bool CanHex(HexKind kind) => Hexed is { } squad && (kind != HexKind.CORPSE_TWITCH || BodyNear(squad) is not null);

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

    private (HeroSquad Squad, Hero Hero)? InTheWay(WorldPoint spot)
    {
        var (from, metres) = (_goblin.Position, _goblin.Position.DistanceTo(spot));
        return HeroesUp
            .Select(entry => (entry.Squad, entry.Hero, Along: metres == 0 ? 0 : Math.Clamp(
                (((entry.Hero.Position.X - from.X) * (spot.X - from.X)) + ((entry.Hero.Position.Y - from.Y) * (spot.Y - from.Y))) / metres,
                0,
                metres)))
            .Where(entry => entry.Hero.Position.DistanceTo(from.Toward(spot, entry.Along)) <= _tuning.Value("trick.junk.hitM") &&
                _goblin.Map.CanSee(from, entry.Hero.Position))
            .OrderBy(entry => entry.Along)
            .Select(entry => ((HeroSquad, Hero)?)(entry.Squad, entry.Hero))
            .FirstOrDefault();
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

    /// <summary>The squad with the hero nearest to the goblin.</summary>
    private HeroSquad? Hexed => HeroesUp.OrderBy(entry => entry.Hero.Position.DistanceTo(_goblin.Position))
        .Select(entry => entry.Squad).FirstOrDefault();

    /// <summary>The body closest to the first of a squad, fallen heroes included.</summary>
    private WorldPoint? BodyNear(HeroSquad squad)
    {
        var first = squad.Heroes.First(hero => !hero.Fallen && !hero.Gone).Position;
        return _floor.Contents.Mess.Where(mess => mess.Kind == FightMessKind.BODY).Select(mess => WorldPoint.MiddleOf(mess.Tile))
            .Concat(_squads.SelectMany(other => other.Heroes).Where(hero => hero.Fallen).Select(hero => hero.Position))
            .OrderBy(spot => spot.DistanceTo(first))
            .Select(spot => (WorldPoint?)spot)
            .FirstOrDefault();
    }

    /// <summary>The nearest heroes stop to pick up the teeth, even those who chase the goblin.</summary>
    private void Scatter(WorldPoint spot)
    {
        var nearest = HeroesUp
            .Where(entry => entry.Hero.Position.DistanceTo(spot) <= _tuning.Value("use.teeth.radiusM") &&
                _goblin.Map.CanSee(spot, entry.Hero.Position))
            .OrderBy(entry => entry.Hero.Position.DistanceTo(spot))
            .Take((int)_tuning.Value("use.teeth.heroes")).ToArray();
        foreach (var (squad, hero, _) in nearest)
        {
            squad.Bait(hero, _tuning.Value("use.teeth.seconds"));
        }

        Fooled(nearest.Length);
    }

    private void Fooled(int heroes) => _run.Achieve(TrickId.LOUD_MOUTH, heroes);

    private void Mark()
    {
        _marks.Add(_goblin.Position);
        if (_marks.Count > _tuning.Value("use.chalk.marks"))
        {
            _marks.RemoveAt(0);
        }
    }

    /// <summary>Everyone near the goblin falls, except the Vanguard. It is loud.</summary>
    private void Slam()
    {
        var (radius, seconds) = (_tuning.Value("use.slam.radiusM"), _tuning.Value("use.slam.fallSeconds"));
        foreach (var (squad, hero, _) in HeroesUp.Where(entry =>
            entry.Hero.Def.CanBeKnockedOver && _goblin.CanSee(entry.Hero.Position, radius)))
        {
            squad.Trip(hero, seconds);
        }

        foreach (var monster in _monsters.All.Where(monster =>
            monster.Mood == MonsterMood.ANGRY && _goblin.CanSee(monster.Position, radius)))
        {
            _monsters.Stun(monster, seconds);
        }

        _hear(new FloorNoise(_goblin.Position, _tuning.Value("use.slam.noiseM")));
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

    private IEnumerable<(HeroSquad Squad, Hero Hero, string Name)> HeroesUp => MonstersOnFloor.HeroesUp(_squads);

    private string? Carried(string instanceId) =>
        _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId)?.Def.Id;
}
