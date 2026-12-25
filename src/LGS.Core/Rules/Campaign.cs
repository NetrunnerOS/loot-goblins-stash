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
/// <param name="Xp">Added to the pot.</param>
public sealed record RunResult(
    RunEnd End,
    int CoinsGP,
    int NetGP,
    double HeatGained,
    IReadOnlyList<ItemInstance> Kept,
    IReadOnlyList<ItemInstance> Lost,
    EarnedXp Xp)
{
    /// <summary>Gold on top, for a goblin whose loot is worth more than usual. It counts in <see cref="NetGP"/>.</summary>
    public int BonusGP { get; init; }

    /// <summary>The dangerous ways of this trip whose Cogs, Cold Trail or Fame were paid.</summary>
    public IReadOnlyList<Way> Prizes { get; init; } = [];
}

public enum PerkPurchase { OK, NOT_FOR_SALE, OWNED, NOT_ENOUGH_XP }

/// <summary>
/// A player's whole game: the stash at home, Heat, unlocked themes and goblins, XP, perks and the current run. Loot is
/// only safe once it is home. Getting caught loses the sack but not the secret pocket.
/// </summary>
public sealed partial class Campaign
{
    private readonly CatalogBundle _catalog;
    private readonly ValuationRules _valuation;
    private readonly HeatRules _heat;
    private readonly XpRules _xp;
    private readonly Tuning _tuning;
    private readonly List<int> _perks;
    private readonly SortedDictionary<GoblinVariantId, IReadOnlyList<int>> _equipped = [];
    private readonly List<ItemInstance> _stash;
    private int _nextItemNumber;

    /// <summary>Starts a new game.</summary>
    public Campaign(CatalogBundle catalog, Tuning tuning)
        : this(new CampaignState(0, 0, 0, 1, [], null) { Trips = 0 }, catalog, tuning)
    {
    }

