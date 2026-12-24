using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.Headless;

/// <summary>
/// A simple stand-in for a player, to try out whole runs. It knows the whole floor and where the heroes
/// are, so it is a test tool and not a measure of how hard the game is. It takes the most valuable loot
/// for the time it costs, keeps away from heroes, hides in a tunnel when hunted, and leaves before overtime. It
/// eats what heals it, and throws one thing at a time at heroes who hunt it. As the Hobgoblin it knocks out whoever it
/// runs into, robs them, and parries with an ordinary person's reactions.
/// </summary>
/// <param name="maxLoad">How full it packs the sack, as a share of the safe load. Above 1.35 the sack can tear.</param>
/// <param name="staySeconds">With nothing left to take, it hides on each floor until then. Up to 270.</param>
/// <param name="supplies">False for a player who never eats or throws anything but a cure.</param>
public sealed class AutoPlayer(
    HeadlessRun run, CatalogBundle catalog, Tuning tuning, double maxLoad = 1, double staySeconds = 0, bool supplies = true)
{
    private const double StuckSeconds = 1200;
    private const double LeaveSeconds = 270;
    private const double KeepAwayM = 10;
    private const double DangerSeconds = 60;
    private const double CloseEnoughM = 0.3;
    private const int MaxTicksPerSpot = 40 * HeadlessRun.TicksPerSecond;
    private const double FlipSeconds = 40;
    private const int WaitTicks = HeadlessRun.TicksPerSecond / 2;
    private const string RepairKitId = "100";

    // From seeing a weapon go up to pressing the key. It is too early or too late for a good part of the blows.
    private const double QuickestReaction = 0.1;
    private const double SlowestReaction = 0.8;
    private const double GearGP = 100;
    private const double SafeToRobM = 6;
    private const double WorthTheWayM = 12;

    private readonly GoblinVariantDef _goblin = catalog.GoblinVariants[run.Goblin];
    private readonly ValuationRules _valuation = new(tuning);
    private readonly HashSet<string> _refused = [];
    private readonly RandomStream _reactions = new(run.Start.Run!.Seed, "player.reactions");
    private readonly Dictionary<Hero, double> _pressAt = [];
    private FloorGraph _graph = null!;
    private WorldPoint[] _hiding = [];

    private GoblinOnFloor Goblin => run.Play.Goblin;

    private Run Trip => run.Campaign.Run!;

    private bool Fights => run.Goblin == GoblinVariantId.HOBGOBLIN;

    private bool Hunted => run.Play.Squads.Any(squad => squad.IsHunting);

    private bool Chased => run.Play.Monsters.Any(monster => monster.Mood == MonsterMood.ANGRY);

    private bool TimeToGo => run.Play.Seconds >= LeaveSeconds || Trip.Hp * 3 < _goblin.HpMax;

    /// <exception cref="InvalidOperationException">The goblin got stuck, which means the floor or the game is broken.</exception>
    public RunResult PlayToEnd()
    {
        while (run.Result is null)
        {
            PlayFloor();
        }

        return run.Result;
    }

    private void PlayFloor()
    {
        var floor = run.Floor;
        Look();
        while (run.Result is null && run.Floor == floor)
        {
            if (run.Play.Seconds > StuckSeconds)
            {
                throw new InvalidOperationException(
                    $"Stuck at {Goblin.Position} on floor {floor.Dungeon.FloorNumber}, seed {run.Start.Run!.Seed}.");
            }

            var opened = Goblin.PassageOpen;
            Act();
            if (run.Result is null && run.Floor == floor && Goblin.PassageOpen != opened)
            {
                Look();
            }
        }
    }

    private void Look()
    {
        _graph = new FloorGraph(run.Floor, _goblin, tuning, Goblin.PassageOpen);

        // Deep enough in a tunnel that a hero at its mouth cannot hit the goblin.
        var tunnels = _graph.Spots.Where(spot => _graph.GroundAt(spot) is Ground.VENT or Ground.CULVERT).ToArray();
        var open = _graph.Spots.Except(tunnels).ToArray();
        var reach = catalog.Heroes.Values.Max(hero => hero.HitReachM) + WorldPoint.TileM;
        _hiding = [.. tunnels.Where(spot => open.All(other => other.DistanceTo(spot) > reach))];
    }

    private void Act()
    {
        FlipHourglass();
        if (run.Result is not null)
        {
            return;
        }

        // A badly hurt goblin goes home early with what it has.
        var exit = Trip.OnLastFloor || Trip.Hp * 3 < _goblin.HpMax ? FloorExit.HOME : FloorExit.DOWN;
        WorldPoint[] heroes = [.. Heroes.Select(hero => hero.Position)];
        var routes = _graph.From(_graph.Nearest(Goblin.Position), spot => Danger(spot, heroes));
        if (Fights && !Hunted && Rob())
        {
            return;
        }

        if (Hunted)
        {
            if (Goblin.CanLeave(exit))
            {
                run.Do(new Leave(exit));
            }
            else if (supplies && Defend())
            {
                return;
            }
            else if (run.Do(new Stab()))
            {
                run.Do(Go.Wait(1));
            }
            else if (!TimeToGo && routes.Cheapest(_hiding) is { } hole)
            {
                MoveTo(routes, hole.Spot, Stance.SPRINT);
            }
            else
            {
                GoOut(routes, exit, Stance.SPRINT);
            }

            return;
        }

        if (TimeToGo)
        {
            GoOut(routes, exit, Stance.WALK);
        }
        else if (!Chased && Trip.Sack.Items.FirstOrDefault(IsWorthEating) is { } cure)
        {
            run.Do(new Consume(cure.Instance.InstanceId));
            Work();
        }
        else if (Goblin.WaysToOpen() is [var way, ..])
        {
            run.Do(new OpenPassage(way));
            Work();
        }
        else if (Trip.SackDurability < 0.6 && Trip.Sack.Items.Any(item => item.Def.Id == RepairKitId))
        {
            run.Do(new MendSack());
            Work();
        }
        else
        {
            Scavenge(routes, exit);
        }
    }

    /// <summary>Nothing that heals is wasted, and what only helps for a while is left alone.</summary>
    private bool IsWorthEating(SackItem item) => Goblin.CanConsume(item.Instance.InstanceId) && item.Def.Id switch
    {
        SupplyIds.AntivenomMoss => true,
        SupplyIds.RatJerky => supplies && Missing >= tuning.Value("use.jerky.health"),
        SupplyIds.HealingDraught => supplies && Missing >= tuning.Value("use.draught.health"),
        _ => false,
    };

    private double Missing => _goblin.HpMax - Trip.Hp - Trip.Food.HealthLeft;

    /// <summary>
    /// Slams its hammer, breaks a hex or throws something at the nearest hunter in range, but only once the last thing
    /// has worn off.
    /// </summary>
    private bool Defend()
    {
        if (run.Play.Supplies.Hazards.Count > 0 || Heroes.Any(hero => hero.Blinded || hero.Baited || hero.Raging))
        {
            return false;
        }

        var hunter = run.Play.Squads
            .SelectMany(squad => squad.Heroes.Where(hero => squad.StateOf(hero) == HeroState.GOBLIN_HUNT))
            .Where(hero => Goblin.Map.CanSee(Goblin.Position, hero.Position))
            .MinBy(hero => hero.Position.DistanceTo(Goblin.Position));
        if (hunter is null || hunter.Position.DistanceTo(Goblin.Position) > tuning.Value("use.flash.rangeM"))
        {
            return false;
        }

        if (hunter.Def.CanBeKnockedOver && Goblin.SlamSeconds == 0 &&
            hunter.Position.DistanceTo(Goblin.Position) <= tuning.Value("use.slam.radiusM") &&
            Trip.Sack.Items.FirstOrDefault(item => item.Def.Id == TreasureIds.Runehammer) is { } hammer &&
            run.Do(new Use(hammer.Instance.InstanceId, hunter.Position.X, hunter.Position.Y)))
        {
            return true;
        }

        if (Trip.Sack.Items.FirstOrDefault(item => item.Def.Id == SupplyIds.EffigyHex) is { } hex &&
            run.Do(new CastHex(hex.Instance.InstanceId, HexKind.RED_MIST)))
        {
            return true;
        }

        return Trip.Sack.Items.FirstOrDefault(item => item.Def.Id is SupplyIds.SmokeBomb or SupplyIds.TarBladder or
                SupplyIds.BatGrease or SupplyIds.FlashEgg or SupplyIds.PianoWire or TreasureIds.GoldTeeth) is { } bomb &&
            run.Do(new Use(bomb.Instance.InstanceId, hunter.Position.X, hunter.Position.Y));
    }

    /// <summary>Takes what a knocked-out hero carries, when nobody else is near enough to mind.</summary>
    private bool Rob()
    {
        var awake = Heroes.Where(hero => !hero.KnockedOut).ToArray();
        if (awake.All(hero => hero.Position.DistanceTo(Goblin.Position) > SafeToRobM) && run.Do(new Steal()))
        {
            Work();
            return true;
        }

        if (Heroes.Where(hero => hero.KnockedOut && hero.Carried.Count > 0 && hero.Position.DistanceTo(Goblin.Position) < WorthTheWayM)
                .MinBy(hero => hero.Position.DistanceTo(Goblin.Position)) is not { } victim ||
            awake.Any(hero => hero.Position.DistanceTo(victim.Position) < WorthTheWayM) || Goblin.InReach(victim.Position.Tile))
        {
            return false;
        }

        MoveTo(_graph.From(_graph.Nearest(Goblin.Position), _ => 0), _graph.Nearest(victim.Position), Stance.WALK);
        return true;
    }

    /// <summary>Knocks out whoever comes too close, and presses the key a moment after a weapon goes up.</summary>
    private void Strike()
    {
        foreach (var hero in _pressAt.Keys.Where(hero => hero.RaiseSeconds is null).ToArray())
        {
            _pressAt.Remove(hero);
        }

        foreach (var hero in Heroes.Where(hero => hero.RaiseSeconds is not null))
        {
            _pressAt.TryAdd(hero, run.Ticks + (HeadlessStage.TicksPerSecond *
                (QuickestReaction + (_reactions.NextDouble() * (SlowestReaction - QuickestReaction)))));
        }

        var check = run.Play.Moves.Check();
        if (check.Result == StrikeResult.KNOCK_OUT)
        {
            run.Do(new Strike());
        }
        else if (check is { Result: StrikeResult.PARRY, Hero: { } next } && _pressAt.TryGetValue(next, out var press) && press <= run.Ticks)
        {
            // One press for each blow.
            _pressAt[next] = double.PositiveInfinity;
            run.Do(new Strike());
        }
    }

    private void Wait()
    {
        if (!Fights)
        {
            run.Do(Go.Wait(WaitTicks));
            return;
        }

        for (var i = 0; i < WaitTicks && run.Result is null; i++)
        {
            Strike();
            run.Do(Go.Wait(1));
        }
    }

    private void FlipHourglass()
    {
        foreach (var item in Trip.Sack.Items.Where(
            item => CurseRules.SecondsToFlip(item.Def, item.Instance, Trip.Perks.CursePace) < FlipSeconds).ToArray())
        {
            run.Do(new Flip(item.Instance.InstanceId));
        }
    }

    private void Scavenge(Routes routes, FloorExit exit)
    {
        var best = Loot()
            .Select(loot => (Loot: loot, Way: routes.Cheapest(_graph.SpotsNear(loot.Tile))))
            .Where(target => target.Way is not null)
            .OrderByDescending(target => Value(target.Loot.Item) / (target.Way!.Value.Cost + 5))
            .ToArray();

        // Loot near heroes can wait until they have moved on.
        var (item, at) = best.FirstOrDefault(target => target.Way!.Value.Cost < DangerSeconds);
        if (item is null)
        {
            if (best.Length > 0)
            {
                Wait();
            }
            else if (run.Play.Seconds < staySeconds && routes.Cheapest(_hiding) is { } hole)
            {
                MoveTo(routes, hole.Spot, Stance.WALK);
            }
            else
            {
                GoOut(routes, exit, Stance.WALK);
            }

            return;
        }

        if (!Goblin.LootInReach.Any(near => near.Item.InstanceId == item.Item.InstanceId))
        {
            MoveTo(routes, at!.Value.Spot, Stance.WALK);
            return;
        }

        if (FindSpace(item.Item) is not { } pick || !run.Do(pick))
        {
            _refused.Add(item.Item.InstanceId);
            return;
        }

        Work();
    }

    /// <summary>Loot that still fits in the sack, by weight and by shape.</summary>
    private IEnumerable<LootOnFloor> Loot() => run.Floor.Contents.Loot
        .Where(loot => !Trip.Taken.Contains(loot.Item.InstanceId))
        .Select(loot => new LootOnFloor(loot.Item, loot.Tile))
        .Concat(Trip.Dropped.Select(dropped => new LootOnFloor(dropped.Item, dropped.Tile)))
        .Where(loot => !_refused.Contains(loot.Item.InstanceId) &&
            // Its routes lead through vents.
            CurseRules.Effect<VentLockCurseEffect>(catalog.Items[loot.Item.DefId], loot.Item) is null &&
            Trip.Sack.CarriedKg + catalog.Items[loot.Item.DefId].WeightKg <= maxLoad * _goblin.SafeLoadKg &&
            FindSpace(loot.Item) is not null);

    /// <summary>Something to fight with is worth more than its price while that hand is empty.</summary>
    private double Value(ItemInstance item) => _valuation.GrossGP(new LootItem(catalog.Items[item.DefId], item)) +
        (Trip.Sack.FindPlace(item) is { Area: SackArea.WEAPON_HAND or SackArea.SHIELD_HAND } ? GearGP : 0);

    private PickUp? FindSpace(ItemInstance item) => Trip.Sack.FindPlace(item) is { } place
        ? new PickUp(item.InstanceId, place.Area, place.Origin.X, place.Origin.Y, place.Rotation)
        : null;

    private void GoOut(Routes routes, FloorExit exit, Stance stance)
    {
        var tile = exit == FloorExit.HOME ? run.Floor.Population.WayHome.Tile : run.Floor.Population.WayDown!.Tile;
        if (run.Do(new Leave(exit)))
        {
            return;
        }

        var (spot, _) = routes.Cheapest(_graph.SpotsNear(tile))
            ?? throw new InvalidOperationException($"No way out of floor {Trip.Floor}, seed {run.Start.Run!.Seed}.");
        if (exit == FloorExit.HOME && !Goblin.DumbwaiterCalled && run.Do(new CallDumbwaiter()))
        {
            return;
        }

        MoveTo(routes, spot, stance);
    }

    /// <summary>Stands still until a task is done or a hero starts to hunt.</summary>
    private void Work()
    {
        while (run.Result is null && Goblin.Task is not null && !Hunted)
        {
            Wait();
        }
    }

    /// <summary>Goes one spot further, or waits when already there.</summary>
    private void MoveTo(Routes routes, WorldPoint goal, Stance stance)
    {
        var next = routes.FirstStepTo(goal);
        var (dx, dy) = (next.X - Goblin.Position.X, next.Y - Goblin.Position.Y);
        if (Goblin.Position.DistanceTo(next) <= CloseEnoughM)
        {
            Wait();
            return;
        }

        if (stance == Stance.WALK && Heroes.Any(hero => hero.Position.DistanceTo(Goblin.Position) < 2 * KeepAwayM))
        {
            stance = Stance.CROUCH;
        }

        // Straight there in one direction, which also keeps the recording short.
        for (var i = 0; i < MaxTicksPerSpot && run.Result is null; i++)
        {
            var before = Goblin.Position.DistanceTo(next);
            if (before <= CloseEnoughM)
            {
                return;
            }

            if (Fights)
            {
                Strike();
            }

            run.Do(new Go(dx, dy, stance, 1));
            if (Goblin.Position.DistanceTo(next) >= before)
            {
                return;
            }
        }
    }

    private IEnumerable<Hero> Heroes =>
        run.Play.Squads.SelectMany(squad => squad.Heroes).Where(hero => !hero.Fallen && !hero.Gone);

    private double Danger(WorldPoint spot, WorldPoint[] heroes) =>
        Array.Exists(heroes, hero => hero.DistanceTo(spot) < KeepAwayM) && _graph.GroundAt(spot) is not (Ground.VENT or Ground.CULVERT)
            ? DangerSeconds
            : 0;
}
