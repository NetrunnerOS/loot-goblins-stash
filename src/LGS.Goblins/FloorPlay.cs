using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// PROPOSED: one floor being played. It passes the goblin's noise and looks to the heroes, takes their hits
/// from its health, marks the run as spotted, runs the
/// monsters, sends a second squad when time runs out, and saves it all. Step it, stab, bribe and call the dumbwaiter here, and do everything else through <see cref="Goblin"/>. Make a new one for each floor.
/// </summary>
public sealed class FloorPlay : IGoblinPlay
{
    private const double KeepEverySeconds = 5;

    private readonly Campaign _campaign;
    private readonly Run _run;
    private readonly TaxStatus _tax;
    private readonly RunFloor _floor;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly HeroWorld _world;
    private readonly MonstersOnFloor _monsters;
    private readonly BarnabyShop _shop;
    private readonly List<HeroSquad> _squads;
    private double _sinceKept;
    private bool _forgotten;

    /// <param name="floor">The floor the campaign's run is on, rebuilt from the run's seed and starting Heat.</param>
    /// <param name="tax">For the secret pocket's loot, if the goblin is caught here.</param>
    public FloorPlay(Campaign campaign, RunFloor floor, CatalogBundle catalog, Tuning tuning, TaxStatus tax)
    {
        Goblin = new GoblinOnFloor(campaign, floor, catalog, tuning);
        _campaign = campaign;
        _run = campaign.Run!;
        _tax = tax;
        _floor = floor;
        _catalog = catalog;
        _tuning = tuning;
        _monsters = new MonstersOnFloor(campaign, _run, floor, catalog, tuning);
        _world = new HeroWorld(_run, floor, catalog, tuning, _monsters);
        _shop = new BarnabyShop(campaign, catalog, tuning);

        if (_run.FloorNow is { } saved)
        {
            Seconds = saved.Seconds;
            _forgotten = saved.Forgotten;
            _squads = [.. saved.Squads.Select(
                squad => new HeroSquad(floor.Dungeon, catalog.Heroes, squad, tuning, _world))];
        }
        else
        {
            // The heroes went in first, and are already in the second main room.
            _squads = [NewSquad(_run.Way.Squad, startRoom: 1)];
        }

        Goblin.IsHunted = () => IsSeen || (IsHunted && _run.SpottedHere);
        Tricks = new PerkTricks(_run, floor, Goblin, _squads, catalog, tuning, Keep);
        _squads.ForEach(Tricks.Watch);
        Moves = new HobgoblinMoves(_run, Goblin, _squads, tuning, _ => Keep());
        Supplies = new Supplies(_run, floor, Goblin, _squads, _monsters, tuning, Hear, Keep);
    }

    public GoblinOnFloor Goblin { get; }

    /// <summary>What the goblin's perks let it do to heroes.</summary>
    public PerkTricks Tricks { get; }

    /// <summary>How the Hobgoblin fights.</summary>
    public HobgoblinMoves Moves { get; }

    /// <summary>What the goblin throws, lays and wraps.</summary>
    public Supplies Supplies { get; }

    public IReadOnlyList<HeroSquad> Squads => _squads.AsReadOnly();

    /// <summary>Every group of monsters and lair owner on the floor, beaten ones included.</summary>
    public IReadOnlyList<Monster> Monsters => _monsters.All;

    /// <summary>Where trapsmiths laid traps for heroes.</summary>
    public IReadOnlyList<WorldPoint> Traps => _monsters.Traps;

    /// <summary>Barnaby's shop, or null while the goblin is not next to him.</summary>
    public BarnabyShop? Shop => _floor.Population.Denizens.Any(
        denizen => denizen.Id == DenizenId.BARNABY && Goblin.InReach(denizen.Tile)) ? _shop : null;

    /// <summary>The gold price of a bribe on this floor, for monsters that take gold.</summary>
    public int BribeGold => _monsters.GoldPrice(Goblin);

    /// <summary>Time since the goblin entered the floor.</summary>
    public double Seconds { get; private set; }

    /// <summary>When a second squad comes in to search every room.</summary>
    public double OvertimeAt => _tuning.Value(
        _floor.Dungeon.Mood == MoodId.SHORT_CANDLE ? "mood.shortCandle.overtimeSeconds" : "floor.overtimeSeconds");

    public bool Overtime => Seconds >= OvertimeAt;