    /// <summary>Carries on from a save.</summary>
    /// <exception cref="DataValidationException">The state breaks a rule of the game.</exception>
    public Campaign(CampaignState state, CatalogBundle catalog, Tuning tuning)
    {
        _catalog = catalog;
        _valuation = new ValuationRules(tuning);
        _heat = new HeatRules(tuning);
        _xp = new XpRules(tuning);
        _raids = new RaidRules(tuning);
        _ways = new WayRules(tuning);
        _tuning = tuning;

        var errors = Validate(state, tuning.Value("heat.max"));
        if (errors.Count == 0 && state.Run is not null)
        {
            Run = Restore(state.Run, "run", errors, Achieve);
        }

        if (errors.Count == 0 && state.Raid is not null)
        {
            Raid = new Raid(state.Raid, Restore(state.Raid.Defender, "raid.defender", errors), OnChanged);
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
        Xp = state.Xp;
        DodgesTax = state.DodgesTax;
        LedgerSold = state.LedgerSold;
        LedgerCounts = state.LedgerCounts;
        RaidLevel = state.RaidLevel;
        RaidsSurvived = state.RaidsSurvived;
        TaxFreeTrips = state.TaxFreeTrips;
        TaxFree = state.TaxFree;
        Cogs = state.Cogs;
        BurrowLevel = state.BurrowLevel;
        _unlocked = [.. state.Unlocked];
        TunnelsCrawled = state.TunnelsCrawled;
        _perks = [.. state.Perks];
        Streak = [.. state.Streak];
        KeptTrick = state.KeptTrick;
        Trips = state.Trips ?? GuessTrips(state);
        LastSquad = state.LastSquad;
        foreach (var feat in state.Feats)
        {
            _feats[feat.Trick] = feat;
        }

        foreach (var (goblin, perks) in state.Equipped)
        {
            _equipped[goblin] = [.. perks];
        }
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

    /// <summary>Unspent XP, which all goblins share.</summary>
    public int Xp { get; private set; }

    /// <summary>Perks that have been bought. They are never lost.</summary>
    public IReadOnlyList<int> Perks => _perks.AsReadOnly();

    /// <summary>True when the last goblin to come home had the Tax-Dodger perk, so that sales at home are taxed less too.</summary>
    public bool DodgesTax { get; private set; }

    /// <summary>True once a Debt Ledger has been sold, until the next trip starts. A second one adds nothing.</summary>
    public bool LedgerSold { get; private set; }

    /// <summary>True on the trip after a Debt Ledger was sold and until the goblin leaves again. Tax is lower then.</summary>
    public bool LedgerCounts { get; private set; }

    /// <summary>Unsold loot at home.</summary>
    public IReadOnlyList<ItemInstance> Stash => _stash.AsReadOnly();

    /// <summary>
    /// The treasures that help while they stand on the shelf, and how much each adds: whole serpents to gold,
    /// dog-tags to XP. A second serpent adds nothing, and neither do dog-tags past their most.
    /// </summary>
    /// <param name="leaving">Items that go along on the next run.</param>
    public IReadOnlyDictionary<string, double> ShelfHelp(IReadOnlySet<string> leaving)
    {
        var help = new Dictionary<string, double>();
        var staying = _stash.Where(item => !leaving.Contains(item.InstanceId)).ToArray();
        if (Array.Find(staying, IsWholeSerpent) is { } serpent)
        {
            help[serpent.InstanceId] = _tuning.Value("valuation.serpentIncome");
        }

        var left = _tuning.Value("xp.dogTags.most");
        foreach (var tags in staying.Where(item => item.DefId == TreasureIds.DogTags))
        {
            var share = Math.Min(left, tags.StackUnits * _tuning.Value("xp.dogTags.share"));
            left -= share;
            if (share > 1e-9)
            {
                help[tags.InstanceId] = share;
            }
        }

        return help;
    }

    /// <summary>Null while the goblin is at home.</summary>
    public Run? Run { get; private set; }

    /// <summary>The perks a goblin takes on its next run, without its starting perk.</summary>
    public IReadOnlyList<int> EquippedOn(GoblinVariantId goblin) => _equipped.GetValueOrDefault(goblin, []);

    /// <summary>What a goblin's perks will change on its next run.</summary>
    public GoblinPerks PerksOf(GoblinVariantId goblin) => PerksOf(goblin, EquippedOn(goblin));

    public int PriceOf(PerkDef perk) => _xp.Price(perk.Tier);

    /// <summary>Buys a perk for good. Goblins only trade XP at home.</summary>
    /// <returns>OK, or why nothing was bought.</returns>
    public PerkPurchase BuyPerk(int perkId)
    {
        RequireHome();
        if (!_catalog.Perks.TryGetValue(perkId, out var perk) || !PerkIds.IsForSale(perk))
        {
            return PerkPurchase.NOT_FOR_SALE;
        }

        if (_perks.Contains(perkId))
        {
            return PerkPurchase.OWNED;
        }

        var price = PriceOf(perk);
        if (price > Xp)
        {
            return PerkPurchase.NOT_ENOUGH_XP;
        }

        Xp -= price;
        _perks.Add(perkId);
        OnChanged();
        return PerkPurchase.OK;
    }

    /// <summary>Sets all the perks a goblin takes on its next run. Swapping is free.</summary>
    /// <exception cref="ArgumentException">Too many, not bought, or not for this goblin. Nothing changes.</exception>
    public void Equip(GoblinVariantId goblin, IReadOnlyList<int> perkIds)
    {
        RequireHome();
        var errors = CheckLoadout(goblin, perkIds, _perks);
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(' ', errors), nameof(perkIds));
        }

        _equipped[goblin] = [.. perkIds];
        OnChanged();
    }

