using LGS.Core.Data;
using LGS.Core.Model;
using LGS.ProcGen;

namespace LGS.HeroAI;

/// <summary>
/// PROPOSED: heroes who break into the goblin's burrow. They walk to the False Vault, open the decoy chests and help
/// themselves to the bait. If that is not enough they look for the hidden door, break into the True Hoard, fill their
/// bags and walk out the way they came. They notice, hunt and hit the goblin like any other squad.
/// </summary>
public sealed class RaiderSquad : HeroSquad
{
    /// <summary>The burrow's main rooms, in walking order.</summary>
    public const int FalseVault = 2;
    public const int TrueHoard = 3;

    /// <summary>How close to their place a hero must be to help with the door or stand at a chest.</summary>
    private const double AtWorkM = 1;

    private readonly RaidPlan _plan;
    private readonly IRaidWorld _world;
    private readonly Dictionary<Hero, Errand> _errands = [];

    /// <param name="saved">Null for a squad that is about to come in.</param>
    /// <param name="doorBroken">True when they have already found and broken the hidden door.</param>
    public RaiderSquad(
        RaidPlan plan,
        IReadOnlyDictionary<HeroClassId, HeroClassDef> classes,
        int level,
        Tuning tuning,
        IRaidWorld world,
        SquadSnapshot? saved = null,
        bool doorBroken = false)
        : base(
            doorBroken ? plan.Broken : plan.Shut,
            classes,
            saved ?? new SquadSnapshot(level, 0, [.. AtTheEntrance(plan, classes, level, tuning)]) { NextRoom = FalseVault },
            tuning,
            world)
    {
        _plan = plan;
        _world = world;
        DoorBroken = doorBroken;
    }

    public bool DoorBroken { get; private set; }

    /// <summary>Set this when their tools have rusted. It is not saved.</summary>
    public double BreakTimeMult { get; set; } = 1;

    /// <summary>True once they have opened the decoy chests, which they do before anything else in the False Vault.</summary>
    public bool ChestsOpened => _nextRoom != FalseVault || Activity is not (HeroState.DELVE or HeroState.LOOT) ||
        (Activity == HeroState.LOOT && _activitySeconds >= _tuning.Value("raid.chestSeconds"));

    /// <summary>Heroes who opened a decoy chest during the last step.</summary>
    public IReadOnlyList<Hero> JustOpened { get; private set; } = [];

    /// <summary>Bait that was lifted during the last step, and by whom.</summary>
    public IReadOnlyList<(Hero Hero, ItemInstance Item)> JustLifted { get; private set; } = [];

    /// <summary>True in the step in which they have filled their bags in the True Hoard.</summary>
    public bool JustFilledBags { get; private set; }

    public override IReadOnlyList<HeroHit> Step(double seconds, GoblinPresence? goblin, bool known = false)
    {
        (JustOpened, JustLifted, JustFilledBags) = ([], [], false);
        return base.Step(seconds, goblin, known);
    }

    /// <summary>Their morale has broken: they drop everything and run.</summary>
    public void Panic()
    {
        if (Activity != HeroState.PANIC)
        {
            LoseHeart();
        }
    }

    private protected override void Delve(double seconds)
    {
        // Everyone waits for a brawl.
        if (!Heroes.Any(IsCalm) || Heroes.Any(hero => hero.Active && hero.Raging))
        {
            return;
        }

        switch (Activity)
        {
            case HeroState.DELVE when IsAnyoneInLine():
                ProgressM = Math.Min(ProgressM + (_routeSpeed * seconds), StopM(_nextRoom));
                if (ProgressM >= StopM(_nextRoom) - SlackM)
                {
                    Begin(HeroState.LOOT);
                }

                break;
            case HeroState.LOOT when _nextRoom == FalseVault:
                HelpThemselves(seconds);
                break;
            case HeroState.LOOT:
                _activitySeconds += seconds;
                if (_activitySeconds >= _tuning.Value("raid.hoardSeconds") - SlackM)
                {
                    JustFilledBags = true;
                    Begin(HeroState.EXTRACT);
                }

                break;
            case HeroState.BREAK_IN:
                BreakIn(seconds);
                break;
            case HeroState.EXTRACT when IsAnyoneInLine():
                ProgressM = Math.Max(0, ProgressM - (_routeSpeed * seconds));
                break;
        }
    }

    private protected override void Carry(Hero hero, double slotM, double seconds)
    {
        if (Activity == HeroState.PANIC)
        {
            base.Carry(hero, slotM, seconds);
            return;
        }

        if (ErrandOf(hero) is { } errand)
        {
            RunErrand(hero, errand, slotM, seconds);
            return;
        }

        FollowRoute(hero, slotM, seconds);
        hero.Gone = Activity == HeroState.EXTRACT && hero.OnRoute <= SlackM;
    }

    private void HelpThemselves(double seconds)
    {
        var before = ChestsOpened;
        _activitySeconds += seconds;
        if (ChestsOpened && !before)
        {
            JustOpened = [.. Heroes.Where(hero => IsCalm(hero) && !hero.Staggered && !hero.Baited)];
        }

        if (_world.IsEnough(Heroes.Where(hero => hero.Active).SelectMany(hero => hero.Loot)))
        {
            Begin(HeroState.EXTRACT);
        }
        else if (ChestsOpened && _world.Bait.Count == 0)
        {
            Begin(HeroState.BREAK_IN);
        }
    }

