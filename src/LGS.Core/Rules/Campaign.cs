using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum FloorExit
{
    /// <summary>Ends the run. On the theme's last floor this finishes the theme; before that it is leaving early.</summary>
    HOME,

    /// <summary>Leads to the next floor. The theme's last floor has no way down.</summary>
    DOWN,
}

public enum RunEnd { WENT_HOME, FINISHED, CAUGHT }

/// <summary>A stash item to bring on a run, and where it goes in the sack.</summary>
public sealed record PackedLoot(string InstanceId, SackArea Area, GridPoint Origin, int Rotation);

/// <param name="CoinsGP">Added to the purse, after tax.</param>
/// <param name="NetGP">Value after tax of the new loot brought home, coins included. Sets the Heat.</param>
/// <param name="Kept">Now on the stash shelves, under their stash ids.</param>
public sealed record RunResult(
    RunEnd End,
    int CoinsGP,
    int NetGP,
    double HeatGained,
    IReadOnlyList<ItemInstance> Kept,
    IReadOnlyList<ItemInstance> Lost);

/// <summary>
/// A player's whole game: the stash at home, Heat, unlocked themes and the current run. Loot is
/// only safe once it is home. Getting caught loses the sack but not the secret pocket.
/// </summary>
public sealed class Campaign
{
    private readonly CatalogBundle _catalog;
    private readonly ValuationRules _valuation;
    private readonly HeatRules _heat;
    private readonly List<ItemInstance> _stash;
    private int _nextItemNumber;

    /// <summary>Starts a new game.</summary>
    public Campaign(CatalogBundle catalog, Tuning tuning)
        : this(new CampaignState(0, 0, 0, 1, [], null), catalog, tuning)
    {
    }

    /// <summary>Carries on from a save.</summary>
    /// <exception cref="DataValidationException">The state breaks a rule of the game.</exception>
    public Campaign(CampaignState state, CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _valuation = new ValuationRules(tuning);
        _heat = new HeatRules(tuning);

        var errors = Validate(state, tuning.Value("heat.max"));
        if (errors.Count == 0 && state.Run is not null)
        {
            Run = Restore(state.Run, errors);
        }

        if (errors.Count > 0)
        {
            throw new DataValidationException("Saved game is invalid.", errors);
        }

        GoldGP = state.GoldGP;
        BarnabyCredit = state.BarnabyCredit;
        Heat = state.Heat;
        FinishedThemes = state.FinishedThemes;
        _nextItemNumber = state.NextItemNumber;
        _stash = [.. state.Stash];
    }

    /// <summary>Raised after every change worth saving, so that quitting cannot undo one.</summary>
    public event Action? Changed;

    public int GoldGP { get; private set; }

    /// <summary>Trade credit that only Barnaby accepts. It lasts between runs.</summary>
    public int BarnabyCredit { get; private set; }

    public double Heat { get; private set; }

    /// <summary>0 to 4. Themes are finished in order.</summary>
    public int FinishedThemes { get; private set; }

    /// <summary>The deepest theme a run can start in, 1 to 4.</summary>
    public int DeepestTheme => Math.Min(FinishedThemes + 1, FloorDef.ThemeCount);

    /// <summary>Unsold loot at home.</summary>
    public IReadOnlyList<ItemInstance> Stash => _stash.AsReadOnly();

    /// <summary>Null while the goblin is at home.</summary>
    public Run? Run { get; private set; }

