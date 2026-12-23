using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// PROPOSED: the monsters of one floor. They leave the goblin alone until it provokes them, and then chase and
/// hit it. For a bribe they do something useful, once per floor. Barnaby is not one of them.
/// </summary>
internal sealed class MonstersOnFloor
{
    private const double Tolerance = 1e-9;

    /// <summary>Paths end on a corner of the tile, so a monster never stands exactly on its post again.</summary>
    private const double HomeM = 1.5;
    private const string BoarRibsId = "093";

    private readonly Campaign _campaign;
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly HeroRules _heroes;
    private readonly HeroMap _map;
    private readonly List<WorldPoint> _traps = [];
    private readonly double _speed;

    public MonstersOnFloor(Campaign campaign, RunFloor floor, CatalogBundle catalog, Tuning tuning)
    {
        _campaign = campaign;
        _run = campaign.Run!;
        _floor = floor;
        _catalog = catalog;
        _tuning = tuning;
        _heroes = new HeroRules(tuning);
        _map = new HeroMap(floor.Dungeon);
        _speed = tuning.Value("movement.walkMetresPerSecond");
        All =
        [
            .. floor.Population.Denizens
                .Where(denizen => denizen.Id != DenizenId.BARNABY)
                .Select(denizen => new Monster(
                    catalog.Denizens[denizen.Id], denizen.RoomIndex, WorldPoint.MiddleOf(denizen.Tile))),
        ];

        if (_run.FloorNow is { } saved && saved.Monsters.Count == All.Count)
        {
            foreach (var (monster, state) in All.Zip(saved.Monsters))
            {
                monster.Restore(state);
            }

            _traps.AddRange(saved.Traps);
        }
    }

    public IReadOnlyList<Monster> All { get; }

    public IReadOnlyList<WorldPoint> Traps => _traps;

    /// <summary>Goes up when something happened that is worth saving at once.</summary>
    public int Changes { get; private set; }

    public bool AnyAngry => All.Any(monster => monster.Mood == MonsterMood.ANGRY);

    /// <summary>Only ordinary groups and oozes at their post fight a squad that walks in.</summary>
    public Monster? FightersIn(int room) => All.FirstOrDefault(monster =>
        monster.Room == room && monster.Mood is MonsterMood.CALM or MonsterMood.ANGRY or MonsterMood.GUARDING &&
        monster.Def.Role is DenizenRole.CORE_FACTION or DenizenRole.ANOMALY);

    /// <summary>Heroes beat every group in a room at once.</summary>
    public void Beat(int room)
    {
        while (FightersIn(room) is { } monster)
        {
            Turn(monster, MonsterMood.BEATEN);
        }
    }

    /// <summary>Guards hold up everyone in their room. Attackers hold up those around them.</summary>
    public bool IsHeld(WorldPoint hero) => All.Any(monster => monster.Mood switch
    {
        MonsterMood.GUARDING => RoomOf(monster).Contains(hero.Tile),
        MonsterMood.ATTACKING => IsNear(monster, hero, _tuning.Value("monsters.attack.holdM")),
        _ => false,
    });

    /// <returns>The damage the goblin took, and the sounds heroes could hear.</returns>
    public (int Damage, IReadOnlyList<FloorNoise> Noises) Step(
        double seconds, GoblinOnFloor goblin, IReadOnlyList<HeroSquad> squads)
    {
        SpringTraps(squads);
        var damage = 0;
        var noises = new List<FloorNoise>();
        foreach (var monster in All)
        {
            monster.StunSeconds = Math.Max(0, monster.StunSeconds - seconds);

            // Busy with heroes.
            var fighting = monster.Mood is MonsterMood.CALM or MonsterMood.ANGRY &&
                squads.Any(squad => squad.FightingIn == monster.Room) && FightersIn(monster.Room) == monster;
            if (monster.Mood == MonsterMood.BEATEN || fighting)
            {
                continue;
            }

            switch (monster.Mood)
            {
                case MonsterMood.CALM when monster.Stunned:
                    break;
                case MonsterMood.CALM:
                    var isHome = monster.Position.DistanceTo(monster.Home) <= HomeM;
                    if (!isHome)
                    {
                        monster.Walk(_map, monster.Home, _speed * seconds);
                    }

                    // On its way back from a chase it does not start another one.
                    if (!monster.Bribed && isHome && Provocation(monster, goblin, seconds) is { } anchor)
                    {
                        Turn(monster, MonsterMood.ANGRY, anchor);
                        noises.Add(Noise(monster));
                    }

                    break;
                case MonsterMood.ANGRY:
                    if (Chase(monster, goblin, seconds))
                    {
                        damage += (int)_tuning.Value("monsters.hit.damage");
                        noises.Add(Noise(monster));
                    }

                    break;
                case MonsterMood.GUARDING:
                    monster.Seconds += seconds;
                    if (monster.Seconds >= GuardSeconds(monster) - Tolerance)
                    {
                        Turn(monster, MonsterMood.CALM);
                    }

                    break;
                case MonsterMood.ATTACKING:
                    Attack(monster, squads, seconds);
                    break;
            }
        }

        return (damage, noises);
    }