    /// <summary>Heroes always know where the goblin is.</summary>
    public bool Known => Seconds >= _tuning.Value("floor.knownSeconds");

    /// <summary>What carried curses did during the last step, or when an item was last moved in the sack.</summary>
    public IReadOnlyList<CurseEvent> Curses { get; private set; } = [];

    /// <summary>Loose Cogs that the goblin picked up during the last step.</summary>
    public int FoundCogs { get; private set; }

    /// <summary>What came home when the goblin was caught, or null while it is free.</summary>
    public RunResult? Caught { get; private set; }

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <returns>The heroes' hits on the goblin. Monsters' hits and poison only show in its health. Check <see cref="Caught"/> after each step.</returns>
    public IReadOnlyList<HeroHit> Step(double seconds, GoblinInput input)
    {
        if (Caught is not null)
        {
            throw new InvalidOperationException("The goblin has been caught.");
        }

        var before = Milestones;
        var marchAt = _tuning.Value("trick.dump.afterSeconds");
        if (_run.Perks.Has(TrickId.KING_OF_THE_DUMP) && Seconds < marchAt && Seconds + seconds >= marchAt)
        {
            _monsters.March();
        }

        Seconds += seconds;
        if (_floor.Dungeon.Mood == MoodId.TWO_PARTIES && Seconds >= _tuning.Value("mood.twoParties.seconds") &&
            _squads.Count(squad => !squad.Searching) < 2)
        {
            Join(NewSquad(SquadId.USUAL_FOUR, startRoom: 0));
        }

        if (Overtime && !_squads.Exists(squad => squad.Searching))
        {
            Join(new HeroSquad(
                _floor.Dungeon,
                _catalog.Heroes,
                HeroLevel + (int)_tuning.Value("floor.overtimeLevels"),
                _tuning,
                searching: true));
        }

        if (Goblin.Step(seconds, input) is { } crash)
        {
            Hear(crash);
        }

        PickUpCogs();
        if (Tricks.Step(seconds) is not null)
        {
            Spotted();
        }

        Moves.Step(seconds);
        Supplies.Step(seconds);
        Curses = _run.StepCurses(seconds);
        foreach (var noise in Curses.Where(curse => curse.What == CurseHappening.NOISE))
        {
            Hear(new FloorNoise(Goblin.Position, noise.Amount));
        }

        var presence = Goblin.Presence;
        var hits = _squads.SelectMany(squad => squad.Step(seconds, presence, Known || IsOnTrail(squad))).ToArray();
        if (hits.Length > 0)
        {
            Spotted();
        }

        var poison = _run.StepPoison(seconds) * (int)_tuning.Value("monsters.poison.damagePerSecond");
        var (damage, noises) = _monsters.Step(seconds, Goblin, _squads);
        foreach (var noise in noises)
        {
            Hear(noise);
        }

        SmellBlood(before.Fallen);
        AfterStep(before, seconds, hits.Sum(hit => hit.Damage) + damage + DamageOf(Curses) + poison);
        return hits;
    }

    /// <summary>
    /// Moves or turns an item inside the sack. Some curses bite when their item moves, so check <see cref="Caught"/>.
    /// </summary>
    public SackResult Rearrange(string instanceId, SackArea area, GridPoint origin, int rotation) =>
        MoveInSack(instanceId, () => _run.Rearrange(instanceId, area, origin, rotation));

    /// <summary>Turns an item upside down where it lies. See <see cref="Run.Flip"/>.</summary>
    public SackResult Flip(string instanceId) => MoveInSack(instanceId, () => _run.Flip(instanceId));

    /// <summary>Stabs the nearest hero in reach, which counts as being spotted.</summary>
    /// <returns>The hero it struck, or null.</returns>
    public Hero? Stab()
    {
        var fallen = Milestones.Fallen;
        var struck = Goblin.Stab(_squads);
        if (struck is not null)
        {
            SmellBlood(fallen);
            Spotted();
            Keep();
        }

        return struck;
    }

    /// <summary>The deals a monster still offers.</summary>
    public static IReadOnlyList<MonsterDeal> DealsWith(Monster monster) => MonstersOnFloor.DealsWith(monster);

    /// <summary>True when gold will do instead of an item.</summary>
    public static bool TakesGold(Monster monster, MonsterDeal deal) => MonstersOnFloor.TakesGold(monster, deal);

