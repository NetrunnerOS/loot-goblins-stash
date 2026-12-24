using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>A body that the goblin smells.</summary>
/// <param name="Best">The tier of the most valuable loot beside it, or null when there is none.</param>
public sealed record BodyScent(GridPoint Tile, ItemTier? Best);

/// <summary>
/// PROPOSED: what a goblin's perks let it do to heroes, and the dust it leaves on the floor. Without the perk for
/// it, a trick is refused. Only robbing someone who is knocked out takes no perk. Each floor has its own.
/// </summary>
public sealed class PerkTricks
{
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly GoblinOnFloor _goblin;
    private readonly IReadOnlyList<HeroSquad> _squads;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;
    private readonly ValuationRules _valuation;
    private readonly Action _changed;
    private readonly List<DustPatch> _dust;

    /// <param name="squads">The floor's own list, so that a squad that comes later counts too.</param>
    /// <param name="changed">Saves the floor.</param>
    internal PerkTricks(
        Run run,
        RunFloor floor,
        GoblinOnFloor goblin,
        IReadOnlyList<HeroSquad> squads,
        CatalogBundle catalog,
        Tuning tuning,
        Action changed)
    {
        _run = run;
        _floor = floor;
        _goblin = goblin;
        _squads = squads;
        _catalog = catalog;
        _tuning = tuning;
        _valuation = new ValuationRules(tuning);
        _changed = changed;
        _dust = [.. run.FloorNow?.Dust ?? []];
    }

    /// <summary>Dust that slows heroes.</summary>
    public IReadOnlyList<DustPatch> Dust => _dust.AsReadOnly();

    /// <summary>Raiders fill bags with loot that is not in <see cref="Hero.Carried"/>.</summary>
    internal Predicate<Hero> HasBag { get; init; } = _ => false;

    internal Action<Hero> TakeBag { get; init; } = _ => { };

    /// <summary>The nearest hero the goblin could steal from right now, or null.</summary>
    public Hero? StealTarget => Nearest(CanStealFrom);

    /// <summary>What the goblin last stole on this floor. Null after a raider's bag, which goes straight back to the hoard.</summary>
    public ItemInstance? Stolen { get; private set; }

    /// <summary>Starts to take a raider's bag or the most valuable thing a hero carries. Stand still until it is done.</summary>
    /// <returns>False when there is nobody to steal from.</returns>
    public bool Steal()
    {
        if (StealTarget is not { } hero)
        {
            return false;
        }

        _goblin.Start(GoblinTask.STEAL, _tuning.Value(hero.KnockedOut ? "knockOut.robSeconds" : "perk.velvet.seconds"), () =>
        {
            // They may have noticed something, come to, or lost it, since.
            if (!CanStealFrom(hero))
            {
                return;
            }

            if (hero.KnockedOut && HasBag(hero))
            {
                Stolen = null;
                TakeBag(hero);
            }
            else
            {
                Stolen = BestOf(hero);
                SquadOf(hero).Rob(hero, Stolen!);
                _run.TakeFromHero(Stolen!, _goblin.Position.Tile);
            }

            _changed();
        });
        return true;
    }

    /// <summary>The nearest burning light the goblin could put out from here, or null.</summary>
    public Hero? LightTarget => !_run.Perks.Has(PerkIds.SnuffDart) ? null : Nearest(hero =>
        hero.Def.CarriesLight && !hero.LightOut && !hero.Blinded &&
        _goblin.CanSee(hero.Position, _tuning.Value("perk.dart.rangeM")));

    /// <summary>Puts out the nearest light with a pebble. Nobody hears it. Drops any task.</summary>
    /// <returns>The hero whose light went out, or null when it cannot throw yet or there is no light in range.</returns>
    public Hero? SnuffLight()
    {
        if (LightTarget is not { } hero || !_goblin.ThrowDart())
        {
            return null;
        }

        SquadOf(hero).PutOutLight(hero, _tuning.Value("perk.dart.lightOutSeconds"));
        _changed();
        return hero;
    }

    /// <summary>True for something carried that the goblin could crush into dust.</summary>
    public bool CanCrush(string instanceId) => _run.Perks.Has(PerkIds.VolatileRecycling) && _run.Sack.Items.Any(item =>
        item.Instance.InstanceId == instanceId && item.Instance.Condition == ConditionTier.SHATTERED && !item.Placement.Locked);

