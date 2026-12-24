using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.StashRaid;

/// <summary>A trap that has gone off.</summary>
/// <param name="Caught">Empty when it hit nobody.</param>
public sealed record SprungTrap(TrapPlace Place, RaidTrapKind Kind, IReadOnlyList<Hero> Caught);

/// <summary>
/// PROPOSED: a raid being played. It runs the goblin and the raiders, springs traps, keeps morale, and saves it all.
/// Step it, stab, pull ropes and set traps here, and do everything else through <see cref="Goblin"/>,
/// <see cref="Tricks"/> and <see cref="Supplies"/>. Curses sleep at home, and nobody can leave.
/// </summary>
public sealed class RaidPlay : IGoblinPlay
{
    private const double KeepEverySeconds = 5;

    private readonly Campaign _campaign;
    private readonly Raid _raid;
    private readonly Tuning _tuning;
    private readonly RaidRules _rules;
    private readonly List<SprungTrap> _sprung = [];
    private HashSet<Hero> _hampered;
    private int _fallen;
    private double _sinceKept;

    /// <summary>Plays the raid under way in a campaign, from where it was saved.</summary>
    public RaidPlay(Campaign campaign, CatalogBundle catalog, Tuning tuning)
    {
        _campaign = campaign;
        _raid = campaign.Raid ?? throw new ArgumentException("No raid is under way.", nameof(campaign));
        _tuning = tuning;
        _rules = new RaidRules(tuning);
        Fight = _raid.Fight;
        Places = Burrow.PlacesAt(campaign.BurrowLevel);

        var defender = _raid.Defender;
        var saved = defender.FloorNow;
        Seconds = saved?.Seconds ?? 0;
        Raiders = new RaiderSquad(
            Burrow.PlanFor(_raid.Seed),
            catalog.Heroes,
            _raid.Level,
            tuning,
            new BaitWorld(_raid, catalog, tuning),
            saved?.Squads[0],
            defender.PassageOpen);
        if (saved is null)
        {
            _raid.Keep(Fight, new FloorState([Raiders.Snapshot()], new HuntedGoblin(Burrow.Start, new StaminaRules(tuning).Full)));
        }

        var floor = Burrow.FloorFor(_raid.Seed);
        HeroSquad[] squads = [Raiders];
        Goblin = new GoblinOnFloor(defender, floor, catalog, tuning);
        Tricks = new PerkTricks(defender, floor, Goblin, squads, catalog, tuning, Keep)
        {
            HasBag = hero => Fight.Loaded.Contains(hero.Def.Id),
            TakeBag = hero => Fight = Fight with { Loaded = [.. Fight.Loaded.Where(id => id != hero.Def.Id)] },
        };
        Moves = new HobgoblinMoves(defender, Goblin, squads, tuning, AfterKnockOut);
        Supplies = new Supplies(
            defender, floor, Goblin, squads, new MonstersOnFloor(campaign, defender, floor, catalog, tuning), tuning, Hear, AfterSupply);
        _fallen = Fallen;
        _hampered = Hampered;
        EndIfOver();
    }

    public GoblinOnFloor Goblin { get; }

    /// <summary>What the goblin's perks let it do to heroes.</summary>
    public PerkTricks Tricks { get; }

    /// <summary>How the Hobgoblin fights.</summary>
    public HobgoblinMoves Moves { get; }

    /// <summary>What the goblin throws, lays and wraps.</summary>
    public Supplies Supplies { get; }

    public RaiderSquad Raiders { get; }

    public IReadOnlyList<HeroSquad> Squads => [Raiders];

    /// <summary>None. They stay in the dungeon.</summary>
    public IReadOnlyList<Monster> Monsters => [];

    /// <summary>None. The goblin's own traps are in <see cref="Fight"/>.</summary>
    public IReadOnlyList<WorldPoint> Traps => [];

    /// <summary>Traps, morale and what traps have done to the raiders.</summary>
    public RaidFight Fight { get; private set; }

    public double Seconds { get; private set; }

    /// <summary>With no health left it is out for the rest of the raid, which goes on without it.</summary>
    public bool GoblinIsOut => _raid.Defender.Hp == 0;

    /// <summary>Every trap that has gone off since the raid was started or loaded, the oldest first.</summary>
    public IReadOnlyList<SprungTrap> Sprung => _sprung.AsReadOnly();