    /// <summary>Makes a monster stand there and do nothing for a while.</summary>
    public void Stun(Monster monster, double seconds)
    {
        monster.StunSeconds = Math.Max(monster.StunSeconds, seconds);
        Changes++;
    }

    /// <summary>The deals a monster still offers.</summary>
    public static IReadOnlyList<MonsterDeal> DealsWith(Monster monster) =>
        monster.Bribed || monster.Mood is not (MonsterMood.CALM or MonsterMood.ANGRY) ? [] : monster.Def.Id switch
        {
            DenizenId.ORC_BRUISER => [MonsterDeal.GUARD],
            DenizenId.SKELETON_CREW => [MonsterDeal.IGNORE, MonsterDeal.ATTACK_HEROES],
            DenizenId.TRAPSMITH => [MonsterDeal.TRAP],
            DenizenId.CRUCIBLE_OOZE => [MonsterDeal.IMPROVE],
            DenizenId.SKITTER_QUEEN_VESPERA => [MonsterDeal.SILK_WRAP],
            DenizenId.SUMP_WARDEN_MURK => [MonsterDeal.FERRY],
            DenizenId.CARRION_ROOKS => [MonsterDeal.GEM],
            DenizenId.HEX_WEAVER => [MonsterDeal.LIFT_CURSE],
            DenizenId.CLOCKWORK_TAX_CUSTODIAN => [MonsterDeal.ATTACK_HEROES],
            _ => [],
        };

    /// <summary>The items a monster takes for a deal.</summary>
    public static IReadOnlyList<string> Accepts(Monster monster, MonsterDeal deal) => (monster.Def.Id, deal) switch
    {
        // Its list has the token first, then the polish.
        (DenizenId.SKELETON_CREW, MonsterDeal.IGNORE) => [.. monster.Def.Bribe.Accepts.Take(1)],
        (DenizenId.SKELETON_CREW, _) => [.. monster.Def.Bribe.Accepts.Skip(1)],
        _ => monster.Def.Bribe.Accepts,
    };

    /// <summary>The Rooks want gold teeth and nothing else, because their gem is worth far more than any gold price.</summary>
    public static bool TakesGold(Monster monster) => monster.Def.Id != DenizenId.CARRION_ROOKS;

    public int GoldPrice(GoblinOnFloor goblin) => (int)Math.Round(
        _tuning.Value("monsters.bribe.goldPerTheme") * _run.Theme * goblin.Variant.BribeCostMultiplier,
        MidpointRounding.AwayFromZero);