    /// <summary>The items a monster takes for a deal.</summary>
    public static IReadOnlyList<string> Accepts(Monster monster, MonsterDeal deal) =>
        MonstersOnFloor.Accepts(monster, deal);

    /// <summary>True while the goblin carries a Rib-Wand that can still send skeletons at the heroes on this floor.</summary>
    public bool WandReady => _monsters.WandReady;

    /// <summary>What a monster in talking distance pays for a carried item, or null when it does not want it.</summary>
    public int? OfferFor(Monster monster, string instanceId) => _monsters.OfferFor(monster, instanceId, Goblin);

    /// <summary>Sells a carried item to a monster. This is not its deal for the floor. The gold is safe at once.</summary>
    /// <returns>False when it does not want the item.</returns>
    public bool SellTo(Monster monster, string instanceId) =>
        OfferFor(monster, instanceId) is { } gold && _campaign.SellCarried(instanceId, gold);

    /// <summary>True when dropping a carried item here would frame a hero.</summary>
    public bool CanFrame(string instanceId) => _monsters.FallsFor(instanceId, Goblin.Position, _squads) is not null;

    /// <summary>Drops a carried item at the goblin's feet. A Royal Writ dropped next to a hero can frame them.</summary>
    public SackResult Drop(string instanceId)
    {
        if (!_monsters.Frame(instanceId, Goblin.Position, _squads))
        {
            return _run.Drop(instanceId, Goblin.Position.Tile);
        }

        Keep();
        return SackResult.OK;
    }

    /// <summary>Pays a monster to calm down and do its deal. A refusal costs nothing.</summary>
    /// <param name="forItems">What the deal is for: one item to improve or free of its curse, or the loot to ferry.</param>
    public BribeResult Bribe(Monster monster, MonsterDeal deal, BribePayment payment, params string[] forItems)
    {
        var result = _monsters.Bribe(monster, deal, payment, forItems, Goblin);
        if (result == BribeResult.OK)
        {
            Keep();
        }

        return result;
    }

    /// <returns>False when it is out of reach or already called.</returns>
    public bool CallDumbwaiter()
    {
        var bell = Goblin.CallDumbwaiter();
        if (bell is not null)
        {
            Hear(bell);
        }

        return bell is not null;
    }

    /// <summary>Sends loot home by the dumbwaiter without the goblin, once per floor. The bell rings.</summary>
    /// <returns>False when that is not possible here and now. See <see cref="Run.CanSendBasket"/>.</returns>
    public bool SendBasket(IReadOnlyCollection<string> instanceIds)
    {
        var bell = Goblin.SendBasket(instanceIds);
        if (bell is not null)
        {
            Hear(bell);
            Keep();
        }

        return bell is not null;
    }

    /// <summary>Makes the goblin's voice come from somewhere else, so that heroes go to look there.</summary>
    /// <returns>False without the trick for it, or too soon after the last time.</returns>
    public bool ThrowVoice(WorldPoint aim)
    {
        var voice = Goblin.ThrowVoice(aim);
        if (voice is not null)
        {
            Hear(voice);
            Keep();
        }

        return voice is not null;
    }

    private SackResult MoveInSack(string instanceId, Func<SackResult> move)
    {
        if (Caught is not null)
        {
            throw new InvalidOperationException("The goblin has been caught.");
        }

        var item = _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId)
            ?? throw new ArgumentException($"Instance '{instanceId}' is not in the sack.", nameof(instanceId));
        var result = move();
        var moved = result == SackResult.OK &&
            _run.Sack.Items.First(other => other.Instance.InstanceId == instanceId) is var now &&
            (now.Area, now.Placement) != (item.Area, item.Placement);
        Curses = moved && CurseRules.Effect<HpOnGridMoveCurseEffect>(item.Def, item.Instance) is { } bite &&
            _run.Perks.CurseDamage(bite.Damage) is > 0 and var damage
            ? [new CurseEvent(item.Instance, CurseHappening.DAMAGE, damage)]
            : [];
        if (Curses.Count > 0)
        {
            Suffer(DamageOf(Curses));
        }