    /// <summary>Starts to crush something shattered into dust, which falls at its feet. Stand still until it is done.</summary>
    /// <returns>False when it cannot be crushed.</returns>
    public bool Crush(string instanceId)
    {
        if (!CanCrush(instanceId))
        {
            return false;
        }

        _goblin.Start(GoblinTask.CRUSH, _tuning.Value("perk.dust.crushSeconds"), () =>
        {
            // The sack can change while the goblin works.
            if (CanCrush(instanceId) && _run.Give(instanceId))
            {
                _dust.Add(new DustPatch(_goblin.Position, _tuning.Value("perk.dust.lastsSeconds")));
                _changed();
            }
        });
        return true;
    }

    /// <summary>Bodies the goblin smells, through walls too. Always empty without the perk for it.</summary>
    public IReadOnlyList<BodyScent> Bodies => !_run.Perks.Has(PerkIds.VulturesNose) ? [] :
    [
        .. _floor.Contents.Mess.Where(mess => mess.Kind == FightMessKind.BODY).Select(mess => mess.Tile)
            .Concat(Heroes.Where(hero => hero.Fallen).Select(hero => hero.Position.Tile))
            .Distinct()
            .Where(tile => _goblin.Position.DistanceTo(WorldPoint.MiddleOf(tile)) <= _tuning.Value("perk.nose.rangeM"))
            .Select(tile => new BodyScent(tile, BestBeside(tile))),
    ];

    /// <summary>Call this after the goblin has moved and before the heroes do.</summary>
    /// <returns>A hero the goblin ran over, or null.</returns>
    internal Hero? Step(double seconds)
    {
        foreach (var hero in Heroes.Where(hero => IsUp(hero) &&
            _dust.Exists(patch => patch.At.DistanceTo(hero.Position) <= _tuning.Value("perk.dust.radiusM"))))
        {
            SquadOf(hero).Slow(hero, _tuning.Value("perk.dust.slowSeconds"));
        }

        for (var i = _dust.Count - 1; i >= 0; i--)
        {
            _dust[i] = _dust[i] with { SecondsLeft = Math.Round(_dust[i].SecondsLeft - seconds, 6) };
            if (_dust[i].SecondsLeft <= 0)
            {
                _dust.RemoveAt(i);
            }
        }

        return RunOver();
    }

    private Hero? RunOver()
    {
        if (!_goblin.CanRunOver || Nearest(hero => hero.Def.CanBeKnockedOver &&
            _goblin.CanSee(hero.Position, _tuning.Value("perk.charge.contactM"))) is not { } hero)
        {
            return null;
        }

        _goblin.RanOver();
        SquadOf(hero).KnockOver(hero, _goblin.Position, _tuning.Value("perk.charge.downSeconds"), BestOf(hero));
        return hero;
    }

    private IEnumerable<Hero> Heroes => _squads.SelectMany(squad => squad.Heroes);

    private bool CanStealFrom(Hero hero) => IsUp(hero) && _goblin.InReach(hero.Position.Tile) && (hero.KnockedOut
        ? hero.Carried.Count > 0 || HasBag(hero)
        : _run.Perks.Has(PerkIds.VelvetFingers) && SquadOf(hero).IsBusy(hero) &&
            hero.Meter < _tuning.Value("perk.velvet.maxMeter") && !hero.Robbed && hero.Carried.Count > 0);

    private Hero? Nearest(Func<Hero, bool> suits) => Heroes
        .Where(hero => IsUp(hero) && suits(hero))
        .MinBy(hero => hero.Position.DistanceTo(_goblin.Position));

    private static bool IsUp(Hero hero) => !hero.Fallen && !hero.Gone;

    private HeroSquad SquadOf(Hero hero) => _squads.First(squad => squad.Heroes.Contains(hero));

    private ItemInstance? BestOf(Hero hero) => hero.Carried.MaxBy(ValueOf);

    private ItemTier? BestBeside(GridPoint tile) => _floor.Contents.Loot
        .Where(loot => !_run.Taken.Contains(loot.Item.InstanceId))
        .Select(loot => (loot.Item, loot.Tile))
        .Concat(_run.Dropped.Select(dropped => (dropped.Item, dropped.Tile)))
        .Where(loot => Math.Abs(loot.Tile.X - tile.X) <= 1 && Math.Abs(loot.Tile.Y - tile.Y) <= 1)
        .Select(loot => loot.Item)
        .MaxBy(ValueOf) is { } best ? _catalog.Items[best.DefId].Tier : null;

    private double ValueOf(ItemInstance item) => _valuation.GrossGP(new LootItem(_catalog.Items[item.DefId], item));
}