    /// <summary>Starts on the theme's first floor with full health, carrying only what is packed.</summary>
    /// <param name="seed">Use a fresh seed for every run, so that no two are the same.</param>
    /// <param name="pack">Stash items to bring. They take up sack space and can be lost like any other loot.</param>
    /// <exception cref="ArgumentException">Something in the pack is not in the stash or does not fit. No run starts.</exception>
    public Run StartRun(GoblinVariantId goblin, int theme, long seed, IReadOnlyList<PackedLoot>? pack = null)
    {
        if (Run is not null)
        {
            throw new InvalidOperationException("A run is already under way.");
        }

        if (theme < 1 || theme > DeepestTheme)
        {
            throw new ArgumentOutOfRangeException(nameof(theme), theme, "This theme is not unlocked.");
        }

        var def = _catalog.GoblinVariants[goblin];
        var sack = new Sack(def, _catalog.Items);
        foreach (var (id, area, origin, rotation) in pack ?? [])
        {
            var item = _stash.Find(item => item.InstanceId == id)
                ?? throw new ArgumentException($"Instance '{id}' is not in the stash.", nameof(pack));
            var result = sack.Place(item, area, origin, rotation);
            if (result != SackResult.OK)
            {
                throw new ArgumentException($"'{id}' does not fit in the sack: {result}.", nameof(pack));
            }
        }

        string[] packed = [.. sack.Items.Select(item => item.Instance.InstanceId)];
        _stash.RemoveAll(item => packed.Contains(item.InstanceId));
        var firstFloor = ((theme - 1) * FloorDef.FloorsPerTheme) + 1;
        Run = new Run(
            new RunState(seed, Heat, firstFloor, goblin, def.HpMax, false, [], packed, [], []),
            def,
            sack,
            OnChanged);
        OnChanged();
        return Run;
    }

    /// <summary>Leaves the current floor for good.</summary>
    /// <returns>What came home, or null when the run goes on.</returns>
    public RunResult? Leave(FloorExit exit, TaxStatus tax)
    {
        var run = RequireRun();
        switch (exit)
        {
            case FloorExit.HOME when run.OnLastFloor:
                FinishedThemes = Math.Max(FinishedThemes, run.Theme);
                return EndRun(RunEnd.FINISHED, tax);
            case FloorExit.HOME:
                return EndRun(RunEnd.WENT_HOME, tax);
            case FloorExit.DOWN when run.OnLastFloor:
                throw new InvalidOperationException("The last floor of a theme has no way down.");
            case FloorExit.DOWN:
                run.GoDown();
                OnChanged();
                return null;
            default:
                throw new ArgumentOutOfRangeException(nameof(exit), exit, null);
        }
    }

    public RunResult GetCaught(TaxStatus tax)
    {
        RequireRun();
        return EndRun(RunEnd.CAUGHT, tax);
    }

    /// <summary>A goblin with no health left is caught.</summary>
    /// <returns>What came home, or null when the run goes on.</returns>
    public RunResult? Hurt(int damage, TaxStatus tax)
    {
        var run = RequireRun();
        run.Hurt(damage);
        if (run.Hp == 0)
        {
            return EndRun(RunEnd.CAUGHT, tax);
        }

        OnChanged();
        return null;
    }

    /// <summary>Sells stash items to the Syndicate. Tax is taken once, on the total.</summary>
    public ExtractionValue Sell(IEnumerable<string> instanceIds, TaxStatus tax)
    {
        var sold = instanceIds.Distinct().Select(id => _stash.Find(item => item.InstanceId == id)
            ?? throw new ArgumentException($"Instance '{id}' is not in the stash.", nameof(instanceIds))).ToArray();
        var value = _valuation.Extract(sold.Select(ToLoot), tax);

        GoldGP = checked(GoldGP + value.NetGP);
        _stash.RemoveAll(sold.Contains);
        OnChanged();
        return value;
    }

    public CampaignState ToState() =>
        new(GoldGP, Heat, FinishedThemes, _nextItemNumber, [.. _stash], Run?.ToState())
        {
            BarnabyCredit = BarnabyCredit,
        };

