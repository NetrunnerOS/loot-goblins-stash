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
/// for the time it costs, swaps poor things for better ones once the sack is full, keeps away from heroes, hides in a
/// tunnel when hunted, and leaves before overtime. From a Hound on its trail it
/// only walks away, because he is slower. It eats what heals it, and throws one thing at a time at heroes who
/// hunt it. It uses the tricks it has where that is simple: its voice, a free deal in passing, a basket for the best
/// of its loot once the sack is full, and shadows to wait in. As the Hobgoblin it knocks out whoever it runs into, robs them, and parries with an ordinary person's reactions.
/// </summary>
/// <param name="maxLoad">How full it packs the sack, as a share of the safe load. Above 1.35 the sack can tear.</param>
/// <param name="staySeconds">With nothing left to take, it hides on each floor until then, or until it is time to go.</param>
/// <param name="supplies">False for a player who never eats or throws anything but a cure.</param>
/// <param name="pickTrick">Picks from the tricks on offer. Null for one at random.</param>
/// <param name="takeWay">Picks from the ways on offer. Null for one at random.</param>
public sealed class AutoPlayer(
    HeadlessRun run,
    CatalogBundle catalog,
    Tuning tuning,
    double maxLoad = 1,
    double staySeconds = 0,
    bool supplies = true,
    Func<IReadOnlyList<TrickId>, TrickId>? pickTrick = null,
    Func<IReadOnlyList<Way>, Way>? takeWay = null)
{
    private const double StuckSeconds = 1200;
    private const double LeaveBeforeOvertimeSeconds = 30;
    private const double KeepAwayM = 10;
    private const double HoundM = 5;
    private const double OutOfHisWayM = 15;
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

    // With the trick for it, more weight costs nothing.
    private const double BottomlessLoad = 1.6;

    // Something better has to be worth this much more than what makes room for it.
    private const double SwapGainShare = 0.25;
    private const double SwapGainGP = 8;
    private const double SwapSeconds = 7;

    private readonly GoblinVariantDef _goblin = catalog.GoblinVariants[run.Goblin];
    private readonly ValuationRules _valuation = new(tuning);
    private readonly HashSet<string> _refused = [];
    private readonly RandomStream _reactions = new(run.Start.Run!.Seed, "player.reactions");
    private readonly RandomStream _whims = new(run.Start.Run!.Seed, "player.tricks");
    private readonly Dictionary<Hero, double> _pressAt = [];
    private readonly Dictionary<string, PickUp?> _spaces = [];
    private readonly Dictionary<string, Swap?> _swaps = [];
    private string _packedNow = "";
    private FloorGraph _graph = null!;
    private WorldPoint[] _hiding = [];

    private GoblinOnFloor Goblin => run.Play.Goblin;

    private Run Trip => run.Campaign.Run!;

    private bool Fights => run.Goblin == GoblinVariantId.HOBGOBLIN;

    private bool Hunted => run.Play.Squads.Any(squad => squad.IsHunting && squad.Squad != SquadId.HOUND);

    private bool HoundIsClose => Heroes.Any(hero => IsOnTrail(hero) && hero.Position.DistanceTo(Goblin.Position) < HoundM);

    private bool Chased => run.Play.Monsters.Any(monster => monster.Mood == MonsterMood.ANGRY);

    private bool BadlyHurt => Trip.Hp * 3 < Trip.Perks.HpMax;

    private bool TimeToGo => run.Play.Seconds >= run.Play.OvertimeAt - LeaveBeforeOvertimeSeconds || BadlyHurt;

    private double MostKg => Trip.Perks.SafeLoadKg * (Trip.Perks.CarriesAnything ? Math.Max(maxLoad, BottomlessLoad) : maxLoad);

    /// <exception cref="InvalidOperationException">The goblin got stuck, which means the floor or the game is broken.</exception>
    public RunResult PlayToEnd()
    {
        while (run.Result is null)
        {
            if (run.Campaign.TrickOffer is { Count: > 0 } offer)
            {
                run.Do(new PickTrick(pickTrick?.Invoke(offer) ?? offer[_whims.Next(0, offer.Count - 1)]));
            }
            else if (run.Campaign.WayOffer is { Count: > 0 } ways)
            {
                var way = takeWay?.Invoke(ways) ?? ways[_whims.Next(0, ways.Count - 1)];
                run.Do(new TakeWay(way.Squad, way.Mood));
            }
            else
            {
                PlayFloor();
            }
        }

        return run.Result;
    }

    private void PlayFloor()
    {
        var floor = run.Floor;
        Look();
        while (run.Result is null && !run.Choosing && run.Floor == floor)
        {
            if (run.Play.Seconds > StuckSeconds)
            {
                throw new InvalidOperationException(
                    $"Stuck at {Goblin.Position} on floor {floor.Dungeon.FloorNumber}, seed {run.Start.Run!.Seed}.");
            }

            var opened = Goblin.PassageOpen;
            Act();
            if (run.Result is null && !run.Choosing && run.Floor == floor && Goblin.PassageOpen != opened)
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

        // A badly hurt goblin goes home early with what it has, if it can.
        var exit = Trip.OnLastFloor || (BadlyHurt && run.Floor.HasWayHome) ? FloorExit.HOME : FloorExit.DOWN;
        (WorldPoint, double)[] heroes = [.. Heroes.Select(hero => (hero.Position, IsOnTrail(hero) ? HoundM : KeepAwayM))];
        var routes = _graph.From(_graph.Nearest(Goblin.Position), spot => Danger(spot, heroes));
        if (Fights && !Hunted && Rob())
        {
            return;
        }

        if (run.Play.Tricks.LightTarget is not null)
        {
            run.Do(new SnuffLight());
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

        MakeFriends();
        ThrowVoice();
        if (TimeToGo)
        {
            GoOut(routes, exit, HoundIsClose ? Stance.SPRINT : Stance.WALK);
        }
        else if (HoundIsClose)
        {
            WorldPoint[] far = [.. _graph.Spots.Where(spot => heroes.All(hero => hero.Item1.DistanceTo(spot) > OutOfHisWayM))];
            MoveTo(routes, routes.Cheapest(far)?.Spot ?? Goblin.Position, Stance.SPRINT);
        }
        else if (InTheShadows && !Chased)
        {
            Wait();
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

    /// <summary>With the trick for it, someone is close enough to see it move, and nobody sees it while it waits.</summary>
    private bool InTheShadows => Trip.Perks.Has(TrickId.LIVING_SHADOW) &&
        Heroes.Any(hero => hero.Position.DistanceTo(Goblin.Position) < KeepAwayM && Goblin.Map.CanSee(Goblin.Position, hero.Position)) &&
        run.Play.Squads.All(squad => squad.LightAt(Goblin.Position) != TileLight.TORCHLIT);

    /// <summary>Sends whoever comes near back the way they came.</summary>
    private void ThrowVoice()
    {
        if (Goblin.CanThrowVoice && Heroes.MinBy(hero => hero.Position.DistanceTo(Goblin.Position)) is { } near &&
            near.Position.DistanceTo(Goblin.Position) < KeepAwayM)
        {
            run.Do(new ThrowVoice(
                (2 * near.Position.X) - Goblin.Position.X, (2 * near.Position.Y) - Goblin.Position.Y));
        }
    }

    /// <summary>Asks monsters it passes for what costs it nothing.</summary>
    private void MakeFriends()
    {
        if (!Trip.Perks.Has(TrickId.OLD_FRIENDS))
        {
            return;
        }

        foreach (var (index, monster) in run.Play.Monsters.Index())
        {
            MonsterDeal[] useful = [.. FloorPlay.DealsWith(monster).Where(deal => deal is MonsterDeal.ATTACK_HEROES or MonsterDeal.GEM)];
            if (useful.Length > 0 && monster.Position.DistanceTo(Goblin.Position) <= tuning.Value("monsters.talkM"))
            {
                run.Do(new Bribe(index, useful[0], BribeKind.FREE));
            }
        }
    }

    /// <summary>Takes the best small things to the dumbwaiter, which makes room for more.</summary>
    /// <returns>False without the trick, or once the basket is gone.</returns>
    private bool SendBasket(Routes routes)
    {
        if (Trip.Perks.BasketCells == 0 || Trip.BasketSent || !run.Floor.HasWayHome ||
            routes.Cheapest(_graph.SpotsNear(run.Floor.Population.WayHome.Tile)) is not { } way || way.Cost >= DangerSeconds)
        {
            return false;
        }

        var left = Trip.Perks.BasketCells;
        var basket = new List<string>();
        foreach (var item in Trip.Sack.Items
            .Where(item => !item.Placement.Locked && item.Def.Category is not (ItemCategory.E or ItemCategory.F))
            .OrderByDescending(item => _valuation.GrossGP(new LootItem(item.Def, item.Instance)) / item.Def.Footprint.Cells))
        {
            if (item.Def.Footprint.Cells <= left)
            {
                left -= item.Def.Footprint.Cells;
                basket.Add(item.Instance.InstanceId);
            }
        }

        if (basket.Count == 0)
        {
            return false;
        }

        if (!run.Do(new SendBasket(basket)))
        {
            MoveTo(routes, way.Spot, Stance.WALK);
        }

        return true;
    }

    /// <summary>Nothing that heals is wasted, and what only helps for a while is left alone.</summary>
    private bool IsWorthEating(SackItem item) => Goblin.CanConsume(item.Instance.InstanceId) && item.Def.Id switch
    {
        SupplyIds.AntivenomMoss => true,
        SupplyIds.RatJerky => supplies && Missing >= tuning.Value("use.jerky.health"),
        SupplyIds.HealingDraught => supplies && Missing >= tuning.Value("use.draught.health"),
        _ => false,
    };

    private double Missing => Trip.Perks.HpMax - Trip.Hp - Trip.Food.HealthLeft;

    /// <summary>
    /// Slams its hammer, breaks a hex or throws something at the nearest hunter in range, but only once the last thing
    /// has worn off.
    /// </summary>
    private bool Defend()
    {
        if (ThrowJunk())
        {
            return true;
        }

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

    /// <summary>With the trick for it, throws the worst thing in the sack at the nearest hunter who can fall.</summary>
    private bool ThrowJunk()
    {
        var hunter = run.Play.Squads
            .SelectMany(squad => squad.Heroes.Where(hero => squad.StateOf(hero) == HeroState.GOBLIN_HUNT))
            .Where(hero => hero.Def.CanBeKnockedOver && !hero.Staggered && !hero.Fallen && !hero.Gone &&
                Goblin.Map.CanSee(Goblin.Position, hero.Position) &&
                hero.Position.DistanceTo(Goblin.Position) <= tuning.Value("use.throwM"))
            .MinBy(hero => hero.Position.DistanceTo(Goblin.Position));
        if (hunter is null || run.Play.Supplies.Junk is not { } junk || !Run.HasCondition(junk.Def) ||
            run.Play.Supplies.HeroInTheWay(hunter.Position)?.Def.CanBeKnockedOver != true ||
            !run.Do(new ThrowJunk(junk.Instance.InstanceId, hunter.Position.X, hunter.Position.Y)))
        {
            return false;
        }

        _refused.Add(junk.Instance.InstanceId);
        return true;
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
            else if (!TimeToGo && (SendBasket(routes) || SwapSomething(routes)))
            {
                return;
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

    /// <summary>Drops one or two poor things to make room for something clearly better.</summary>
    /// <returns>False when nothing on the floor is worth that.</returns>
    private bool SwapSomething(Routes routes)
    {
        var options = LootLeft()
            .Select(loot => (Loot: loot, Swap: PlanSwap(loot.Item), Way: routes.Cheapest(_graph.SpotsNear(loot.Tile))))
            .Where(option => option.Swap is not null && option.Way is not null)
            .OrderByDescending(option => option.Swap!.GainGP / (option.Way!.Value.Cost + SwapSeconds))
            .ToArray();
        var (loot, swap, way) = options.FirstOrDefault(option => option.Way!.Value.Cost < DangerSeconds);
        if (loot is null)
        {
            if (options.Length > 0)
            {
                Wait();
            }

            return options.Length > 0;
        }

        if (!Goblin.LootInReach.Any(near => near.Item.InstanceId == loot.Item.InstanceId))
        {
            MoveTo(routes, way!.Value.Spot, Stance.WALK);
            return true;
        }

        foreach (var id in swap!.Out)
        {
            run.Do(new Drop(id));
            _refused.Add(id);
        }

        if (FindSpace(loot.Item) is { } pick && run.Do(pick))
        {
            Work();
        }
        else
        {
            _refused.Add(loot.Item.InstanceId);
        }

        return true;
    }

    /// <summary>The one or two cheapest things that make room for an item, if it is worth clearly more than they are.</summary>
    private Swap? PlanSwap(ItemInstance item)
    {
        ForgetPlansForOldSack();
        if (_swaps.TryGetValue(item.InstanceId, out var known))
        {
            return known;
        }

        var worth = Value(item);
        var mine = Trip.Sack.ItemsIn(SackArea.MAIN)
            .Where(carried => !carried.Placement.Locked && carried.Def.Category is not (ItemCategory.E or ItemCategory.F))
            .Select(carried => (Item: carried, GP: _valuation.GrossGP(new LootItem(carried.Def, carried.Instance))))
            .OrderBy(carried => carried.GP).ToArray();
        var sets = mine.Select(one => (Items: new[] { one.Item }, one.GP)).Concat(
            from first in Enumerable.Range(0, mine.Length)
            from second in Enumerable.Range(first + 1, mine.Length - first - 1)
            select (Items: new[] { mine[first].Item, mine[second].Item }, GP: mine[first].GP + mine[second].GP));
        var weight = Trip.Sack.CarriedKg + catalog.Items[item.DefId].WeightKg;
        var best = sets
            .Where(set => worth - set.GP >= Math.Max(SwapGainGP, worth * SwapGainShare) &&
                weight - set.Items.Sum(carried => carried.Def.WeightKg) <= MostKg)
            .OrderBy(set => set.GP)
            .FirstOrDefault(set => FitsWithout(item, set.Items));
        var swap = best.Items is null ? null : new Swap([.. best.Items.Select(carried => carried.Instance.InstanceId)], worth - best.GP);
        _swaps[item.InstanceId] = swap;
        return swap;
    }

    private bool FitsWithout(ItemInstance item, SackItem[] gone)
    {
        var sack = new Sack(_goblin, catalog.Items, Trip.Perks);
        foreach (var kept in Trip.Sack.Items.Except(gone))
        {
            sack.Place(kept.Instance with { Placement = null }, kept.Area, kept.Placement.Origin, kept.Placement.Rotation);
        }

        return sack.FindPlace(item) is not null;
    }

    /// <summary>Loot that still fits in the sack, by weight and by shape.</summary>
    private IEnumerable<LootOnFloor> Loot() => LootLeft().Where(loot =>
        Trip.Sack.CarriedKg + catalog.Items[loot.Item.DefId].WeightKg <= MostKg && FindSpace(loot.Item) is not null);

    private IEnumerable<LootOnFloor> LootLeft() => run.Floor.Contents.Loot
        .Where(loot => !Trip.Taken.Contains(loot.Item.InstanceId))
        .Select(loot => new LootOnFloor(loot.Item, loot.Tile))
        .Concat(Trip.Dropped.Select(dropped => new LootOnFloor(dropped.Item, dropped.Tile)))
        .Where(loot => !_refused.Contains(loot.Item.InstanceId) &&
            // Its routes lead through vents.
            CurseRules.Effect<VentLockCurseEffect>(catalog.Items[loot.Item.DefId], loot.Item) is null);

    /// <summary>Something to fight with is worth more than its price while that hand is empty.</summary>
    private double Value(ItemInstance item) => _valuation.GrossGP(new LootItem(catalog.Items[item.DefId], item)) +
        (Trip.Sack.FindPlace(item) is { Area: SackArea.WEAPON_HAND or SackArea.SHIELD_HAND } ? GearGP : 0);

    private PickUp? FindSpace(ItemInstance item)
    {
        ForgetPlansForOldSack();
        if (!_spaces.TryGetValue(item.InstanceId, out var known))
        {
            known = Trip.Sack.FindPlace(item) is { } place
                ? new PickUp(item.InstanceId, place.Area, place.Origin.X, place.Origin.Y, place.Rotation)
                : null;
            _spaces[item.InstanceId] = known;
        }

        return known;
    }

    /// <summary>Finding room is slow, and only changes with the sack.</summary>
    private void ForgetPlansForOldSack()
    {
        var packed = string.Join(';', Trip.Sack.Items.Select(item => $"{item.Instance.InstanceId} {item.Instance.StackUnits} {item.Area} {item.Placement}"));
        if (packed != _packedNow)
        {
            _packedNow = packed;
            _spaces.Clear();
            _swaps.Clear();
        }
    }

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
        while (run.Result is null && Goblin.Task is not null && !Hunted && !HoundIsClose)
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

        if (stance == Stance.WALK && Heroes.Any(hero => !IsOnTrail(hero) && hero.Position.DistanceTo(Goblin.Position) < 2 * KeepAwayM))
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

    /// <summary>True for a Hound who knows where the goblin is.</summary>
    private bool IsOnTrail(Hero hero) =>
        run.Play.Squads.Any(squad => squad.Squad == SquadId.HOUND && squad.IsHunting && squad.Heroes.Contains(hero));

    private double Danger(WorldPoint spot, (WorldPoint At, double KeepAwayM)[] heroes) =>
        Array.Exists(heroes, hero => hero.At.DistanceTo(spot) < hero.KeepAwayM) && _graph.GroundAt(spot) is not (Ground.VENT or Ground.CULVERT)
            ? DangerSeconds
            : 0;

    /// <param name="Out">What to drop first.</param>
    private sealed record Swap(IReadOnlyList<string> Out, double GainGP);
}
