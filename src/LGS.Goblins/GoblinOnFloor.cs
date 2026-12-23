using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>What the player wants during one step.</summary>
/// <param name="X">With <paramref name="Y"/>, the direction to move in. Its length does not matter; 0, 0 stands still.</param>
/// <param name="Stance">SPRINT falls back to walking when the goblin is too loaded or worn out.</param>
public readonly record struct GoblinInput(double X, double Y, Stance Stance)
{
    public static readonly GoblinInput Wait = new(0, 0, Stance.STILL);
}

public enum GoblinTask { PICK_UP, OPEN_PASSAGE, MEND_SACK, CONSUME }

public enum OpeningMethod
{
    /// <summary>Any goblin, on a cracked wall.</summary>
    SMASH,

    /// <summary>Any goblin with a Pry-Bar, on a bolted shortcut.</summary>
    PRY_BAR,

    /// <summary>The Pry-Rat, on a bolted shortcut.</summary>
    BARE_HANDS,

    /// <summary>Any goblin with Lock-Melting Acid, on a bolted shortcut. Uses up the vial.</summary>
    ACID,
}

/// <summary>A single loud sound. Pass it on to <see cref="HeroSquad.Hear"/>.</summary>
public sealed record FloorNoise(WorldPoint At, double RadiusM);

/// <summary>Loot the goblin can reach.</summary>
public sealed record LootOnFloor(ItemInstance Item, GridPoint Tile);

/// <summary>
/// PROPOSED: the player's goblin on one floor. It moves, tires, wears out and mends its sack, eats and drinks, picks
/// loot up, finds and opens the hidden passage, and leaves by the dumbwaiter or the stairs. Changes to the sack and the
/// floor go through <see cref="Run"/>, so they are saved. Make a new one for each floor.
/// </summary>
public sealed class GoblinOnFloor
{
    // Keeps many small steps from ending just short of a limit.
    private const double Tolerance = 1e-9;

    private const string PryBarId = "099";
    private const string AcidId = "081";
    private const string RepairKitId = "100";
    private const string HookKnifeId = "101";
    private const string AntivenomId = "091";

    private readonly Campaign _campaign;
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly GoblinVariantDef _goblin;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly GoblinMap _map;
    private readonly LoadRules _load;
    private readonly MovementRules _movement;
    private readonly StaminaRules _staminaRules;
    private readonly NoiseRules _noise;
    private readonly SackContactResolver _contacts;
    private readonly SeamTearRules _seams;
    private readonly double _reachM;
    private readonly double _callSeconds;
    private Work? _work;
    private double? _sinceCall;
    private double _loadWhenCalled;
    private double _overloadedM;
    private double _nextStabSeconds;
    private bool _crouched;

    /// <param name="floor">The floor the campaign's run is on, rebuilt from the run's seed and starting Heat.</param>
    public GoblinOnFloor(Campaign campaign, RunFloor floor, CatalogBundle catalog, Tuning tuning)
    {
        _campaign = campaign;
        _run = campaign.Run ?? throw new ArgumentException("The goblin is at home.", nameof(campaign));
        if (floor.Dungeon.FloorNumber != _run.Floor || floor.Dungeon.Seed != _run.Seed)
        {
            throw new ArgumentException("This is not the floor the run is on.", nameof(floor));
        }

        _floor = floor;
        _goblin = catalog.GoblinVariants[_run.Goblin];
        _catalog = catalog;
        _tuning = tuning;
        _load = new LoadRules(tuning);
        _movement = new MovementRules(tuning);
        _staminaRules = new StaminaRules(tuning);
        _noise = new NoiseRules(tuning);
        _callSeconds = tuning.Value("exit.callSeconds");
        _contacts = new SackContactResolver(tuning);
        _seams = new SeamTearRules(tuning);
        // Only a goblin too big for vents needs two tiles.
        var small = _goblin.Ventilation.OneTileVents;
        var width = tuning.Value(small ? "movement.bodyWidthM" : "movement.bodyWidthHobgoblinM");
        _reachM = (width / 2) + tuning.Value("movement.reachM");
        _map = new GoblinMap(floor.Dungeon, _goblin.Ventilation, width, _run.PassageOpen);
        var start = floor.Dungeon.Rooms[0].Center;
        Position = small
            ? WorldPoint.MiddleOf(start)
            : new WorldPoint((start.X + 1) * WorldPoint.TileM, (start.Y + 1) * WorldPoint.TileM);
        Stamina = _staminaRules.Full;
        if (_run.FloorNow?.Hunted is { } hunted && _map.Fits(hunted.Position))
        {
            Position = hunted.Position;
            Stamina = hunted.Stamina;
        }

        LookForPassage();
    }