        return result;
    }

    private static int DamageOf(IEnumerable<CurseEvent> curses) =>
        (int)curses.Where(curse => curse.What == CurseHappening.DAMAGE).Sum(curse => curse.Amount);

    private int HeroLevel => new HeroRules(_tuning).Level(
        _catalog.ThemeOf(_run.Floor)!.HeroLevelOn(_run.Floor), _run.StartHeat);

    /// <summary>Saves when any of this changes, and otherwise now and then.</summary>
    private (bool Hunted, int Squads, int Fallen, int Gone, int Changes) Milestones => (
        IsHunted,
        _squads.Count,
        _squads.Sum(squad => squad.Heroes.Count(hero => hero.Fallen)),
        _squads.Sum(squad => squad.Heroes.Count(hero => hero.Gone)),
        _world.Changes + _monsters.Changes + Supplies.Changes);

    private bool IsHunted => _squads.Exists(squad => squad.IsHunting);

    /// <summary>A Hound who follows the goblin has not caught up with it yet, so that does not count until he strikes.</summary>
    private bool IsSeen => _squads.Exists(squad => squad.IsHunting && squad.Squad != SquadId.HOUND);

    /// <summary>True once a Hound on the floor always knows where the goblin is.</summary>
    public bool OnTrail => _squads.Exists(squad => IsOnTrail(squad) && !squad.IsOver);

    private bool IsOnTrail(HeroSquad squad) =>
        squad.Squad == SquadId.HOUND && Seconds >= _tuning.Value("squad.hound.knownSeconds");

    private HeroSquad NewSquad(SquadId squad, int startRoom) => new(
        _floor.Dungeon,
        _catalog.Heroes,
        HeroLevel + new HeroRules(_tuning).ExtraLevels(squad),
        _tuning,
        startRoom,
        _world,
        squad: squad);

    private void Join(HeroSquad squad)
    {
        _squads.Add(squad);
        Tricks.Watch(squad);
    }

    private void AfterStep((bool, int, int, int, int) before, double seconds, int damage)
    {
        _sinceKept += seconds;
        var forgets = IsSeen && !_forgotten && !Known && _run.Perks.Has(TrickId.NOBODY_HOME);
        if (forgets)
        {
            // It is as if they had never seen it, so this does not count as being hunted.
            _forgotten = true;
            _squads.ForEach(squad => squad.Forget(_tuning.Value("trick.nobodyHome.forgetSeconds")));
        }

        if (IsSeen)
        {
            Spotted();
        }

        if (forgets || Milestones != before || damage > 0 || Curses.Count > 0 || _sinceKept >= KeepEverySeconds)
        {
            Keep();
        }

        if (damage > 0)
        {
            Suffer(damage);
        }
    }

    private void Suffer(int damage)
    {
        var slipped = _run.Slipped;
        Caught = _campaign.Hurt(damage, _tax);
        if (_run.Slipped != slipped)
        {
            Tricks.SlipAway();
        }
    }

    /// <summary>Walking over loose Cogs is enough to take them along.</summary>
    private void PickUpCogs()
    {
        FoundCogs = _floor.Contents.Cogs is { } pile && !_run.Taken.Contains(pile.Id) &&
            Goblin.Position.DistanceTo(WorldPoint.MiddleOf(pile.Tile)) <= _tuning.Value("cogs.loose.reachM") &&
            _campaign.FindCogs(pile.Id, pile.Cogs) ? pile.Cogs : 0;
    }

    private void SmellBlood(int fallenBefore)
    {
        if (Milestones.Fallen > fallenBefore)
        {
            Goblin.SmellBlood();
        }
    }

    private void Spotted()
    {
        if (!_run.SpottedHere)
        {
            _run.MarkSpotted();
        }
    }

    private void Keep()
    {
        _sinceKept = 0;
        _run.KeepFloor(new FloorState(
            [.. _squads.Select(squad => squad.Snapshot())],
            IsHunted || _monsters.AnyAngry ? new HuntedGoblin(Goblin.Position, Goblin.Stamina) : null)
        {
            Seconds = Seconds,
            Monsters = [.. Monsters.Select(monster => monster.Snapshot())],
            Traps = [.. _monsters.Traps],
            Dust = [.. Tricks.Dust],
            Hazards = [.. Supplies.Hazards],
            Marks = [.. Supplies.Marks],
            WandUsed = _monsters.WandUsed,
            Forgotten = _forgotten,
        });
    }

    /// <returns>How many heroes go to look.</returns>
    private int Hear(FloorNoise noise) => _squads.Sum(squad => squad.Hear(noise.At, noise.RadiusM));
}