    /// <param name="forItems">
    /// What the deal is for: one item to improve or free of its curse, or the loot to ferry. Or, for an Alchemist with
    /// the stew perk who pays orcs with ribs, the shroom to cook them with.
    /// </param>
    public BribeResult Bribe(
        Monster monster, MonsterDeal deal, BribePayment payment, IReadOnlyList<string> forItems, GoblinOnFloor goblin)
    {
        if (!DealsWith(monster).Contains(deal))
        {
            return BribeResult.NO_DEAL;
        }

        if (!IsNear(monster, goblin.Position, _tuning.Value("monsters.talkM")))
        {
            return BribeResult.TOO_FAR;
        }

        // Everything is checked before anything is paid.
        var chosen = forItems.Distinct().Select(Carried).ToArray();
        if (!IsUseful(deal, chosen, payment))
        {
            return BribeResult.NO_USE;
        }

        var paid = Pay(monster, deal, payment, goblin);
        if (paid != BribeResult.OK)
        {
            return paid;
        }

        monster.Bribed = true;
        Turn(monster, deal switch
        {
            MonsterDeal.GUARD => MonsterMood.GUARDING,
            MonsterDeal.ATTACK_HEROES => MonsterMood.ATTACKING,
            _ => MonsterMood.CALM,
        });
        switch (deal)
        {
            case MonsterDeal.GUARD when chosen.Length > 0:
                _run.Give(forItems[0]);
                monster.LongGuard = true;
                break;
            case MonsterDeal.TRAP:
                _traps.Add(goblin.Position);
                break;
            case MonsterDeal.IMPROVE:
                _run.ImproveCondition(forItems[0]);
                break;
            case MonsterDeal.LIFT_CURSE:
                _run.LiftCurse(forItems[0]);
                break;
            case MonsterDeal.FERRY:
                _run.SendHome(forItems);
                break;
            case MonsterDeal.SILK_WRAP:
                _run.Receive(SupplyIds.SilkWrap, goblin.Position.Tile);
                break;
            case MonsterDeal.GEM:
                var gems = _catalog.Items.Values
                    .Where(item => item.Category == ItemCategory.C && item.Tier is ItemTier.T3 or ItemTier.T4 &&
                        item.Footprint.Cells == 1 && !item.Tags.Contains(ItemTag.ROYAL))
                    .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
                var random = new RandomStream(_run.Seed, "run.rooks.gem");
                _run.Receive(gems[random.Next(0, gems.Length - 1)].Id, goblin.Position.Tile);
                break;
        }

        return BribeResult.OK;
    }

    /// <returns>Where the chase is measured from, or null when the goblin does nothing wrong.</returns>
    private WorldPoint? Provocation(Monster monster, GoblinOnFloor goblin, double seconds)
    {
        var near = Sees(monster, goblin, _tuning.Value("monsters.noticeM"));
        var overloaded = goblin.Load.Ratio > 1;
        var provoked = monster.Def.Id switch
        {
            DenizenId.ORC_BRUISER => WaitsTooLong(monster, goblin, seconds),
            // A chase never goes further than the leash, so they do not start one from beyond it.
            DenizenId.SKELETON_CREW => (near &&
                !_run.Sack.Items.Any(item => Accepts(monster, MonsterDeal.IGNORE).Contains(item.Def.Id))) ||
                (IsRevealedTo(monster) && Sees(monster, goblin, _tuning.Value("monsters.leashM"))),
            DenizenId.TRAPSMITH => goblin.JustTook is { } taken && RoomOf(monster).Contains(taken.Tile),
            DenizenId.CRUCIBLE_OOZE => near && _run.Sack.Items.Any(item =>
                item.Instance.Wrap is null && item.Def.Clink >= _tuning.Value("monsters.ooze.clink")),
            DenizenId.SKITTER_QUEEN_VESPERA => near && overloaded,
            DenizenId.SUMP_WARDEN_MURK => overloaded &&
                (goblin.InCanal || RoomOf(monster).Contains(goblin.Position.Tile)),
            DenizenId.HEX_WEAVER => near && _run.Sack.Items.Any(item =>
                item.Instance.Wrap is null && item.Def.Tags.Contains(ItemTag.HOLY)),
            DenizenId.CLOCKWORK_TAX_CUSTODIAN => (near && _run.Sack.Items.Any(item => item.Def.Tags.Contains(ItemTag.ROYAL))) ||
                (goblin.Presence.NoiseRadiusM > _tuning.Value("monsters.custodian.noiseM") &&
                    monster.Position.DistanceTo(goblin.Position) <= goblin.Presence.NoiseRadiusM),
            DenizenId.CARRION_ROOKS => goblin.JustTook is { } robbed && _floor.Contents.IsBesideABody(robbed.Tile),
            _ => false,
        };

        // The Rooks fly to the body, so they do not mind how far it is from home.
        return !provoked ? null : monster.Def.Id == DenizenId.CARRION_ROOKS ? goblin.Position : monster.Position;
    }