    /// <summary>Where it can go. Open the hidden passage with <see cref="Open"/>, never here.</summary>
    public GoblinMap Map => _map;

    public WorldPoint Position { get; private set; }

    public Stamina Stamina { get; private set; }

    /// <summary>What it did in the last step, which can differ from what the player asked for.</summary>
    public Stance Stance { get; private set; } = Stance.STILL;

    /// <summary>Low, whether it moves or not.</summary>
    public bool Crouched => _crouched;

    /// <summary>A carried curse bars the way into vents. A goblin already in one can still crawl out.</summary>
    public bool KeptOutOfVents => CurseRules.Carried<VentLockCurseEffect>(_run.Sack).Any();

    internal bool InCanal => _map.GroundAt(Position) == Ground.CANAL;

    internal GoblinVariantDef Variant => _goblin;

    public LoadProfile Load => _load.Evaluate(_run.Sack.CarriedKg, _goblin.SafeLoadKg);

    /// <summary>Null when it is not busy with anything.</summary>
    public GoblinTask? Task => _work?.Task;

    /// <summary>How much of the task is done, from 0 to 1.</summary>
    public double TaskProgress => _work is null ? 0 : _work.Seconds / _work.TotalSeconds;

    /// <summary>How the last finished pick-up went. A refused item stays on the floor. Null when a hero took it first.</summary>
    public SackResult? LastPickUp { get; private set; }

    /// <summary>What it picked up during the last step, and from where.</summary>
    internal LootOnFloor? JustTook { get; private set; }

    /// <summary>The last time the sack tore on this floor, or null.</summary>
    public SeamTear? LastTear { get; private set; }

    /// <summary>True once the goblin has noticed this floor's hidden passage.</summary>
    public bool PassageSpotted { get; private set; }

    public bool PassageOpen => _map.PassageOpen;

    public bool DumbwaiterCalled => _sinceCall is not null;

    /// <summary>It stays once it has arrived.</summary>
    public bool DumbwaiterHere => _sinceCall >= _callSeconds - Tolerance;

    /// <summary>What heroes could notice right now.</summary>
    public GoblinPresence Presence
    {
        get
        {
            var sack = _contacts.Resolve(
                [.. _run.Sack.ItemsIn(SackArea.MAIN).Select(item => PackedItem.From(item.Def, item.Instance))]);
            var moving = _noise.RadiusM(Load, sack, _goblin, Stance);
            if (Stance == Stance.SPRINT)
            {
                moving = Math.Max(moving, CurseRules.SprintNoiseM(_run.Sack));
            }

            var posture = _crouched ? Posture.CROUCH : Posture.STAND;
            return new GoblinPresence(
                Position, DetectionRules.Visibility(_goblin, posture), Math.Max(moving, _work?.NoiseM ?? 0))
            {
                PutsOutLightM = CurseRules.Carried<TorchSnubCurseEffect>(_run.Sack).Select(curse => curse.RadiusM).DefaultIfEmpty(0).Max(),
            };
        }
    }