    /// <summary>How the raid ended, or null while it goes on.</summary>
    public RaidResult? Result { get; private set; }

    /// <summary>The trap places that are built, in the order raiders reach them.</summary>
    public IReadOnlyList<TrapPlace> Places { get; }

    /// <summary>The trap place whose rope the goblin can reach, or null.</summary>
    public TrapPlace? AtRope => GoblinIsOut ? null : Places.FirstOrDefault(place => Goblin.InReach(place.Rope));

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <param name="input">Does nothing once the goblin is out.</param>
    /// <returns>The raiders' hits on the goblin. Check <see cref="Result"/> after each step.</returns>
    public IReadOnlyList<HeroHit> Step(double seconds, GoblinInput input)
    {
        RequireGoingOn();
        var before = Milestones;
        Seconds += seconds;
        Fight = Fight with { SinceTrapSeconds = Fight.SinceTrapSeconds + seconds };
        if (!GoblinIsOut)
        {
            if (Goblin.Step(seconds, input) is { } crash)
            {
                Hear(crash);
            }

            Tricks.Step(seconds);
        }

        Moves.Step(seconds);

        Supplies.Step(seconds);
        ScareBombed();

        Raiders.BreakTimeMult = Raiders.Heroes.Any(hero => IsUp(hero) && Fight.Rusted.Contains(hero.Def.Id))
            ? _tuning.Value("raid.rust.breakTimeMult")
            : 1;
        HeroHit[] hits = [.. Raiders.Step(seconds, GoblinIsOut ? null : Goblin.Presence).Select(Rusty)];
        OpenChests();
        LiftBait();
        FillBags();
        if (Raiders.DoorBroken && !_raid.Defender.PassageOpen)
        {
            _raid.Defender.OpenPassage();
            Goblin.Map.OpenPassage();
        }

        Settle();
        _sinceKept += seconds;
        var damage = hits.Sum(hit => hit.Damage);
        if (damage > 0)
        {
            _raid.HurtDefender(damage);
        }

        if (Milestones != before || _sinceKept >= KeepEverySeconds)
        {
            Keep();
        }

        EndIfOver();
        return hits;
    }

    /// <summary>Stabs the nearest raider in reach.</summary>
    /// <returns>The hero it struck, or null.</returns>
    public Hero? Stab()
    {
        RequireGoingOn();
        var struck = GoblinIsOut ? null : Goblin.Stab([Raiders]);
        if (struck is not null)
        {
            Settle();
            Keep();
            EndIfOver();
        }

        return struck;
    }

    /// <summary>Drops a carried item at the goblin's feet. In the False Vault, raiders take it for bait.</summary>
    public SackResult Drop(string instanceId) => _raid.Defender.Drop(instanceId, Goblin.Position.Tile);

    public SackResult Rearrange(string instanceId, SackArea area, GridPoint origin, int rotation) =>
        _raid.Defender.Rearrange(instanceId, area, origin, rotation);

    public SackResult Flip(string instanceId) => _raid.Defender.Flip(instanceId);

    /// <summary>Pulls the rope in reach, which sets that trap off whether it catches anyone or not.</summary>
    /// <returns>False when there is no rope to pull here, or the goblin is busy setting a trap.</returns>
    public bool PullRope()
    {
        RequireGoingOn();
        if (Goblin.Task == GoblinTask.SET_TRAP || AtRope is not { } place ||
            Fight.Traps[place.Index] is not { } trap || !RaidRules.HasRope(trap.Kind))
        {
            return false;
        }

        Spring(place.Index, InTrap(place));
        Settle();
        Keep();
        EndIfOver();
        return true;
    }

    /// <summary>
    /// Starts to set a trap at the rope in reach. Stand still until it is done. It is paid for at the end, so stopping
    /// early costs nothing.
    /// </summary>
    /// <param name="withGold">Pays gold instead of the trap's part.</param>
    /// <returns>OK, or why the goblin cannot do that.</returns>
    public TrapResult SetTrap(RaidTrapKind kind, bool withGold = false)
    {
        RequireGoingOn();
        if (AtRope is not { } place)
        {
            return TrapResult.NOT_AT_A_ROPE;
        }

        var order = new TrapOrder(place.Index, kind, withGold);
        var result = CanSet(place, kind, withGold);
        if (result == TrapResult.OK)
        {
            Goblin.Start(GoblinTask.SET_TRAP, _rules.SetSeconds(_campaign.BurrowLevel), () =>
            {
                Keep();
                // The bait can be gone by now. Then nothing is set or paid.
                _campaign.ArmTrap(order);
                Fight = _raid.Fight;
            });
        }

        return result;
    }