    private bool IsRevealedTo(Monster monster) => CurseRules.Carried<RevealToFactionCurseEffect>(_run.Sack)
        .Any(curse => curse.FactionId == monster.Def.Id.ToString());

    private bool WaitsTooLong(Monster orcs, GoblinOnFloor goblin, double seconds)
    {
        orcs.Seconds = Sees(orcs, goblin, _tuning.Value("monsters.toll.distanceM")) ? orcs.Seconds + seconds : 0;
        return orcs.Seconds >= _tuning.Value("monsters.toll.seconds") - Tolerance;
    }

    /// <returns>True when it hit the goblin.</returns>
    private bool Chase(Monster monster, GoblinOnFloor goblin, double seconds)
    {
        var sees = Sees(monster, goblin, double.PositiveInfinity);
        monster.Seconds = sees ? 0 : monster.Seconds + seconds;
        monster.NextHitSeconds = Math.Max(0, monster.NextHitSeconds - seconds);
        if (monster.Seconds >= _tuning.Value("monsters.loseSeconds") - Tolerance ||
            goblin.Position.DistanceTo(monster.Anchor) > _tuning.Value("monsters.leashM"))
        {
            Turn(monster, MonsterMood.CALM);
            return false;
        }

        var reach = _tuning.Value("monsters.hit.reachM");
        if (!monster.Stunned && !IsNear(monster, goblin.Position, reach))
        {
            monster.Walk(_map, goblin.Position, _speed * seconds);
        }

        if (monster.Stunned || monster.NextHitSeconds > Tolerance || !Sees(monster, goblin, reach))
        {
            return false;
        }

        monster.NextHitSeconds = _tuning.Value("monsters.hit.seconds");
        if (monster.Def.Id == DenizenId.SKITTER_QUEEN_VESPERA)
        {
            _run.Poison(_tuning.Value("monsters.poison.seconds"));
        }

        return true;
    }

    /// <summary>They walk to the nearest hero and fight everyone around them, until heroes have beaten them.</summary>
    private void Attack(Monster monster, IReadOnlyList<HeroSquad> squads, double seconds)
    {
        var target = squads.SelectMany(squad => squad.Heroes)
            .Where(hero => !hero.Fallen && !hero.Gone)
            .MinBy(hero => hero.Position.DistanceTo(monster.Position));
        if (target is null)
        {
            Turn(monster, MonsterMood.CALM);
            return;
        }

        var hold = _tuning.Value("monsters.attack.holdM");
        if (!IsNear(monster, target.Position, hold))
        {
            monster.Walk(_map, target.Position, _speed * seconds);
            return;
        }

        var every = _tuning.Value("hero.fight.hitSeconds");
        var before = (int)((monster.Seconds + Tolerance) / every);
        monster.Seconds += seconds;
        for (var hit = before; hit < (int)((monster.Seconds + Tolerance) / every); hit++)
        {
            var random = new RandomStream(
                _run.Seed, $"floor{_run.Floor}.attack{monster.Def.Id}{monster.Room}.{hit}");
            var fighters = squads
                .SelectMany(squad => squad.Heroes.Select(hero => (Squad: squad, Hero: hero)))
                .Where(fighter => !fighter.Hero.Fallen && !fighter.Hero.Gone && IsNear(monster, fighter.Hero.Position, hold))
                .ToArray();
            if (fighters.Length > 0)
            {
                var (squad, hero) = fighters[random.Next(0, fighters.Length - 1)];
                squad.Hurt(hero, _heroes.MonsterDamage(squad.Level));
                Changes++;
            }
        }

        if (monster.Seconds >= _tuning.Value("monsters.attack.seconds") - Tolerance)
        {
            Turn(monster, MonsterMood.BEATEN);
        }
    }