    /// <summary>Everything within reach: generated loot not yet taken, and items dropped here.</summary>
    public IReadOnlyList<LootOnFloor> LootInReach =>
    [
        .. _floor.Contents.Loot
            .Where(loot => !_run.Taken.Contains(loot.Item.InstanceId))
            .Select(loot => new LootOnFloor(loot.Item, loot.Tile))
            .Concat(_run.Dropped.Select(dropped => new LootOnFloor(dropped.Item, dropped.Tile)))
            .Where(loot => InReach(loot.Tile)),
    ];

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s. Moving cancels a task.</summary>
    /// <returns>The crash of a sack that tore during this step, or null.</returns>
    public FloorNoise? Step(double seconds, GoblinInput input)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        JustTook = null;
        var load = Load;
        var length = Math.Sqrt((input.X * input.X) + (input.Y * input.Y));
        var ground = _map.GroundAt(Position);
        var low = ground is Ground.VENT or Ground.RAFTERS;
        Stance = length == 0 || input.Stance == Stance.STILL ? Stance.STILL
            : low || input.Stance == Stance.CROUCH ? Stance.CROUCH
            : input.Stance == Stance.SPRINT && StaminaRules.CanSprint(Stamina, load) ? Stance.SPRINT
            : Stance.WALK;

        // Waiting keeps the posture, so a crouched goblin stays low until it is told to stand.
        _crouched = low || input.Stance == Stance.CROUCH || (_crouched && input.Stance == Stance.STILL);

        FloorNoise? crash = null;
        if (Stance != Stance.STILL)
        {
            _work = null;
            var metres = seconds * (ground == Ground.CANAL ? _tuning.Value("movement.canalPct") / 100 : 1) * Stance switch
            {
                Stance.CROUCH => _movement.Crouch(load),
                Stance.SPRINT => _movement.Sprint(load),
                _ => _movement.Walk(load),
            };
            var before = Position;
            Position = _map.Move(
                before, input.X / length * metres, input.Y / length * metres, vents: !KeptOutOfVents || _map.IsInVent(before));
            crash = WearSack(before.DistanceTo(Position));
        }

        Stamina = _staminaRules.Step(Stamina, seconds, Stance, load, _goblin.StaminaRegenMult);
        _sinceCall += seconds;
        _nextStabSeconds = Math.Max(0, _nextStabSeconds - seconds);
        LookForPassage();
        if (_work is not null)
        {
            _work.Seconds += seconds;
            if (_work.Seconds >= _work.TotalSeconds - Tolerance)
            {
                var finish = _work.Finish;
                _work = null;
                finish();
            }
        }