    /// <summary>
    /// Starts on the theme's first floor with full health, carrying only what is packed. The goblin still has a trick to
    /// pick, see <see cref="TrickOffer"/>, and from the second trip on a way to choose, see <see cref="WayOffer"/>.
    /// </summary>
    /// <param name="seed">Use a fresh seed for every run, so that no two are the same.</param>
    /// <param name="pack">Stash items to bring. They take up sack space and can be lost like any other loot.</param>
    /// <exception cref="ArgumentException">
    /// The goblin is locked, or something in the pack is not in the stash or does not fit. No run starts.
    /// </exception>
    /// <exception cref="InvalidOperationException">The goblin is out already, or <see cref="RaidIsDue"/>.</exception>
    public Run StartRun(GoblinVariantId goblin, int theme, long seed, IReadOnlyList<PackedLoot>? pack = null)
    {
        RequireHome();
        if (RaidIsDue)
        {
            throw new InvalidOperationException("Heroes stand at the door. The goblin has to defend its home first.");
        }

        if (theme < 1 || theme > DeepestTheme)
        {
            throw new ArgumentOutOfRangeException(nameof(theme), theme, "This theme is not unlocked.");
        }

        RequireUnlocked(goblin, nameof(goblin));
        var def = _catalog.GoblinVariants[goblin];
        var perks = PerksOf(goblin);
        var sack = PackSack(def, perks, pack ?? []);
        TaxFree = TaxFreeTrips > 0;
        TaxFreeTrips = Math.Max(0, TaxFreeTrips - 1);
        string[] packed = [.. sack.Items.Select(item => item.Instance.InstanceId)];
        _stash.RemoveAll(item => packed.Contains(item.InstanceId));
        var firstFloor = ((theme - 1) * FloorDef.FloorsPerTheme) + 1;
        (LedgerCounts, LedgerSold) = (LedgerSold, false);
        perks = PerksOf(goblin, perks.Equipped, TakeStreak(goblin));
        Run = new Run(
            new RunState(seed, Heat, firstFloor, goblin, perks.HpMax, false, [], packed, [], [])
            {
                SackDurability = perks.NewSack, PicksLeft = 1, Ways = [],
            },
            def,
            sack,
            perks,
            OnChanged,
            Achieve);
        Trips++;
        EnterWithoutChoice(Run);
        OnChanged();
        return Run;
    }