    /// <summary>They only get on with it while someone stands at the wall.</summary>
    private void BreakIn(double seconds)
    {
        if (!Heroes.Where((hero, index) => IsCalm(hero) && !hero.Staggered && !hero.Stuck && !hero.Baited &&
            hero.Position.DistanceTo(_plan.DoorSpots[index]) <= AtWorkM).Any())
        {
            return;
        }

        _activitySeconds += seconds;
        if (_activitySeconds >= _tuning.Value("raid.searchSeconds") + (_tuning.Value("raid.breakSeconds") * BreakTimeMult) - SlackM)
        {
            var walked = StopM(FalseVault);
            Enter(_plan.Broken);
            DoorBroken = true;
            ProgressM = Math.Min(walked + _plan.DoorM, StopM(TrueHoard));
            _nextRoom = TrueHoard;
            Begin(HeroState.DELVE);
        }
    }

    private void Begin(HeroState activity)
    {
        Activity = activity;
        _activitySeconds = 0;
        _errands.Clear();
        foreach (var (hero, index) in Heroes.Select((hero, index) => (hero, index)))
        {
            if (IsCalm(hero) && hero.OnRoute is null)
            {
                StartReturn(hero, SlotM(index));
            }
        }
    }

    /// <summary>Where a hero goes on their own, or null for one who keeps to the line.</summary>
    private Errand? ErrandOf(Hero hero)
    {
        var index = Array.IndexOf([.. Heroes], hero);
        if (Activity == HeroState.BREAK_IN)
        {
            return new Errand(_plan.DoorSpots[index], null);
        }

        if (Activity != HeroState.LOOT || _nextRoom != FalseVault)
        {
            return null;
        }

        if (!ChestsOpened)
        {
            return new Errand(_plan.Chests[index], null);
        }

        // They stay with the piece they picked for as long as it lies there.
        var bait = _world.Bait;
        if (_errands.TryGetValue(hero, out var errand) &&
            (errand.Piece is null || bait.Any(piece => piece.Item.InstanceId == errand.Piece.Item.InstanceId)))
        {
            if (errand.Piece is not null || bait.Count == 0)
            {
                return errand;
            }
        }

        var taken = _errands.Where(entry => entry.Key != hero && IsCalm(entry.Key)).Select(entry => entry.Value.Piece?.Item.InstanceId);
        var next = bait.FirstOrDefault(piece => !taken.Contains(piece.Item.InstanceId));
        return _errands[hero] = next is null
            ? new Errand(hero.Position, null)
            : new Errand(WorldPoint.MiddleOf(next.Tile), next);
    }

    private void RunErrand(Hero hero, Errand errand, double slotM, double seconds)
    {
        hero.RejoinAt = hero.OnRoute ?? hero.RejoinAt;
        hero.OnRoute = null;
        SetPath(hero, errand.Goal);
        Walk(hero, WalkSpeed(hero) * seconds);
        if (hero.Path.Count > 0 || errand.Piece is not { } piece)
        {
            return;
        }

        errand.Seconds += seconds;
        if (errand.Seconds >= _tuning.Value("hero.loot.seconds") - SlackM)
        {
            _errands.Remove(hero);
            _world.Take(piece.Item);
            hero.Loot.Add(piece.Item);
            JustLifted = [.. JustLifted, (hero, piece.Item)];
        }
    }

    private static bool IsCalm(Hero hero) => hero.Active && hero.Alert is null;

    /// <summary>True when a calm hero has caught up with the line, which moves backwards on the way out.</summary>
    private bool IsAnyoneInLine() => Heroes.Where((hero, index) => IsCalm(hero) && hero.OnRoute is { } metres &&
        (Activity == HeroState.EXTRACT ? metres <= SlotM(index) + SlackM : metres >= SlotM(index) - SlackM)).Any();

    private static IEnumerable<HeroSnapshot> AtTheEntrance(
        RaidPlan plan, IReadOnlyDictionary<HeroClassId, HeroClassDef> classes, int level, Tuning tuning)
    {
        var rules = new Core.Rules.HeroRules(tuning);
        return Enum.GetValues<HeroClassId>().Select(id =>
            new HeroSnapshot(id, rules.MaxHealth(classes[id], level), plan.Entrance, 0, 0) { OnRoute = 0 });
    }

    private sealed class Errand(WorldPoint goal, HeroLoot? piece)
    {
        public WorldPoint Goal { get; } = goal;

        public HeroLoot? Piece { get; } = piece;

        /// <summary>How long they have been busy lifting it.</summary>
        public double Seconds { get; set; }
    }
}

/// <summary>What raiders need to know about a burrow.</summary>
/// <param name="Shut">The burrow as they see it at first: the entrance, the Mud-Chute and the False Vault.</param>
/// <param name="Broken">With the True Hoard and the way through the hidden door.</param>
/// <param name="Entrance">Where they come in, at the start of the route.</param>
/// <param name="Chests">The decoy chest that each hero opens.</param>
/// <param name="DoorSpots">Where each hero stands to break the door.</param>
/// <param name="DoorM">How far the hidden door is from the middle of the False Vault.</param>
public sealed record RaidPlan(
    Dungeon Shut,
    Dungeon Broken,
    WorldPoint Entrance,
    IReadOnlyList<WorldPoint> Chests,
    IReadOnlyList<WorldPoint> DoorSpots,
    double DoorM);