        return crash;
    }

    /// <summary>
    /// How long it takes to pick loot up. Armour that still lies next to a body has to be pulled off it
    /// first, which a Hook Knife speeds up. Anything that was picked up before is loose.
    /// </summary>
    public double SecondsToTake(LootOnFloor loot)
    {
        var loose = _tuning.Value("loot.pickUpSeconds");
        if (_catalog.Items[loot.Item.DefId].StripSeconds is not { } strip ||
            _run.Dropped.Any(dropped => dropped.Item.InstanceId == loot.Item.InstanceId) ||
            !_floor.Contents.IsBesideABody(loot.Tile))
        {
            return loose;
        }

        return Math.Max(loose, strip * (Carried(HookKnifeId) is null ? 1 : _tuning.Value("loot.strip.hookKnifeMult")));
    }

    /// <summary>Starts to put loot in the sack. Stand still until it is done.</summary>
    /// <returns>False when the item is out of reach.</returns>
    public bool PickUp(string instanceId, SackArea area, GridPoint origin, int rotation) =>
        StartPickUp(instanceId, loot => _run.Take(loot.Item, area, origin, rotation));

    /// <summary>Starts to add a stack on the floor to one in the sack.</summary>
    /// <returns>False when the stack is out of reach.</returns>
    public bool PickUpOnto(string instanceId, string intoId) =>
        StartPickUp(instanceId, loot => _run.TakeOnto(loot.Item, loot.Tile, intoId));

    /// <summary>Ways to open the hidden passage from here. Empty when it is out of reach, unseen or already open.</summary>
    public IReadOnlyList<OpeningMethod> WaysToOpen()
    {
        if (!PassageSpotted || PassageOpen || !_map.PassageMouths.Any(mouth => mouth.Any(InReach)))
        {
            return [];
        }

        if (_floor.Dungeon.HiddenPassage!.Kind == HiddenPassageKind.CRACKED_WALL)
        {
            return [OpeningMethod.SMASH];
        }

        var ways = new List<OpeningMethod>();
        if (_goblin.Id == GoblinVariantId.PRY_RAT)
        {
            ways.Add(OpeningMethod.BARE_HANDS);
        }

        if (Carried(PryBarId) is not null)
        {
            ways.Add(OpeningMethod.PRY_BAR);
        }

        if (Carried(AcidId) is not null)
        {
            ways.Add(OpeningMethod.ACID);
        }

        return ways;
    }

    /// <summary>Starts to open the hidden passage. Stand still until it is done. It then stays open.</summary>
    /// <returns>False when that way is not possible here.</returns>
    public bool Open(OpeningMethod method)
    {
        if (!WaysToOpen().Contains(method))
        {
            return false;
        }

        var (seconds, noise) = method switch
        {
            OpeningMethod.SMASH => ("hidden.smash.seconds", "hidden.smash.noiseM"),
            OpeningMethod.PRY_BAR => ("hidden.pryBar.seconds", "hidden.bolt.noiseM"),
            OpeningMethod.BARE_HANDS => ("hidden.bareHands.seconds", "hidden.bolt.noiseM"),
            _ => ("hidden.acid.seconds", "hidden.acid.noiseM"),
        };
        _work = new Work(GoblinTask.OPEN_PASSAGE, _tuning.Value(seconds), _tuning.Value(noise), () =>
        {
            // The sack can change while the goblin works.
            var acid = method == OpeningMethod.ACID ? Carried(AcidId) : null;
            if (method == OpeningMethod.ACID && acid is null)
            {
                return;
            }

            _run.OpenPassage(acid);
            _map.OpenPassage();
        });
        return true;
    }

    /// <summary>Starts to mend the sack with a carried repair kit. Stand still until it is done.</summary>
    /// <returns>False when it has no kit or the sack has no wear.</returns>
    public bool MendSack()
    {
        if (_run.SackDurability >= _run.Perks.NewSack || Carried(RepairKitId) is null)
        {
            return false;
        }

        _work = new Work(GoblinTask.MEND_SACK, _tuning.Value("sack.kit.seconds"), 0, () =>
        {
            // The sack can change while the goblin works.
            if (Carried(RepairKitId) is { } kit)
            {
                _run.MendSack(kit, _tuning.Value("sack.kit.mend"));
            }
        });
        return true;
    }

    /// <summary>True for something carried that it could eat or drink now, and that would do something.</summary>
    public bool CanConsume(string instanceId) => _run.PoisonSeconds > 0 &&
        _run.Sack.Items.Any(item => item.Instance.InstanceId == instanceId && item.Def.Id == AntivenomId);

    /// <summary>Starts to eat or drink something it carries. Stand still until it is done.</summary>
    /// <returns>False when that would do nothing.</returns>
    public bool Consume(string instanceId)
    {
        if (!CanConsume(instanceId))
        {
            return false;
        }

        _work = new Work(GoblinTask.CONSUME, _tuning.Value("use.consumeSeconds"), 0, () =>
        {
            // It can be dropped, or the poison can wear off, while the goblin chews.
            if (CanConsume(instanceId))
            {
                _run.CurePoison(instanceId);
            }
        });
        return true;
    }

    /// <summary>Stabs the nearest hero in reach. Drops any task. The Hobgoblin has no shiv.</summary>
    /// <returns>The hero it struck, or null when it cannot stab yet or nobody is in reach.</returns>
    public Hero? Stab(IEnumerable<HeroSquad> squads)
    {
        if (_goblin.Id == GoblinVariantId.HOBGOBLIN || _nextStabSeconds > Tolerance)
        {
            return null;
        }

        var struck = squads.Select(squad => squad.Stab(Position)).FirstOrDefault(hero => hero is not null);
        if (struck is not null)
        {
            _work = null;
            _nextStabSeconds = _tuning.Value("shiv.seconds");
        }

        return struck;
    }

    /// <summary>Calls the dumbwaiter. It comes on its own, so the goblin can wait elsewhere.</summary>
    /// <returns>The bell, or null when it is out of reach or already called.</returns>
    public FloorNoise? CallDumbwaiter()
    {
        var tile = _floor.Population.WayHome.Tile;
        if (DumbwaiterCalled || !InReach(tile))
        {
            return null;
        }

        _sinceCall = 0;
        _loadWhenCalled = Load.Ratio;
        return new FloorNoise(WorldPoint.MiddleOf(tile), _tuning.Value("exit.bellM"));
    }

    public bool CanLeave(FloorExit exit) => exit == FloorExit.HOME
        ? DumbwaiterHere && InReach(_floor.Population.WayHome.Tile)
        : _floor.Population.WayDown is { } stairs && InReach(stairs.Tile);

    /// <summary>Leaves the floor for good. Check <see cref="CanLeave"/> first.</summary>
    /// <returns>What came home, or null when the run goes on.</returns>
    public RunResult? Leave(FloorExit exit, TaxStatus tax) => CanLeave(exit)
        ? _campaign.Leave(exit, tax, _loadWhenCalled)
        : throw new InvalidOperationException("The goblin cannot leave that way from here.");

    // Only distance covered while overloaded counts toward the next check.
    private FloorNoise? WearSack(double metres)
    {
        if (!_seams.IsAtRisk(Load.Ratio, _run.Perks.TearThresholdL))
        {
            return null;
        }

        var due = _seams.Advance(_overloadedM, metres);
        _overloadedM = due.CarryM;
        FloorNoise? crash = null;
        for (var i = 0; i < due.Count; i++)
        {
            var tear = _run.CheckSeam(_seams, Load.Ratio, Position.Tile);
            if (tear.Outcome.Torn)
            {
                LastTear = tear;
                crash = new FloorNoise(Position, tear.Outcome.CrashRadiusM);
            }
        }

        return crash;
    }

    private bool StartPickUp(string instanceId, Func<LootOnFloor, SackResult> take)
    {
        var loot = LootInReach.FirstOrDefault(loot => loot.Item.InstanceId == instanceId);
        if (loot is null)
        {
            return false;
        }

        _work = new Work(GoblinTask.PICK_UP, SecondsToTake(loot), 0, () =>
        {
            // A hero may have been quicker.
            LastPickUp = LootInReach.Any(left => left.Item.InstanceId == instanceId) ? take(loot) : null;
            JustTook = LastPickUp == SackResult.OK ? loot : null;
        });
        return true;
    }

    private void LookForPassage() => PassageSpotted = PassageSpotted || _map.PassageMouths.Any(mouth =>
        mouth.Any(tile => IsNear(tile, _tuning.Value("hidden.spotM"))));

    public bool InReach(GridPoint tile) => IsNear(tile, _reachM);

    private bool IsNear(GridPoint tile, double metres) =>
        Position.DistanceTo(WorldPoint.MiddleOf(tile)) <= metres && _map.CanSee(Position, tile);

    private string? Carried(string defId) =>
        _run.Sack.Items.FirstOrDefault(item => item.Def.Id == defId)?.Instance.InstanceId;

    private sealed class Work(GoblinTask task, double totalSeconds, double noiseM, Action finish)
    {
        public GoblinTask Task { get; } = task;

        public double TotalSeconds { get; } = totalSeconds;

        public double NoiseM { get; } = noiseM;

        public Action Finish { get; } = finish;

        public double Seconds { get; set; }
    }
}