    /// <summary>Leaves the current floor for good.</summary>
    /// <param name="loadWhenCalled">
    /// The <see cref="LoadProfile.Ratio"/> when the goblin called the dumbwaiter. XP for coming home overloaded needs
    /// it, because otherwise anyone could fill the sack on the doorstep.
    /// </param>
    /// <param name="hunted">True when a hero is after the goblin right now.</param>
    /// <returns>What came home, or null when the run goes on.</returns>
    public RunResult? Leave(FloorExit exit, TaxStatus tax, double loadWhenCalled = 0, bool hunted = false)
    {
        var run = RequireRun();
        if (exit == FloorExit.DOWN && run.OnLastFloor)
        {
            throw new InvalidOperationException("The last floor of a theme has no way down.");
        }

        PayCogs(run);
        CountFloor(run);
        if (hunted && exit == FloorExit.HOME)
        {
            Achieve(TrickId.DUMBWAITER_OVERDRIVE, 1);
        }

        switch (exit)
        {
            case FloorExit.HOME when run.OnLastFloor:
                FinishedThemes = Math.Max(FinishedThemes, run.Theme);
                return EndRun(RunEnd.FINISHED, tax, loadWhenCalled);
            case FloorExit.HOME:
                return EndRun(RunEnd.WENT_HOME, tax, loadWhenCalled);
            case FloorExit.DOWN:
                run.GoDown();
                EnterWithoutChoice(run);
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

    /// <summary>A goblin with no health left is caught, unless a trick saves it. See <see cref="Run.Slipped"/>.</summary>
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

    /// <summary>
    /// Sells stash items to the Syndicate. Tax is taken once, on the total. A Jade Serpent only helps when it stays on
    /// the shelf itself.
    /// </summary>
    public ExtractionValue Sell(IEnumerable<string> instanceIds, TaxStatus tax)
    {
        if (Raid is not null)
        {
            throw new InvalidOperationException("Nobody buys anything during a raid.");
        }

        var sold = instanceIds.Distinct().Select(id => _stash.Find(item => item.InstanceId == id)
            ?? throw new ArgumentException($"Instance '{id}' is not in the stash.", nameof(instanceIds))).ToArray();
        _stash.RemoveAll(sold.Contains);
        var value = _valuation.Extract(sold.Select(ToLoot), AtHome(tax));

        GoldGP = checked(GoldGP + value.NetGP);
        LedgerSold |= sold.Any(item => item.DefId == TreasureIds.DebtLedger);
        OnChanged();
        return value;
    }

    public CampaignState ToState() =>
        new(GoldGP, Heat, FinishedThemes, _nextItemNumber, [.. _stash], Run?.ToState())
        {
            BarnabyCredit = BarnabyCredit,
            Xp = Xp,
            Perks = [.. _perks],
            Equipped = [.. _equipped.Where(entry => entry.Value.Count > 0).Select(entry => new EquippedPerks(entry.Key, entry.Value))],
            DodgesTax = DodgesTax,
            LedgerSold = LedgerSold,
            LedgerCounts = LedgerCounts,
            Unlocked = [.. _unlocked],
            TunnelsCrawled = TunnelsCrawled,
            Raid = Raid?.ToState(),
            RaidLevel = RaidLevel,
            RaidsSurvived = RaidsSurvived,
            TaxFreeTrips = TaxFreeTrips,
            TaxFree = TaxFree,
            Cogs = Cogs,
            BurrowLevel = BurrowLevel,
            Streak = Streak,
            KeptTrick = KeptTrick,
            Trips = Trips,
            LastSquad = LastSquad,
            Feats = [.. _feats.Values],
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

    /// <summary>
    /// Sells something the goblin carries to a monster. The gold goes straight into the purse, untaxed, where getting
    /// caught cannot lose it.
    /// </summary>
    /// <returns>False when a curse keeps the item in the sack.</returns>
    public bool SellCarried(string instanceId, int gold)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gold);
        if (RequireRun().Sack.RemoveOne(instanceId, out _) != SackResult.OK)
        {
            return false;
        }

        GoldGP = checked(GoldGP + gold);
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

    private RunResult EndRun(RunEnd end, TaxStatus tax, double loadWhenCalled = 0)
    {
        var run = Run!;
        var caught = end == RunEnd.CAUGHT;
        var load = LoadRules.Ratio(run.Sack.CarriedKg, run.Perks.SafeLoadKg);
        DodgesTax = run.Perks.Has(PerkIds.TaxDodger);
        tax = AtHome(tax);
        var home = run.Sack.Items.Where(item => !caught || item.Area == SackArea.SECRET_POCKET).ToArray();
        var lost = run.Sack.Items.Except(home).Select(item => item.Instance with { Placement = null }).ToArray();

        var loot = home.Select(item => new LootItem(item.Def, item.Instance))
            .Concat(run.SentHome.Select(ToLoot)).ToArray();
        var coins = _valuation.Extract(loot.Where(IsCoins), tax).NetGP;
        var newLoot = loot.Where(item => !run.Packed.Contains(item.Instance.InstanceId)).ToArray();

        // A Jade Serpent brings in more gold, but the loot is not worth more, so it adds no Heat and no XP.
        var net = _valuation.Extract(newLoot, tax with { HasJadeSerpent = false }).NetGP;
        var bonus = (int)Math.Floor((net * (run.Perks.LootWorthMult - 1)) + 1e-9);
        net = checked(net + bonus);
        var before = Heat;

        // A floor pays its prize once the goblin has left it on its feet. Only Cogs need no goblin that comes home.
        var paid = run.Ways.Take(caught ? run.FloorOfTrip - 1 : run.FloorOfTrip)
            .Where(way => way.Prize == PrizeId.COGS || (!caught && way.Prize is PrizeId.COLD_TRAIL or PrizeId.FAME)).ToArray();
        Heat = Math.Max(0, _heat.AfterExtraction(before, net, HeatRules.CountRoyal(newLoot), run.Spotted && !caught) -
            Won(paid, PrizeId.COLD_TRAIL));
        GoldGP = checked(GoldGP + coins + bonus);
        var dogTags = _stash.Where(item => item.DefId == TreasureIds.DogTags).Sum(item => item.StackUnits);
        var xp = caught
            ? _xp.Earn(net, 0, 0, dogTags)
            : _xp.Earn(
                net,
                Math.Min(load, loadWhenCalled),
                run.UnseenFloors + (run.SpottedHere ? 0 : 1),
                dogTags,
                run.FloorOfTrip,
                Won(paid, PrizeId.FAME));
        Xp = checked(Xp + xp.Total);
        CountLoot(newLoot, net);

        var kept = loot.Where(item => !IsCoins(item)).Select(item => item.Instance with
        {
            // A wrap lasts for one trip.
            InstanceId = $"stash{_nextItemNumber++}", Placement = null, Wrap = null,
        }).ToArray();
        _stash.AddRange(kept);
        if (end == RunEnd.FINISHED)
        {
            (Streak, KeptTrick) = (run.Perks.Tricks, run.Perks.Tricks.Select(trick => (TrickId?)trick).LastOrDefault());
        }

        run.End();
        Run = null;
        OnChanged();
        return new RunResult(end, coins, net, Heat - before, kept, lost, xp) { BonusGP = bonus, Prizes = paid };
    }

    /// <summary>What perks, a sold ledger, a repelled raid and the shelf change about tax and income right now.</summary>
    private TaxStatus AtHome(TaxStatus tax) => tax with
    {
        HasTaxDodger = tax.HasTaxDodger || DodgesTax,
        HasDebtLedger = tax.HasDebtLedger || LedgerCounts,
        RebateActive = tax.RebateActive || TaxFree,
        HasJadeSerpent = tax.HasJadeSerpent || _stash.Exists(IsWholeSerpent),
    };

    private static bool IsWholeSerpent(ItemInstance item) =>
        item.DefId == TreasureIds.JadeSerpent && item.Condition != ConditionTier.SHATTERED;

    /// <summary>Finds room in a goblin's empty sack for stash items, for <see cref="StartRun"/> or a <see cref="RaidSetup"/>.</summary>
    /// <returns>Null when they do not all fit.</returns>
    public IReadOnlyList<PackedLoot>? FindRoom(GoblinVariantId goblin, IEnumerable<string> instanceIds)
    {
        var sack = new Sack(_catalog.GoblinVariants[goblin], _catalog.Items, PerksOf(goblin));
        var pack = new List<PackedLoot>();
        string[] ids = [.. instanceIds];
        foreach (var item in _stash.Where(item => ids.Contains(item.InstanceId)))
        {
            if (sack.FindPlace(item) is not { } place)
            {
                return null;
            }

            sack.Place(item, place.Area, place.Origin, place.Rotation);
            pack.Add(new PackedLoot(item.InstanceId, place.Area, place.Origin, place.Rotation));
        }

        return pack;
    }

    private Sack PackSack(GoblinVariantDef goblin, GoblinPerks perks, IReadOnlyList<PackedLoot> pack)
    {
        var sack = new Sack(goblin, _catalog.Items, perks);
        foreach (var (id, area, origin, rotation) in pack)
        {
            var item = _stash.Find(item => item.InstanceId == id)
                ?? throw new ArgumentException($"Instance '{id}' is not in the stash.", nameof(pack));
            var result = sack.Place(item, area, origin, rotation);
            if (result != SackResult.OK)
            {
                throw new ArgumentException($"'{id}' does not fit in the sack: {result}.", nameof(pack));
            }
        }

        return sack;
    }

    private GoblinPerks PerksOf(GoblinVariantId goblin, IReadOnlyList<int> perkIds, IReadOnlyList<TrickId>? tricks = null) =>
        new(_catalog.GoblinVariants[goblin], perkIds, _catalog.Perks, _tuning, tricks);

    private IReadOnlyList<string> CheckLoadout(GoblinVariantId goblin, IReadOnlyList<int> perkIds, IReadOnlyList<int> bought)
    {
        var def = _catalog.GoblinVariants[goblin];
        return PerkLoadoutValidator.Validate(new PerkLoadout(goblin, def.InnatePerkId, perkIds, bought), def, _catalog.Perks);
    }

    private static bool IsCoins(LootItem item) => item.Def.Stack?.Unit == StackUnit.GOLD;

    private LootItem ToLoot(ItemInstance item) => new(_catalog.Items[item.DefId], item);

    private Run RequireRun() => Run ?? throw new InvalidOperationException("The goblin is at home.");

    private void RequireHome()
    {
        if (Run is not null || Raid is not null)
        {
            throw new InvalidOperationException("A run or raid is already under way.");
        }
    }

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
        Require(state.Xp >= 0, "xp cannot be negative.");
        Require(
            state.Perks is not null && state.Perks.Distinct().Count() == state.Perks.Count && state.Perks.All(IsSellable),
            "perks is invalid.");
        Require(
            state.Equipped is not null && state.Equipped.All(entry => entry is not null) &&
            state.Equipped.DistinctBy(entry => entry.Goblin).Count() == state.Equipped.Count &&
            state.Equipped.All(entry => IsLoadout(entry.Goblin, entry.PerkIds)),
            "equipped is invalid.");

        Require(
            state.Unlocked is not null && state.Unlocked.Distinct().Count() == state.Unlocked.Count &&
            state.Unlocked.All(_catalog.GoblinVariants.ContainsKey),
            "unlocked is invalid.");
        Require(state.TunnelsCrawled >= 0, "tunnelsCrawled cannot be negative.");
        Require(
            AreTricks(state.Streak) && (state.KeptTrick is { } kept ? state.Streak.Contains(kept) : state.Streak.Count == 0),
            "streak or keptTrick is invalid.");

        // The goblin on a run is not checked, because a trip that has begun may always be finished.
        if (state.Run is { } run)
        {
            // Finishing a theme unlocks the next, so no run can be deeper than that.
            var deepest = Math.Min(state.FinishedThemes + 1, FloorDef.ThemeCount) * FloorDef.FloorsPerTheme;
            Require(run.Floor >= 1 && run.Floor <= deepest, "run.floor is not unlocked.");
            CheckRun(run, "run", minHp: 1);
        }

        Require(state.Trips is null or >= 0, "trips cannot be negative.");
        Require(
            state.Feats is not null && state.Feats.All(feat => feat is { Done: >= 0 } && Enum.IsDefined(feat.Trick)) &&
            state.Feats.DistinctBy(feat => feat.Trick).Count() == state.Feats.Count,
            "feats is invalid.");
        Require(state.LastSquad is not { } squad || Enum.IsDefined(squad), "lastSquad is invalid.");
        Require(state.RaidLevel >= 1 && state.RaidLevel <= _raids.MaxLevel, "raidLevel is out of range.");
        Require(state.RaidsSurvived >= 0 && state.TaxFreeTrips >= 0, "raidsSurvived or taxFreeTrips cannot be negative.");
        Require(
            state.Cogs >= 0 && state.BurrowLevel is >= 0 and <= RaidRules.TopBurrowLevel, "cogs or burrowLevel is out of range.");
        if (state.Raid is { } raid)
        {
            Require(state.Run is null, "raid and run cannot both be under way.");
            Require(raid.Level >= 1 && raid.Level <= _raids.MaxLevel, "raid.level is out of range.");
            Require(raid.WorthGP >= 0 && raid.WantsGP >= 0, "raid.worthGP or raid.wantsGP is invalid.");
            Require(
                raid.Locked is not null && raid.Locked.All(id => state.Stash?.Any(item => item?.InstanceId == id) == true) &&
                raid.LockedGold >= 0 && raid.LockedGold <= state.GoldGP,
                "raid.locked or raid.lockedGold is invalid.");
            Require(IsFight(raid.Fight, state.BurrowLevel), "raid.fight is invalid.");
            if (raid.Defender is null)
            {
                errors.Add("raid.defender is missing.");
            }
            else
            {
                Require(raid.Defender.Floor == 0, "raid.defender.floor must be 0.");
                CheckRun(raid.Defender, "raid.defender", minHp: 0);
            }
        }

        return errors;

        // A goblin that defends its home can be out with no health left.
        void CheckRun(RunState run, string path, int minHp)
        {
            Require(
                _catalog.GoblinVariants.TryGetValue(run.Goblin, out var goblin) && run.Hp >= minHp && run.Hp <= goblin.HpMax,
                $"{path}.goblin or {path}.hp is invalid.");
            Require(run.StartHeat >= 0 && run.StartHeat <= maxHeat, $"{path}.startHeat must be in [0, {maxHeat}].");
            Require(run.Taken is not null && run.Taken.All(id => id is not null), $"{path}.taken is invalid.");
            Require(run.Packed is not null && run.Packed.All(id => id is not null), $"{path}.packed is invalid.");
            Require(run.SackDurability is >= 0 and <= 1.5, $"{path}.sackDurability must be in [0, 1.5].");
            Require(run.PoisonSeconds >= 0 && double.IsFinite(run.PoisonSeconds), $"{path}.poisonSeconds is invalid.");
            Require(
                run.Food is { } food && new[] { food.HealthLeft, food.StaminaLeft, food.HasteSeconds, food.ShroomSeconds, food.ShadowSeconds }
                    .All(IsTime),
                $"{path}.food is invalid.");
            Require(run.TearChecks >= 0, $"{path}.tearChecks cannot be negative.");
            Require(run.FloorNow is null || IsValid(run.FloorNow), $"{path}.floorNow is invalid.");
            CheckItems(
                run.FloorNow?.Squads?.SelectMany(squad => squad?.Heroes ?? []).SelectMany(hero => hero?.Carried ?? []) ?? [],
                $"{path}.floorNow");
            Require(run.Handed >= 0 && run.Sold is not null, $"{path}.handed or {path}.sold is invalid.");
            Require(run.Restocks >= 0, $"{path}.restocks cannot be negative.");
            Require(IsLoadout(run.Goblin, run.Perks), $"{path}.perks is invalid.");
            Require(AreTricks(run.Tricks) && run is { PicksLeft: >= 0, Picked: >= 0 }, $"{path}.tricks, picksLeft or picked is invalid.");
            Require(run.Ways is null || AreWays(run.Ways, run.Floor), $"{path}.ways is invalid.");
            Require(run.UnseenFloors is >= 0 and < FloorDef.FloorsPerTheme, $"{path}.unseenFloors is out of range.");
            Require(
                run.Crawled is not null && run.Crawled.All(tunnel => tunnel >= 0) && run.Crawled.Distinct().Count() == run.Crawled.Count,
                $"{path}.crawled is invalid.");
            CheckItems(run.SentHome, $"{path}.sentHome");
            CheckItems(run.Dropped?.Select(entry => entry?.Item), $"{path}.dropped");
            CheckItems(run.Carried?.Select(entry => entry?.Item), $"{path}.carried");
        }

        bool IsSellable(int id) => _catalog.Perks.TryGetValue(id, out var perk) && PerkIds.IsForSale(perk);

        bool IsLoadout(GoblinVariantId goblin, IReadOnlyList<int>? perkIds) => perkIds is not null && state.Perks is not null &&
            _catalog.GoblinVariants.ContainsKey(goblin) && CheckLoadout(goblin, perkIds, state.Perks).Count == 0;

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
                Require(item.CurseState is null || IsTime(item.CurseState.AsleepSeconds), $"{path}: asleepSeconds is invalid.");
                Require(item.Used >= 0, $"{path}: used cannot be negative.");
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

    private bool IsFight(RaidFight? fight, int burrowLevel) =>
        fight is { Traps: not null, Corroded: not null, Rusted: not null, Loaded: not null } &&
        fight.Morale >= 0 && fight.Morale <= _raids.StartMorale && (fight.SinceTrapSeconds is not { } since || IsTime(since)) &&
        fight.Traps.Count == RaidRules.Places.Count &&
        fight.Traps.Index().All(entry => entry.Item is not { } trap || (Enum.IsDefined(trap.Kind) &&
            RaidRules.ZoneOf(trap.Kind) == RaidRules.Places[entry.Index] && RaidRules.IsBuilt(entry.Index, burrowLevel)));

    private static bool AreTricks(IReadOnlyList<TrickId>? tricks) =>
        tricks is not null && tricks.All(Enum.IsDefined) && tricks.Distinct().Count() == tricks.Count;

    private static bool AreWays(IReadOnlyList<Way> ways, int floor) =>
        ways.Count <= FloorDef.FloorsPerTheme && ways.Count <= Math.Max(0, floor) && ways.All(way => way is not null &&
            Enum.IsDefined(way.Squad) && Enum.IsDefined(way.Mood) && (way.Prize is not { } prize || Enum.IsDefined(prize)));

    private static bool IsTime(double seconds) => seconds >= 0 && double.IsFinite(seconds);

    private static bool IsValid(FloorState floor)
    {
        return floor.Seconds >= 0 && double.IsFinite(floor.Seconds) && floor.Monsters is not null &&
            floor.Monsters.All(IsMonster) && floor.Traps is not null && floor.Traps.All(IsSpot) &&
            floor.Dust is not null && floor.Dust.All(patch => patch is not null && IsSpot(patch.At) && IsTime(patch.SecondsLeft)) &&
            floor.Hazards is not null && floor.Hazards.All(IsHazard) && floor.Marks is not null && floor.Marks.All(IsSpot) &&
            floor.Squads is { Count: > 0 } && floor.Squads.All(IsSquad) &&
            (floor.Hunted is null || (floor.Hunted.Stamina is { Value: >= 0 and <= 1000, RestedSeconds: >= 0 } &&
                IsSpot(floor.Hunted.Position)));

        static bool IsSquad(SquadSnapshot? squad) =>
            squad is { Level: >= 1 and <= 100, ProgressM: >= 0, Heroes: not null, ActivitySeconds: >= 0, NextRoom: >= 0, TookHere: >= 0 } &&
            Enum.IsDefined(squad.Squad) && Enum.IsDefined(squad.Activity) && double.IsFinite(squad.ActivitySeconds) && double.IsFinite(squad.ProgressM) &&
            squad.Heroes.All(IsHero) &&
            squad.Heroes.Select(hero => hero.Class).SequenceEqual(WayRules.Of(squad.Squad).Members);

        static bool IsHero(HeroSnapshot? hero) =>
            hero is { Health: >= 0, Meter: >= 0 and <= 100, Alert: null or HeroState.INVESTIGATE or HeroState.GOBLIN_HUNT, Carried: not null } &&
            IsSpot(hero.Position) && (hero.LastKnown is not { } known || IsSpot(known)) && double.IsFinite(hero.FacingDegrees) &&
            new[]
            {
                hero.OnRoute ?? 0, hero.RejoinAt, hero.SearchedSeconds, hero.NextHitSeconds, hero.StaggeredSeconds, hero.SteadySeconds,
                hero.BlindSeconds, hero.StuckSeconds, hero.BaitedSeconds, hero.RageSeconds, hero.KnockedOutSeconds,
                hero.OffBalanceSeconds, hero.RaiseSeconds ?? 0, hero.DazedSeconds,
            }.All(IsTime);

        static bool IsMonster(MonsterSnapshot? monster) =>
            monster is { Seconds: >= 0, NextHitSeconds: >= 0 } && Enum.IsDefined(monster.Mood) &&
            double.IsFinite(monster.Seconds) && double.IsFinite(monster.NextHitSeconds) &&
            IsSpot(monster.Position) && IsSpot(monster.Anchor) && IsTime(monster.StunSeconds);

        static bool IsHazard(FloorHazard? hazard) =>
            hazard is { Caught: not null } && Enum.IsDefined(hazard.Kind) && IsSpot(hazard.At) &&
            (hazard.SecondsLeft is { } left ? IsTime(left) : hazard.Kind == HazardKind.WIRE) && hazard.Caught.All(name => name is not null);

        static bool IsSpot(WorldPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);
    }

    private Run Restore(RunState state, string path, List<string> errors, Action<TrickId, int>? achieve = null)
    {
        var goblin = _catalog.GoblinVariants[state.Goblin];
        var perks = PerksOf(state.Goblin, state.Perks, state.Tricks);
        var sack = new Sack(goblin, _catalog.Items, perks);
        foreach (var carried in state.Carried)
        {
            var item = carried.Item;
            var area = carried.InPocket ? SackArea.SECRET_POCKET
                : carried.InPotionSlot ? SackArea.POTION_SLOTS
                : carried.InHand ? Sack.HandFor(_catalog.Items[item.DefId]) ?? SackArea.WEAPON_HAND
                : SackArea.MAIN;
            if (item.Placement is not { HasValidRotation: true } placement ||
                sack.Place(item, area, placement.Origin, placement.Rotation) != SackResult.OK)
            {
                errors.Add($"{path}.carried: '{item.InstanceId}' does not fit in the sack.");
            }
        }

        return new Run(state, goblin, sack, perks, OnChanged, achieve);
    }
}