    /// <summary>OK, or why this trap cannot be set at a place now, wherever the goblin is.</summary>
    public TrapResult CanSet(TrapPlace place, RaidTrapKind kind, bool withGold = false) =>
        kind == RaidTrapKind.MIMIC_ROULETTE && Raiders.ChestsOpened
            ? TrapResult.TOO_LATE
            : _campaign.CanArmTrap(new TrapOrder(place.Index, kind, withGold));

    /// <summary>Raiders a trap would catch if it went off now.</summary>
    public IReadOnlyList<Hero> InTrap(TrapPlace place) =>
        [.. Raiders.Heroes.Where(hero => IsUp(hero) && hero.Position.DistanceTo(place.At) <= _tuning.Value("raid.trap.radiusM"))];

    /// <summary>True for a raider who carries bait or a bag of the True Hoard.</summary>
    public bool HoldsLoot(Hero hero) => hero.Carried.Count > 0 || Fight.Loaded.Contains(hero.Def.Id);

    private void OpenChests()
    {
        if (Raiders.JustOpened.Count == 0)
        {
            return;
        }

        foreach (var place in ArmedWith(RaidTrapKind.MIMIC_ROULETTE))
        {
            var random = new RandomStream(_raid.Seed, "raid.mimic");
            if (random.NextDouble() < _tuning.Value("raid.mimic.chance"))
            {
                Spring(place, [Raiders.JustOpened[random.Next(0, Raiders.JustOpened.Count - 1)]]);
            }
            else
            {
                // Nobody opened his chest, and he does not wait for them.
                Clear(place);
            }
        }
    }

    private void LiftBait()
    {
        foreach (var (hero, item) in Raiders.JustLifted)
        {
            foreach (var place in ArmedWith(RaidTrapKind.FOOLS_JACKPOT).Where(place => Fight.Traps[place]!.BaitId == item.InstanceId))
            {
                if (Fight.Traps[place]!.SmashesBait)
                {
                    Raiders.Rob(hero, item);
                }

                Spring(place, [hero]);
            }
        }
    }

    private void FillBags()
    {
        if (Raiders.JustFilledBags)
        {
            Fight = Fight with
            {
                Loaded = [.. Raiders.Heroes
                    .Where(hero => IsUp(hero) && !hero.KnockedOut && Burrow.IsIn(RaiderSquad.TrueHoard, hero.Position)).Select(hero => hero.Def.Id)],
            };
        }
    }

    private int[] ArmedWith(RaidTrapKind kind) =>
        [.. Burrow.Places.Select(place => place.Index).Where(index => Fight.Traps[index]?.Kind == kind)];

    private void Clear(int place) =>
        Fight = Fight with { Traps = [.. Fight.Traps.Select((trap, index) => index == place ? null : trap)] };

    private void Spring(int place, IReadOnlyList<Hero> caught)
    {
        var kind = Fight.Traps[place]!.Kind;
        Clear(place);
        _sprung.Add(new SprungTrap(Burrow.Places[place], kind, caught));
        if (caught.Count == 0)
        {
            return;
        }

        var withLoot = caught.Count(HoldsLoot);
        Scare(_rules.TrapMorale(kind, _raid.Level, caught.Count - withLoot, withLoot, Fight.SinceTrapSeconds, _campaign.BurrowLevel));
        Fight = Fight with { SinceTrapSeconds = 0 };
        foreach (var hero in caught)
        {
            Raiders.Hurt(hero, kind == RaidTrapKind.MIMIC_ROULETTE
                ? hero.Health
                : _rules.TrapDamage(kind, Fight.Corroded.Contains(hero.Def.Id)));
            switch (kind)
            {
                case RaidTrapKind.CRISPY_BOOTLEG when hero.Def.CanBeKnockedOver:
                    Raiders.Trip(hero, _tuning.Value("raid.bootleg.slipSeconds"));
                    break;
                case RaidTrapKind.ROOK_NEST_CHANDELIER:
                    Raiders.Blind(hero, _tuning.Value("raid.rooks.blindSeconds"));
                    Raiders.PutOutLight(hero, _tuning.Value("raid.rooks.lightOutSeconds"));
                    break;
            }
        }

        var classes = caught.Select(hero => hero.Def.Id);
        Fight = kind switch
        {
            RaidTrapKind.OOZE_GRATE => Fight with { Corroded = [.. Fight.Corroded.Union(classes)] },
            RaidTrapKind.RUST_AND_RUIN => Fight with { Rusted = [.. Fight.Rusted.Union(classes)] },
            _ => Fight,
        };
    }