    private void SpringTraps(IReadOnlyList<HeroSquad> squads)
    {
        foreach (var trap in _traps.ToArray())
        {
            var (squad, hero) = squads
                .SelectMany(squad => squad.Heroes.Select(hero => (Squad: squad, Hero: hero)))
                .FirstOrDefault(entry => !entry.Hero.Fallen && !entry.Hero.Gone &&
                    entry.Hero.Position.DistanceTo(trap) <= _tuning.Value("monsters.trap.radiusM"));
            if (hero is not null)
            {
                squad.Hurt(hero, (int)_tuning.Value("monsters.trap.damage"));
                _traps.Remove(trap);
                Changes++;
            }
        }
    }

    private bool IsUseful(MonsterDeal deal, SackItem[] chosen, BribePayment payment)
    {
        // The item it is paid with is gone by then.
        if (chosen.Any(item => item.Instance.InstanceId == payment.ItemId))
        {
            return false;
        }

        return deal switch
        {
            MonsterDeal.GUARD => chosen.Length == 0 || (_run.Perks.Has(PerkIds.BribeStew) &&
                payment.ItemId is { } meal && Carried(meal).Def.Id == BoarRibsId && chosen is [{ Def.Id: SupplyIds.CaveShroom }]),
            MonsterDeal.IMPROVE => chosen is [var item] && Run.CanImprove(item),
            MonsterDeal.LIFT_CURSE => chosen is [{ Def.Curse: not null } item] && item.Instance.CurseState is not { Active: false },
            MonsterDeal.FERRY => chosen.Length > 0 && chosen.All(item => !item.Placement.Locked) &&
                chosen.Sum(item => item.Def.Footprint.Cells) <= _tuning.Value("monsters.ferry.cells"),
            _ => true,
        };
    }

    private BribeResult Pay(Monster monster, MonsterDeal deal, BribePayment payment, GoblinOnFloor goblin)
    {
        switch (payment.Kind)
        {
            case BribeKind.ITEM:
                return Accepts(monster, deal).Contains(Carried(payment.ItemId!).Def.Id) && _run.Give(payment.ItemId!)
                    ? BribeResult.OK
                    : BribeResult.NOT_ACCEPTED;
            case BribeKind.HEALTH:
                var health = (int)_tuning.Value("monsters.bribe.health");
                if (monster.Def.Bribe.AltCurrency != BribeCurrency.LEECHES)
                {
                    return BribeResult.NOT_ACCEPTED;
                }

                // A bribe never gets the goblin caught.
                if (_run.Hp <= health)
                {
                    return BribeResult.CANNOT_AFFORD;
                }

                _campaign.Hurt(health, new TaxStatus());
                return BribeResult.OK;
            default:
                if (!TakesGold(monster))
                {
                    return BribeResult.NOT_ACCEPTED;
                }

                return _campaign.Pay(GoldPrice(goblin)) ? BribeResult.OK : BribeResult.CANNOT_AFFORD;
        }
    }

    /// <summary>How long bribed orcs stand guard.</summary>
    private static int GuardSeconds(Monster monster) =>
        (monster.LongGuard ? monster.Def.Bribe.GuardSecondsBoosted : monster.Def.Bribe.GuardSeconds) ?? 0;

    private void Turn(Monster monster, MonsterMood mood, WorldPoint? anchor = null)
    {
        monster.Turn(mood, anchor);
        Changes++;
    }

    private FloorNoise Noise(Monster monster) => new(monster.Position, _tuning.Value("monsters.noiseM"));

    /// <summary>Near, with neither walls nor smoke in between.</summary>
    private bool Sees(Monster monster, GoblinOnFloor goblin, double metres) =>
        IsNear(monster, goblin.Position, metres) && !goblin.IsHiddenFrom(monster.Position);

    private bool IsNear(Monster monster, WorldPoint point, double metres) =>
        monster.Position.DistanceTo(point) <= metres && _map.CanSee(monster.Position, point);

    private DungeonRoom RoomOf(Monster monster) => _floor.Dungeon.AllRooms.First(room => room.Index == monster.Room);

    private SackItem Carried(string instanceId) =>
        _run.Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId)
        ?? throw new ArgumentException($"Instance '{instanceId}' is not in the sack.", nameof(instanceId));
}