    /// <summary>Pays from the purse, which the goblin can use during a run too.</summary>
    /// <returns>False when there is not enough gold. Nothing is paid then.</returns>
    public bool Pay(int gold)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gold);
        if (gold > GoldGP)
        {
            return false;
        }

        GoldGP -= gold;
        OnChanged();
        return true;
    }

    /// <summary>Changes the credit and the purse together, so that a sale is saved in one piece.</summary>
    internal void Trade(int credit, int gold)
    {
        BarnabyCredit = checked(BarnabyCredit + credit);
        GoldGP += gold;
        OnChanged();
    }

    private RunResult EndRun(RunEnd end, TaxStatus tax)
    {
        var run = Run!;
        var caught = end == RunEnd.CAUGHT;
        var home = run.Sack.Items.Where(item => !caught || item.Area == SackArea.SECRET_POCKET).ToArray();
        var lost = run.Sack.Items.Except(home).Select(item => item.Instance with { Placement = null }).ToArray();

        var loot = home.Select(item => new LootItem(item.Def, item.Instance))
            .Concat(run.SentHome.Select(ToLoot)).ToArray();
        var coins = _valuation.Extract(loot.Where(IsCoins), tax).NetGP;
        var newLoot = loot.Where(item => !run.Packed.Contains(item.Instance.InstanceId)).ToArray();
        var net = _valuation.Extract(newLoot, tax).NetGP;
        var before = Heat;
        Heat = _heat.AfterExtraction(before, net, HeatRules.CountRoyal(newLoot), run.Spotted && !caught);
        GoldGP = checked(GoldGP + coins);

        var kept = loot.Where(item => !IsCoins(item)).Select(item => item.Instance with
        {
            InstanceId = $"stash{_nextItemNumber++}", Placement = null,
        }).ToArray();
        _stash.AddRange(kept);

        run.End();
        Run = null;
        OnChanged();
        return new RunResult(end, coins, net, Heat - before, kept, lost);
    }

    private static bool IsCoins(LootItem item) => item.Def.Stack?.Unit == StackUnit.GOLD;

    private LootItem ToLoot(ItemInstance item) => new(_catalog.Items[item.DefId], item);

    private Run RequireRun() => Run ?? throw new InvalidOperationException("The goblin is at home.");

    private void OnChanged() => Changed?.Invoke();

    private List<string> Validate(CampaignState state, double maxHeat)
    {
        var errors = new List<string>();
        Require(state.GoldGP >= 0, "goldGP cannot be negative.");
        Require(state.Heat >= 0 && state.Heat <= maxHeat, $"heat must be in [0, {maxHeat}].");
        Require(state.FinishedThemes is >= 0 and <= FloorDef.ThemeCount, "finishedThemes is out of range.");
        Require(state.NextItemNumber >= 1, "nextItemNumber must be at least 1.");
        Require(state.BarnabyCredit >= 0, "barnabyCredit cannot be negative.");
        CheckItems(state.Stash, "stash");

        if (state.Run is { } run)
        {
            // Finishing a theme unlocks the next, so no run can be deeper than that.
            var deepest = Math.Min(state.FinishedThemes + 1, FloorDef.ThemeCount) * FloorDef.FloorsPerTheme;
            Require(run.Floor >= 1 && run.Floor <= deepest, "run.floor is not unlocked.");
            Require(
                _catalog.GoblinVariants.TryGetValue(run.Goblin, out var goblin) && run.Hp >= 1 && run.Hp <= goblin.HpMax,
                "run.goblin or run.hp is invalid.");
            Require(run.StartHeat >= 0 && run.StartHeat <= maxHeat, $"run.startHeat must be in [0, {maxHeat}].");
            Require(run.Taken is not null && run.Taken.All(id => id is not null), "run.taken is invalid.");
            Require(run.Packed is not null && run.Packed.All(id => id is not null), "run.packed is invalid.");
            Require(run.SackDurability is >= 0 and <= 1.5, "run.sackDurability must be in [0, 1.5].");
            Require(run.PoisonSeconds >= 0 && double.IsFinite(run.PoisonSeconds), "run.poisonSeconds is invalid.");
            Require(run.TearChecks >= 0, "run.tearChecks cannot be negative.");
            Require(run.FloorNow is null || IsValid(run.FloorNow), "run.floorNow is invalid.");
            CheckItems(
                run.FloorNow?.Squads?.SelectMany(squad => squad?.Heroes ?? []).SelectMany(hero => hero?.Carried ?? []) ?? [],
                "run.floorNow");
            Require(run.Handed >= 0 && run.Sold is not null, "run.handed or run.sold is invalid.");
            CheckItems(run.SentHome, "run.sentHome");
            CheckItems(run.Dropped?.Select(entry => entry?.Item), "run.dropped");
            CheckItems(run.Carried?.Select(entry => entry?.Item), "run.carried");
        }

        return errors;

        void Require(bool valid, string error)
        {
            if (!valid)
            {
                errors.Add(error);
            }
        }

        void CheckItems(IEnumerable<ItemInstance?>? items, string path)
        {
            if (items is null)
            {
                errors.Add($"{path} is missing.");
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (item?.InstanceId is null || item.DefId is null || !_catalog.Items.ContainsKey(item.DefId))
                {
                    errors.Add($"{path}: unknown item.");
                    continue;
                }

                Require(ids.Add(item.InstanceId), $"{path}: duplicate instance '{item.InstanceId}'.");
                try
                {
                    // Checks the stack size, condition and affix.
                    _valuation.GrossGP(ToLoot(item));
                }
                catch (ArgumentException ex)
                {
                    errors.Add($"{path}: {ex.Message}");
                }
            }
        }
    }

    private static bool IsValid(FloorState floor)
    {
        return floor.Seconds >= 0 && double.IsFinite(floor.Seconds) && floor.Monsters is not null &&
            floor.Monsters.All(IsMonster) && floor.Traps is not null && floor.Traps.All(IsSpot) &&
            floor.Squads is { Count: > 0 } && floor.Squads.All(IsSquad) &&
            (floor.Hunted is null || (floor.Hunted.Stamina is { Value: >= 0 and <= 1000, RestedSeconds: >= 0 } &&
                IsSpot(floor.Hunted.Position)));

        static bool IsSquad(SquadSnapshot? squad) =>
            squad is { Level: >= 1 and <= 100, ProgressM: >= 0, Heroes: not null, ActivitySeconds: >= 0, NextRoom: >= 0 } &&
            Enum.IsDefined(squad.Activity) && double.IsFinite(squad.ActivitySeconds) && double.IsFinite(squad.ProgressM) &&
            squad.Heroes.All(IsHero) &&
            squad.Heroes.Select(hero => hero.Class).SequenceEqual(Enum.GetValues<HeroClassId>());

        static bool IsHero(HeroSnapshot? hero) =>
            hero is { Health: >= 0, Meter: >= 0 and <= 100, Alert: null or HeroState.INVESTIGATE or HeroState.GOBLIN_HUNT, Carried: not null } &&
            IsSpot(hero.Position) && (hero.LastKnown is not { } known || IsSpot(known)) && double.IsFinite(hero.FacingDegrees) &&
            new[]
            {
                hero.OnRoute ?? 0, hero.RejoinAt, hero.SearchedSeconds, hero.NextHitSeconds, hero.StaggeredSeconds, hero.SteadySeconds,
            }.All(value => value >= 0 && double.IsFinite(value));

        static bool IsMonster(MonsterSnapshot? monster) =>
            monster is { Seconds: >= 0, NextHitSeconds: >= 0 } && Enum.IsDefined(monster.Mood) &&
            double.IsFinite(monster.Seconds) && double.IsFinite(monster.NextHitSeconds) &&
            IsSpot(monster.Position) && IsSpot(monster.Anchor);

        static bool IsSpot(WorldPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    }

    private Run Restore(RunState state, List<string> errors)
    {
        var goblin = _catalog.GoblinVariants[state.Goblin];
        var sack = new Sack(goblin, _catalog.Items);
        foreach (var (item, inPocket) in state.Carried)
        {
            var area = inPocket ? SackArea.SECRET_POCKET : SackArea.MAIN;
            if (item.Placement is not { HasValidRotation: true } placement ||
                sack.Place(item, area, placement.Origin, placement.Rotation) != SackResult.OK)
            {
                errors.Add($"run.carried: '{item.InstanceId}' does not fit in the sack.");
            }
        }

        return new Run(state, goblin, sack, OnChanged);
    }
}
