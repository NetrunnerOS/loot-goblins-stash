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

public enum GoblinTask { PICK_UP, OPEN_PASSAGE, MEND_SACK, CONSUME, STEAL, CRUSH, SET_TRAP }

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

    private const string RepairKitId = "100";
    private const string HookKnifeId = "101";

    private readonly Campaign? _campaign;
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly GoblinVariantDef _goblin;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly GoblinMap _map;
    private readonly LoadRules _load;
    private readonly MovementRules _movement;
    private readonly StaminaRules _staminaRules;
    private readonly FoodRules _food;
    private readonly NoiseRules _noise;
    private readonly SackContactResolver _contacts;
    private readonly SeamTearRules _seams;
    private readonly ValuationRules _valuation;
    private readonly double _reachM;
    private readonly TunnelCrawl? _crawl;
    private Work? _work;
    private double? _sinceCall;
    private double _loadWhenCalled;
    private double _overloadedM;
    private double _nextStabSeconds;
    private double _sprintedSeconds;
    private bool _crouched;

    /// <param name="floor">The floor the campaign's run is on, rebuilt from the run's seed and starting Heat.</param>
    public GoblinOnFloor(Campaign campaign, RunFloor floor, CatalogBundle catalog, Tuning tuning)
        : this(campaign.Run ?? throw new ArgumentException("The goblin is at home.", nameof(campaign)), floor, catalog, tuning)
    {
        _campaign = campaign;
        _crawl = new TunnelCrawl(floor.Dungeon, _run.Crawled);
        _crawl.Enter(Position.Tile);
    }

    /// <summary>A goblin that defends its home. It cannot leave, and does not open the hidden door for anyone.</summary>
    public GoblinOnFloor(Run defender, RunFloor floor, CatalogBundle catalog, Tuning tuning)
    {
        _run = defender;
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
        _food = new FoodRules(tuning);
        _noise = new NoiseRules(tuning);
        _contacts = new SackContactResolver(tuning);
        _seams = new SeamTearRules(tuning);
        _valuation = new ValuationRules(tuning);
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

    /// <summary>Lying still as a "dead goblin". It ends as soon as it moves or does anything.</summary>
    public bool PlayingDead { get; private set; }

    /// <summary>Until it can play dead again.</summary>
    public double PossumSeconds { get; private set; }

    /// <summary>Until it can put out a light again.</summary>
    public double DartSeconds { get; private set; }

    /// <summary>Until it can throw, lay or wrap something again.</summary>
    public double UseSeconds { get; private set; }

    /// <summary>Until it can throw its voice again.</summary>
    public double VoiceSeconds { get; private set; }

    /// <summary>Until it can slam its Runehammer again.</summary>
    public double SlamSeconds { get; private set; }

    /// <summary>
    /// A Wisp-Lantern in the sack gives off a little light, unless it touches something soft. Heroes notice the goblin
    /// sooner in the dark, and it sees further along corridors and tunnels.
    /// </summary>
    public bool Glows => _run.Sack.Items.Any(item => item.Def.Id == TreasureIds.WispLantern && !_run.Sack.TouchesCloth(item));

    /// <summary>In a stench it cannot catch its breath. A tonic still helps.</summary>
    public bool InStench { get; internal set; }

    /// <summary>True for a spot from which smoke hides the goblin.</summary>
    internal Predicate<WorldPoint> IsHiddenFrom { get; set; } = _ => false;

    /// <summary>True while a hero is after it.</summary>
    internal Func<bool> IsHunted { get; set; } = () => false;

    /// <summary>Set for a goblin that can ward off blows. See <see cref="GoblinPresence.Parries"/>.</summary>
    internal Func<Hero, bool>? Parries { get; set; }

    /// <summary>Until it can run a hero over again.</summary>
    public double ChargeSeconds { get; private set; }

    /// <summary>How long it still sprints silently and strips bodies faster, after a hero has fallen.</summary>
    public double FrenzySeconds { get; private set; }

    /// <summary>Heavy, and fast for long enough to run a hero over.</summary>
    internal bool CanRunOver => _run.Perks.Has(PerkIds.ShoulderCharge) && ChargeSeconds <= Tolerance &&
        _sprintedSeconds >= _tuning.Value("perk.charge.sprintSeconds") - Tolerance &&
        LoadRatio >= _tuning.Value("perk.charge.minL") - Tolerance;

    /// <summary>A carried curse bars the way into vents. A goblin already in one can still crawl out.</summary>
    public bool KeptOutOfVents => CurseRules.Carried<VentLockCurseEffect>(_run.Sack).Any();

    internal bool InCanal => _map.GroundAt(Position) == Ground.CANAL;

    internal GoblinVariantDef Variant => _goblin;

    /// <summary>What the load does to it. A goblin that <see cref="GoblinPerks.CarriesAnything"/> never feels more than the safe load.</summary>
    public LoadProfile Load => _load.Evaluate(
        _run.Perks.CarriesAnything ? Math.Min(_run.Sack.CarriedKg, _run.Perks.SafeLoadKg) : _run.Sack.CarriedKg, _run.Perks.SafeLoadKg);

    /// <summary>Carried weight divided by the safe load, whether the goblin feels it or not.</summary>
    public double LoadRatio => LoadRules.Ratio(_run.Sack.CarriedKg, _run.Perks.SafeLoadKg);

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
    public bool DumbwaiterHere => _sinceCall >= _run.Perks.CallSeconds - Tolerance;

    /// <summary>What heroes could notice right now.</summary>
    public GoblinPresence Presence
    {
        get
        {
            var sack = _contacts.Resolve(_run.Sack);
            var moving = Stance == Stance.SPRINT && FrenzySeconds > 0 ? 0 : _noise.RadiusM(Load, sack, _goblin, Stance);
            if (Stance == Stance.SPRINT)
            {
                moving = Math.Max(moving, CurseRules.SprintNoiseM(_run.Sack));
            }

            // The chakram hums even while the goblin stands still.
            if (_run.Sack.Items.Any(item =>
                item.Def.Id == TreasureIds.ClockworkChakram && item.Instance.Wrap is null && !_run.Sack.TouchesCloth(item)))
            {
                moving += _tuning.Value("carry.chakram.humM");
            }

            var posture = _crouched ? Posture.CROUCH : Posture.STAND;
            return new GoblinPresence(
                Position,
                DetectionRules.Visibility(_goblin, posture),
                Math.Max(moving, _work?.NoiseM ?? 0) * _run.Perks.NoiseMult * EchoMult,
                PlayingDead)
            {
                PutsOutLightM = CurseRules.Carried<TorchSnubCurseEffect>(_run.Sack).Select(curse => curse.RadiusM).DefaultIfEmpty(0).Max(),
                ShadowSightMult = _run.Food.ShadowSeconds > 0 ? 0
                    : _crouched && Stance == Stance.STILL ? _run.Perks.ShadowSightMult : 1,
                Glow = Glows ? _tuning.Value("carry.lantern.glow") : 0,
                IsHiddenFrom = IsHiddenFrom,
                Parries = Parries,
                OneWithTheShadows = Stance == Stance.STILL && _run.Perks.Has(TrickId.LIVING_SHADOW),
                SmelledWithinM = _run.Perks.Has(TrickId.SWAMP_STINK) ? _tuning.Value("trick.stink.noticeM") : 0,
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

        PlayingDead = PlayingDead && Stance == Stance.STILL;

        // Waiting keeps the posture, so a crouched goblin stays low until it is told to stand.
        _crouched = low || PlayingDead || input.Stance == Stance.CROUCH || (_crouched && input.Stance == Stance.STILL);

        FloorNoise? crash = null;
        if (Stance != Stance.STILL)
        {
            _work = null;
            var haste = _run.Food.HasteSeconds > 0 ? _tuning.Value("use.haste.speedMult") : 1;
            var metres = seconds * _run.Perks.SpeedMult * GreedSpeedMult() * CursedSpeedMult * haste * ground switch
            {
                Ground.CANAL => _tuning.Value("movement.canalPct") / 100,
                Ground.FLOODED => _tuning.Value("mood.flooded.speedMult"),
                Ground.VENT => _run.Perks.VentSpeedMult,
                _ => 1,
            } * Stance switch
            {
                Stance.CROUCH => _movement.Crouch(load) * _run.Perks.CrouchSpeedMult,
                Stance.SPRINT => _movement.Sprint(load),
                _ => _movement.Walk(load),
            };
            var before = Position;
            Position = _map.Move(
                before, input.X / length * metres, input.Y / length * metres, vents: !KeptOutOfVents || _map.IsInVent(before));
            crash = WearSack(before.DistanceTo(Position));
            foreach (var tunnel in _crawl?.Enter(Position.Tile) ?? [])
            {
                _campaign!.CrawlTunnel(tunnel);
            }
        }

        Stamina = _staminaRules.Step(
            Stamina,
            seconds,
            Stance,
            load with { StaminaDrainMult = load.StaminaDrainMult * _run.Perks.SprintDrainMult },
            InStench ? 0 : _goblin.StaminaRegenMult);
        Stamina = _staminaRules.Restore(Stamina, _run.StepFood(seconds, _food));
        _sinceCall += seconds;
        _nextStabSeconds = Math.Max(0, _nextStabSeconds - seconds);
        _sprintedSeconds = Stance == Stance.SPRINT ? _sprintedSeconds + seconds : 0;
        PossumSeconds = Math.Max(0, PossumSeconds - seconds);
        DartSeconds = Math.Max(0, DartSeconds - seconds);
        UseSeconds = Math.Max(0, UseSeconds - seconds);
        VoiceSeconds = Math.Max(0, VoiceSeconds - seconds);
        SlamSeconds = Math.Max(0, SlamSeconds - seconds);
        ChargeSeconds = Math.Max(0, ChargeSeconds - seconds);
        FrenzySeconds = Math.Max(0, FrenzySeconds - seconds);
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
    /// first, which a Hook Knife and some perks speed up. Anything that was picked up before is loose. A Cave-Shroom
    /// speeds up all of it.
    /// </summary>
    public double SecondsToTake(LootOnFloor loot)
    {
        var loose = _tuning.Value("loot.pickUpSeconds");
        if (_catalog.Items[loot.Item.DefId].StripSeconds is not { } strip ||
            _run.Dropped.Any(dropped => dropped.Item.InstanceId == loot.Item.InstanceId) ||
            !_floor.Contents.IsBesideABody(loot.Tile))
        {
            return loose / WorkSpeedMult;
        }

        var knife = Carried(HookKnifeId) is null ? 1 : _tuning.Value("loot.strip.hookKnifeMult");
        var frenzy = FrenzySeconds > 0 ? _tuning.Value("perk.blood.stripSpeedMult") : 1;
        return Math.Max(loose, strip * knife * _run.Perks.StripTimeMult / frenzy) / WorkSpeedMult;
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
        if (_campaign is null || !PassageSpotted || PassageOpen || !_map.PassageMouths.Any(mouth => mouth.Any(InReach)))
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

        if (Carried(SupplyIds.PryBar) is not null)
        {
            ways.Add(OpeningMethod.PRY_BAR);
        }

        if (Carried(SupplyIds.LockAcid) is not null)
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
            OpeningMethod.SMASH => (
                Carried(TreasureIds.Runehammer) is null ? "hidden.smash.seconds" : "hidden.hammer.seconds", "hidden.smash.noiseM"),
            OpeningMethod.PRY_BAR => ("hidden.pryBar.seconds", "hidden.bolt.noiseM"),
            OpeningMethod.BARE_HANDS => ("hidden.bareHands.seconds", "hidden.bolt.noiseM"),
            _ => ("hidden.acid.seconds", "hidden.acid.noiseM"),
        };
        Start(GoblinTask.OPEN_PASSAGE, _tuning.Value(seconds) / WorkSpeedMult, () =>
        {
            var tool = method switch
            {
                OpeningMethod.PRY_BAR => SupplyIds.PryBar,
                OpeningMethod.ACID => SupplyIds.LockAcid,
                _ => null,
            };

            // The sack can change while the goblin works.
            var carried = tool is null ? null : Carried(tool);
            if (tool is not null && carried is null)
            {
                return;
            }

            _run.OpenPassage(carried, method == OpeningMethod.PRY_BAR ? (int)_tuning.Value("hidden.pryBar.uses") : 1);
            _map.OpenPassage();
        }, _tuning.Value(noise));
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

        Start(GoblinTask.MEND_SACK, _tuning.Value("sack.kit.seconds") / WorkSpeedMult, () =>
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
    public bool CanConsume(string instanceId) => _run.CanConsume(instanceId);

    /// <summary>Starts to eat or drink something it carries. Stand still until it is done.</summary>
    /// <returns>False when that would do nothing.</returns>
    public bool Consume(string instanceId)
    {
        if (!CanConsume(instanceId))
        {
            return false;
        }

        Start(GoblinTask.CONSUME, _tuning.Value("use.consumeSeconds"), () =>
        {
            // It can be dropped, or stop being useful, while the goblin chews.
            if (CanConsume(instanceId))
            {
                _run.Consume(instanceId, _food);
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
            Interrupt();
            _nextStabSeconds = _tuning.Value("shiv.seconds");
        }

        return struck;
    }

    /// <summary>Lies down and plays dead. Drops any task.</summary>
    /// <returns>False without the perk for it, or when it cannot do that again yet.</returns>
    public bool PlayDead()
    {
        if (!_run.Perks.Has(PerkIds.PlayPossum) || PlayingDead || PossumSeconds > Tolerance)
        {
            return false;
        }

        Interrupt();
        Stance = Stance.STILL;
        _crouched = true;
        PlayingDead = true;
        PossumSeconds = _tuning.Value("perk.possum.cooldownSeconds");
        return true;
    }

    /// <returns>False when it cannot throw again yet.</returns>
    internal bool ThrowDart()
    {
        if (DartSeconds > Tolerance)
        {
            return false;
        }

        Interrupt();
        DartSeconds = _tuning.Value("perk.dart.cooldownSeconds");
        return true;
    }

    /// <summary>True when it could throw its voice right now.</summary>
    public bool CanThrowVoice => _run.Perks.Has(TrickId.LOUD_MOUTH) && VoiceSeconds <= Tolerance;

    /// <summary>Where a voice thrown at a spot comes from: not too far away, and in front of any wall.</summary>
    public WorldPoint VoiceSpot(WorldPoint aim) =>
        _map.LastOpenSpot(Position, Position.Toward(aim, _tuning.Value("trick.loudMouth.rangeM")));

    /// <summary>Makes its voice come from somewhere else. It can go on with what it does, even with playing dead.</summary>
    /// <returns>The voice, or null when it cannot do that now.</returns>
    internal FloorNoise? ThrowVoice(WorldPoint aim)
    {
        if (!double.IsFinite(aim.X) || !double.IsFinite(aim.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(aim), aim, "Must be finite.");
        }

        if (!CanThrowVoice)
        {
            return null;
        }

        VoiceSeconds = _tuning.Value("trick.loudMouth.everySeconds");
        return new FloorNoise(VoiceSpot(aim), _tuning.Value("trick.loudMouth.noiseM") * EchoMult);
    }

    /// <returns>False when it is too soon to throw, lay or wrap something again.</returns>
    internal bool StartUse()
    {
        if (UseSeconds > Tolerance)
        {
            return false;
        }

        Interrupt();
        UseSeconds = _tuning.Value("use.everySeconds");
        return true;
    }

    /// <returns>False when it is too soon to slam again.</returns>
    internal bool StartSlam()
    {
        if (SlamSeconds > Tolerance || !StartUse())
        {
            return false;
        }

        SlamSeconds = _tuning.Value("use.slam.everySeconds");
        return true;
    }

    /// <summary>Spends stamina on a single effort. Drops any task.</summary>
    /// <returns>False when there is not enough left. Then nothing changes.</returns>
    internal bool Exert(double stamina)
    {
        if (StaminaRules.Spend(Stamina, stamina) is not { } left)
        {
            return false;
        }

        Interrupt();
        Stamina = left;
        return true;
    }

    internal void RanOver() => ChargeSeconds = _tuning.Value("perk.charge.cooldownSeconds");

    /// <summary>A hero has fallen somewhere on the floor.</summary>
    internal void SmellBlood()
    {
        if (_run.Perks.Has(PerkIds.BloodInTheWater))
        {
            FrenzySeconds = _tuning.Value("perk.blood.seconds");
        }
    }

    /// <summary>Starts a task that ends when the goblin has stood still for long enough. It replaces any other.</summary>
    internal void Start(GoblinTask task, double seconds, Action finish, double noiseM = 0)
    {
        Interrupt();
        _work = new Work(task, seconds, noiseM, finish);
    }

    /// <summary>Calls the dumbwaiter. It comes on its own, so the goblin can wait elsewhere.</summary>
    /// <returns>The bell, or null when it is broken, out of reach or already called.</returns>
    public FloorNoise? CallDumbwaiter()
    {
        var tile = _floor.Population.WayHome.Tile;
        if (_campaign is null || !_floor.HasWayHome || DumbwaiterCalled || !InReach(tile))
        {
            return null;
        }

        PlayingDead = false;
        _sinceCall = 0;
        _loadWhenCalled = LoadRatio;
        return Bell;
    }

    private FloorNoise Bell => new(WorldPoint.MiddleOf(_floor.Population.WayHome.Tile), _run.Perks.BellM * EchoMult);

    /// <summary>True next to a dumbwaiter that could take loot home without the goblin now.</summary>
    public bool CanSendBasket => _campaign is not null && _run.Perks.BasketCells > 0 && !_run.BasketSent && _floor.HasWayHome &&
        InReach(_floor.Population.WayHome.Tile);

    /// <summary>Sends loot home by the dumbwaiter. The goblin can still call it for itself, before or after.</summary>
    /// <returns>The bell, or null when that cannot go now. See <see cref="Run.CanSendBasket"/>.</returns>
    internal FloorNoise? SendBasket(IReadOnlyCollection<string> instanceIds)
    {
        if (!CanSendBasket || !_run.SendBasket(instanceIds))
        {
            return null;
        }

        Interrupt();
        return Bell;
    }

    public bool CanLeave(FloorExit exit) => _campaign is not null && (exit == FloorExit.HOME
        ? DumbwaiterHere && InReach(_floor.Population.WayHome.Tile)
        : _floor.Population.WayDown is { } stairs && InReach(stairs.Tile));

    /// <summary>Leaves the floor for good. Check <see cref="CanLeave"/> first.</summary>
    /// <returns>What came home, or null when the run goes on.</returns>
    public RunResult? Leave(FloorExit exit, TaxStatus tax) => CanLeave(exit)
        ? _campaign!.Leave(exit, tax, _loadWhenCalled, IsHunted())
        : throw new InvalidOperationException("The goblin cannot leave that way from here.");

    /// <summary>Drops any task and gets up.</summary>
    internal void Interrupt()
    {
        _work = null;
        PlayingDead = false;
    }

    /// <summary>On a floor with an echo, all the noise it makes carries further.</summary>
    private double EchoMult => _floor.Dungeon.Mood == MoodId.ECHO ? _tuning.Value("mood.echo.noiseMult") : 1;

    /// <summary>A Cave-Shroom makes it pick up, open and mend faster.</summary>
    private double WorkSpeedMult => _run.Food.ShroomSeconds > 0 ? _tuning.Value("use.shroom.workSpeedMult") : 1;

    private double GreedSpeedMult() => _run.Perks.Has(PerkIds.GreedMomentum)
        ? _run.Perks.GreedSpeedMult(_valuation.Extract(
            _run.Sack.Items.Select(item => new LootItem(item.Def, item.Instance)),
            new TaxStatus(_run.Perks.Has(PerkIds.TaxDodger), _campaign?.LedgerCounts == true)).NetGP)
        : 1;

    private double CursedSpeedMult => _run.Perks.Has(TrickId.CURSE_LOVER)
        ? _run.Perks.CursedSpeedMult(_run.Sack.Items.Count(item => CurseRules.IsCursed(item.Def, item.Instance)))
        : 1;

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
                crash = new FloorNoise(Position, tear.Outcome.CrashRadiusM * EchoMult);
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

        Start(GoblinTask.PICK_UP, SecondsToTake(loot), () =>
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

    /// <summary>True when a point is this close, with nothing solid in between.</summary>
    internal bool CanSee(WorldPoint point, double withinM) =>
        Position.DistanceTo(point) <= withinM && _map.CanSee(Position, point.Tile);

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