    private HeroHit Rusty(HeroHit hit) => Fight.Rusted.Contains(hit.By)
        ? hit with { Damage = (int)Math.Round(hit.Damage * _tuning.Value("raid.rust.hitMult"), MidpointRounding.AwayFromZero) }
        : hit;

    private void AfterSupply()
    {
        ScareBombed();
        Settle();
        Keep();
    }

    /// <summary>It scares them as much as a bomb that catches one of them.</summary>
    private void AfterKnockOut(Hero hero)
    {
        Scare(HoldsLoot(hero) ? _rules.BombMorale(_raid.Level, 0, 1) : _rules.BombMorale(_raid.Level, 1, 0));
        Settle();
        Keep();
    }

    /// <summary>Raiders lose heart when something the goblin threw or laid has just caught them.</summary>
    private void ScareBombed()
    {
        var caught = Hampered.Except(_hampered).ToArray();
        if (caught.Length > 0)
        {
            var withLoot = caught.Count(HoldsLoot);
            Scare(_rules.BombMorale(_raid.Level, caught.Length - withLoot, withLoot));
        }
    }

    private void Scare(double morale) => Fight = Fight with { Morale = Math.Max(0, Fight.Morale - morale) };

    /// <summary>Works out what follows from everything that has just happened to the raiders.</summary>
    private void Settle()
    {
        if (Fallen > _fallen)
        {
            Scare(_rules.FallenMorale(_raid.Level, Fallen - _fallen));
            _fallen = Fallen;
        }

        if (Fight.Morale <= 0)
        {
            Raiders.Panic();
        }

        // Whoever falls or panics drops the bag. Whoever is out has got away with it.
        var panics = Raiders.Activity == HeroState.PANIC;
        Fight = Fight with
        {
            Loaded = [.. Raiders.Heroes
                .Where(hero => Fight.Loaded.Contains(hero.Def.Id) && !hero.Fallen && (hero.Gone || !panics))
                .Select(hero => hero.Def.Id)],
        };
        _hampered = Hampered;
    }

    private void EndIfOver()
    {
        if (Result is null && Raiders.IsOver)
        {
            Result = _campaign.FinishRaid();
        }
    }

    private void RequireGoingOn()
    {
        if (Result is not null)
        {
            throw new InvalidOperationException("The raid is over.");
        }
    }

    private int Fallen => Raiders.Heroes.Count(hero => hero.Fallen);

    private HashSet<Hero> Hampered => [.. Raiders.Heroes.Where(hero => IsUp(hero) && (hero.Blinded || hero.Staggered || hero.Stuck))];

    private static bool IsUp(Hero hero) => !hero.Fallen && !hero.Gone;

    /// <summary>Saves when any of this changes, and otherwise now and then.</summary>
    private (HeroState, int, int, int, double, int, int, int) Milestones => (
        Raiders.Activity,
        _fallen,
        Raiders.Heroes.Count(hero => hero.Gone),
        Raiders.Heroes.Sum(hero => hero.Carried.Count),
        Fight.Morale,
        Fight.Traps.Count(trap => trap is not null),
        Supplies.Changes,
        _raid.Defender.Hp);

    private void Keep()
    {
        _sinceKept = 0;
        _raid.Keep(Fight, new FloorState([Raiders.Snapshot()], new HuntedGoblin(Goblin.Position, Goblin.Stamina))
        {
            Seconds = Seconds,
            Dust = [.. Tricks.Dust],
            Hazards = [.. Supplies.Hazards],
            Marks = [.. Supplies.Marks],
        });
    }

    private void Hear(FloorNoise noise) => Raiders.Hear(noise.At, noise.RadiusM);
}
