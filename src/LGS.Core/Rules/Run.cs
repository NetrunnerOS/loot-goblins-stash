using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>
/// One trip through the three floors of a theme. It only ever moves down, so a floor that was
/// left cannot be entered again. Take and drop loot here rather than on <see cref="Sack"/>, so
/// that the floor remembers it. <see cref="Campaign"/> starts and ends runs.
/// </summary>
public sealed class Run
{
    private readonly GoblinVariantDef _goblin;
    private readonly Action _changed;
    private readonly Action<TrickId, int>? _achieve;
    private readonly HashSet<string> _packed;
    private readonly HashSet<string> _taken;
    private readonly List<DroppedItem> _dropped;
    private readonly List<ItemInstance> _sentHome;
    private readonly SortedSet<int> _sold;
    private readonly SortedSet<int> _crawled;
    private readonly List<Way> _ways;
    private int _handed;
    private int _tearChecks;
    private bool _ended;

    /// <param name="achieve">Counts something toward earning a trick. Null in raids, where nothing counts.</param>
    internal Run(
        RunState state, GoblinVariantDef goblin, Sack sack, GoblinPerks perks, Action changed, Action<TrickId, int>? achieve = null)
    {
        _goblin = goblin;
        Perks = perks;
        _changed = changed;
        _achieve = achieve;
        _packed = [.. state.Packed];
        _taken = [.. state.Taken];
        _dropped = [.. state.Dropped];
        Sack = sack;
        Seed = state.Seed;
        StartHeat = state.StartHeat;
        Floor = state.Floor;
        Hp = state.Hp;
        Spotted = state.Spotted;
        SpottedHere = state.SpottedHere;
        UnseenFloors = state.UnseenFloors;
        PassageOpen = state.PassageOpen;
        SackDurability = state.SackDurability;
        _tearChecks = state.TearChecks;
        PoisonSeconds = state.PoisonSeconds;
        Food = state.Food;
        FloorNow = state.FloorNow;
        _sentHome = [.. state.SentHome];
        _sold = [.. state.Sold];
        _crawled = [.. state.Crawled];
        Restocks = state.Restocks;
        _handed = state.Handed;
        PicksLeft = state.PicksLeft;
        Picked = state.Picked;
        Slipped = state.Slipped;
        BasketSent = state.BasketSent;
        _ways = [.. state.Ways ?? Enumerable.Repeat(Way.Usual, FloorOfTrip)];
    }

    public GoblinVariantId Goblin => _goblin.Id;

    public Sack Sack { get; }

    /// <summary>What the goblin's perks and tricks change. Perks stay the same for the whole run, and it picks tricks between floors.</summary>
    public GoblinPerks Perks { get; private set; }

    /// <summary>How many tricks the goblin still has to pick before it goes on. See <see cref="Campaign.TrickOffer"/>.</summary>
    public int PicksLeft { get; private set; }

    /// <summary>How many tricks it has picked on this trip.</summary>
    internal int Picked { get; private set; }

    /// <summary>True once <see cref="TrickId.SLIPPERY"/> has saved the goblin on this trip.</summary>
    public bool Slipped { get; private set; }

    /// <summary>True once the dumbwaiter has taken loot home from this floor without the goblin.</summary>
    public bool BasketSent { get; private set; }

    /// <summary>The ways into the floors of this trip so far, the current one last.</summary>
    public IReadOnlyList<Way> Ways => _ways.AsReadOnly();

    /// <summary>The way into the current floor.</summary>
    public Way Way => ChoosesWay || _ways.Count == 0 ? Way.Usual : _ways[^1];

    /// <summary>True until the player has chosen the way into the current floor. See <see cref="Campaign.WayOffer"/>.</summary>
    public bool ChoosesWay => _ways.Count < FloorOfTrip;

    /// <summary>With <see cref="StartHeat"/> and <see cref="Ways"/>, generates the floors.</summary>
    public long Seed { get; }

    /// <summary>The player's Heat when the run began, which sets the vault's gold and the heroes' level.</summary>
    public double StartHeat { get; }

    /// <summary>1 to 12.</summary>
    public int Floor { get; private set; }

    public int Theme => ((Floor - 1) / FloorDef.FloorsPerTheme) + 1;

    /// <summary>1 to 3.</summary>
    public int FloorOfTrip => ((Floor - 1) % FloorDef.FloorsPerTheme) + 1;

    public bool OnLastFloor => Floor % FloorDef.FloorsPerTheme == 0;

    public int Hp { get; private set; }

    /// <summary>True once a hero has spotted the goblin, on any floor of this run.</summary>
    public bool Spotted { get; private set; }

    /// <summary>True once a hero has hunted the goblin on this floor.</summary>
    public bool SpottedHere { get; private set; }

    /// <summary>Floors already left on which no hero hunted the goblin.</summary>
    internal int UnseenFloors { get; private set; }

    /// <summary>True once the goblin has opened this floor's hidden passage.</summary>
    public bool PassageOpen { get; private set; }

    /// <summary>Tunnels on this floor that the goblin has crawled from end to end. See <see cref="Campaign.CrawlTunnel"/>.</summary>
    public IReadOnlySet<int> Crawled => _crawled;

    /// <summary>
    /// <see cref="GoblinPerks.NewSack"/>, usually 1, is a sack with no wear and 0 is in rags. It wears for the whole run.
    /// </summary>
    public double SackDurability { get; private set; }

    /// <summary>Time until poison wears off, or 0. It lasts when the goblin leaves the floor.</summary>
    public double PoisonSeconds { get; private set; }

    /// <summary>What the goblin ate or drank and still feels.</summary>
    public FoodEffects Food { get; private set; }

    /// <summary>The heroes on this floor, or null when it has just been entered.</summary>
    public FloorState? FloorNow { get; private set; }

    /// <summary>Ids of the items brought from the stash. They add no Heat when they come home again.</summary>
    public IReadOnlySet<string> Packed => _packed;

    /// <summary>Generated loot to leave out when this floor is rebuilt from the seed.</summary>
    public IReadOnlySet<string> Taken => _taken;

    /// <summary>Items to lay out on this floor on top of its generated loot.</summary>
    public IReadOnlyList<DroppedItem> Dropped => _dropped.AsReadOnly();

    /// <summary>Picks an item up from the floor. Its id must be unique within the run.</summary>
    public SackResult Take(ItemInstance loot, SackArea area, GridPoint origin, int rotation)
    {
        var (item, dropped) = OnFloor(loot);
        var result = Sack.Place(item, area, origin, rotation);
        if (result == SackResult.OK)
        {
            PickedUp(item, dropped);
            _changed();
        }

        return result;
    }

    /// <summary>Adds a stack on the floor to one in the sack. What does not fit stays on its tile.</summary>
    public SackResult TakeOnto(ItemInstance loot, GridPoint tile, string intoId)
    {
        var (item, dropped) = OnFloor(loot);
        var result = Sack.TopUp(item, intoId, out var leftover);
        if (result == SackResult.OK)
        {
            PickedUp(item, dropped);
            if (leftover is not null)
            {
                _dropped.Add(new DroppedItem(leftover, dropped?.Tile ?? tile));
            }

            _changed();
        }

        return result;
    }

    public SackResult Drop(string instanceId, GridPoint tile)
    {
        RequireActive();
        var result = Sack.Remove(instanceId, out var item);
        if (result == SackResult.OK)
        {
            _dropped.Add(new DroppedItem(item!, tile));
            _changed();
        }

        return result;
    }

    /// <summary>Moves or turns an item inside the sack.</summary>
    public SackResult Rearrange(string instanceId, SackArea area, GridPoint origin, int rotation) =>
        ChangeSack(() => Sack.Move(instanceId, area, origin, rotation));

    /// <summary>Turns an item upside down where it lies, which always fits. An hourglass then starts over.</summary>
    public SackResult Flip(string instanceId) => ChangeSack(() =>
    {
        var item = Sack.Items.First(item => item.Instance.InstanceId == instanceId);
        var result = Sack.Move(instanceId, item.Area, item.Placement.Origin, (item.Placement.Rotation + 180) % 360);
        if (result == SackResult.OK)
        {
            Sack.Improve(instanceId, old => CurseRules.Flipped(item.Def, old));
        }

        return result;
    });

    /// <summary>
    /// Moves the clocks of carried curses forward. It does not hurt the goblin itself, and does not save.
    /// </summary>
    public IReadOnlyList<CurseEvent> StepCurses(double seconds)
    {
        RequireActive();
        CurseRules.Wake(Sack, seconds);
        return
        [
            .. CurseRules.Step(Sack, seconds * Perks.CursePace)
                .Select(curse => curse.What == CurseHappening.DAMAGE ? curse with { Amount = Perks.CurseDamage(curse.Amount) } : curse)
                .Where(curse => curse.What != CurseHappening.DAMAGE || curse.Amount > 0),
        ];
    }

    /// <summary>Joins two stacks inside the sack. What does not fit stays where it was.</summary>
    public SackResult Merge(string fromId, string intoId) => ChangeSack(() => Sack.Merge(fromId, intoId));

    /// <summary>
    /// Makes one tear check on the sack as it is packed now. The rolls depend only on the run's seed
    /// and how many checks it has had. Spilled items join <see cref="Dropped"/>, and fragile ones shatter.
    /// </summary>
    /// <param name="loadRatio">From <see cref="LoadRules.Ratio"/>.</param>
    /// <param name="tile">Where spilled items land.</param>
    public SeamTear CheckSeam(SeamTearRules rules, double loadRatio, GridPoint tile)
    {
        RequireActive();
        var random = new RandomStream(Seed, $"run.tear{_tearChecks}");
        var chance = rules.Probability(loadRatio, SackDurability, Sack.SharpPenalty, Perks.TearThresholdL);
        var outcome = rules.Resolve(chance, SackDurability, random.NextDouble(), random.NextDouble());
        _tearChecks++;
        SackDurability = outcome.DurabilityAfter;
        var loose = Sack.CanSpill.Select(item => item.Instance.InstanceId).ToArray();
        random.Shuffle(loose);
        var spilled = new List<ItemInstance>();
        foreach (var id in loose.Take(outcome.SpillCount))
        {
            var fragile = Sack.Items.First(item => item.Instance.InstanceId == id).Def.Tags.Contains(ItemTag.FRAGILE);
            Sack.Remove(id, out var item);
            var fallen = fragile ? item! with { Condition = ConditionTier.SHATTERED } : item!;
            if (fallen.Condition != item!.Condition)
            {
                Achieve(TrickId.VOLATILE_RECYCLING, 1);
            }

            spilled.Add(fallen);
            _dropped.Add(new DroppedItem(fallen, tile));
        }

        _changed();
        return new SeamTear(outcome, spilled);
    }

    /// <summary>Uses up a carried repair kit. A sack never gets better than new.</summary>
    /// <param name="amount">Durability to give back.</param>
    public void MendSack(string kitId, double amount)
    {
        RequireActive();
        if (!double.IsFinite(amount) || amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Must be finite and positive.");
        }

        UseUp(kitId);
        SackDurability = Math.Min(Perks.NewSack, SackDurability + amount);
        _changed();
    }

    /// <summary>Poisons the goblin. More poison starts the time over and does not add up.</summary>
    public void Poison(double seconds)
    {
        RequireActive();
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        PoisonSeconds = Math.Max(PoisonSeconds, seconds);
        _changed();
    }

    /// <summary>Moves poison forward in time. The harm it does is the caller's job, and saves it.</summary>
    /// <returns>How many whole seconds of poison ended, counted back from when it wears off.</returns>
    public int StepPoison(double seconds)
    {
        RequireActive();
        // Rounded, so that many small steps still add up to whole seconds.
        var after = Math.Max(0, Math.Round(PoisonSeconds - seconds, 6));
        var ended = (int)(Math.Ceiling(PoisonSeconds) - Math.Ceiling(after));
        PoisonSeconds = after;
        return ended;
    }

    /// <summary>True for something carried that the goblin could eat or drink, and that would do something now.</summary>
    public bool CanConsume(string instanceId) => Find(instanceId) is { } food && food.Def.Id switch
    {
        SupplyIds.HealingDraught or SupplyIds.RatJerky => Hp + Food.HealthLeft < Perks.HpMax,
        SupplyIds.AntivenomMoss => PoisonSeconds > 0,
        _ => FoodRules.IsFood(food.Def.Id),
    };

    /// <summary>Eats or drinks something carried. Check <see cref="CanConsume"/> first.</summary>
    public void Consume(string instanceId, FoodRules rules)
    {
        RequireActive();
        if (!CanConsume(instanceId))
        {
            throw new InvalidOperationException($"Eating '{instanceId}' would do nothing now.");
        }

        var id = Find(instanceId)!.Def.Id;
        UseUp(instanceId);
        Hp = Math.Min(Perks.HpMax, Hp + rules.HealthFrom(id));
        Food = rules.After(id, Food);
        PoisonSeconds = id == SupplyIds.AntivenomMoss ? 0 : PoisonSeconds;
        _changed();
    }

    /// <summary>Moves what the goblin ate or drank forward in time, which can heal it. It does not save.</summary>
    /// <returns>The stamina it gave.</returns>
    public double StepFood(double seconds, FoodRules rules)
    {
        RequireActive();
        var (left, health, stamina) = rules.Step(Food, seconds);
        Food = left;
        Hp = Math.Min(Perks.HpMax, Hp + health);
        return stamina;
    }

    /// <summary>Uses up one carried supply.</summary>
    public void Use(string instanceId)
    {
        RequireActive();
        UseUp(instanceId);
        _changed();
    }

    /// <summary>
    /// True when a wrap would change something about an item. Wax only silences what clinks. Silk also keeps an item
    /// from spilling, so it can go over wax.
    /// </summary>
    public bool CanWrap(string wrapId, string instanceId) => wrapId != instanceId && Find(instanceId) is { } item &&
        Find(wrapId)?.Def.Id switch
        {
            SupplyIds.MuffleWax => item.Instance.Wrap is null && item.Def.Clink > 0,
            SupplyIds.SilkWrap => item.Instance.Wrap != ItemWrap.GOSSAMER_SILK,
            _ => false,
        };

    /// <summary>Uses up a wrap to silence an item until it comes home.</summary>
    /// <returns>False when that would do nothing.</returns>
    public bool Wrap(string wrapId, string instanceId)
    {
        RequireActive();
        if (!CanWrap(wrapId, instanceId))
        {
            return false;
        }

        var wrap = Find(wrapId)!.Def.Id == SupplyIds.SilkWrap ? ItemWrap.GOSSAMER_SILK : ItemWrap.MUFFLE_WAX;
        UseUp(wrapId);
        Sack.Improve(instanceId, old => old with { Wrap = wrap });
        _changed();
        return true;
    }

    /// <summary>True when a carried phial of Holy Water could put an item's curse to sleep.</summary>
    public bool CanCalmCurse(string waterId, string instanceId) =>
        Find(waterId)?.Def.Id == SupplyIds.HolyWater && Find(instanceId) is { } item && CurseRules.IsCursed(item.Def, item.Instance);

    /// <summary>Uses up Holy Water to put an item's curse to sleep. More water starts the time over.</summary>
    /// <returns>False when the item is not cursed.</returns>
    public bool CalmCurse(string waterId, string instanceId, double seconds)
    {
        RequireActive();
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Must be finite and positive.");
        }

        if (!CanCalmCurse(waterId, instanceId))
        {
            return false;
        }

        UseUp(waterId);
        Sack.Improve(instanceId, old => old with
        {
            CurseState = (old.CurseState ?? new CurseState(true, [])) with { AsleepSeconds = seconds },
        });
        _changed();
        return true;
    }

    /// <summary>Opens this floor's hidden passage for good.</summary>
    /// <param name="toolId">A carried item that opening it wears out, if any.</param>
    /// <param name="uses">How often that tool can be used before it is gone.</param>
    public void OpenPassage(string? toolId = null, int uses = 1)
    {
        RequireActive();
        ArgumentOutOfRangeException.ThrowIfLessThan(uses, 1);
        if (toolId is not null)
        {
            var used = Sack.Items.First(item => item.Instance.InstanceId == toolId).Instance.Used + 1;
            if (used >= uses)
            {
                UseUp(toolId);
            }
            else
            {
                Sack.Improve(toolId, old => old with { Used = used });
            }
        }

        PassageOpen = true;
        _changed();
    }

    public void MarkSpotted()
    {
        RequireActive();
        Spotted = true;
        SpottedHere = true;
        _changed();
    }

    /// <summary>Loot that Murk has already taken home.</summary>
    public IReadOnlyList<ItemInstance> SentHome => _sentHome.AsReadOnly();

    /// <summary>Hands one item over for good, or one unit of a stack.</summary>
    /// <returns>False when a curse keeps it in the sack.</returns>
    public bool Give(string instanceId)
    {
        RequireActive();
        if (Sack.RemoveOne(instanceId, out _) != SackResult.OK)
        {
            return false;
        }

        _changed();
        return true;
    }

    /// <summary>Puts an item a monster gives the goblin on the floor.</summary>
    public ItemInstance Receive(string defId, GridPoint tile)
    {
        RequireActive();
        var item = new ItemInstance(NextHandedId(), defId);
        _dropped.Add(new DroppedItem(item, tile));
        _changed();
        return item;
    }

    /// <summary>Raises an item's condition by one step.</summary>
    /// <returns>False when it cannot get any better.</returns>
    public bool ImproveCondition(string instanceId)
    {
        RequireActive();
        var item = Sack.Items.First(item => item.Instance.InstanceId == instanceId);
        if (!CanImprove(item))
        {
            return false;
        }

        Sack.Improve(instanceId, old => old with { Condition = old.Condition + 1 });
        _changed();
        return true;
    }

    public static bool CanImprove(SackItem item) => HasCondition(item.Def) && item.Instance.Condition != ConditionTier.MASTERWORK;

    /// <summary>False for supplies and stacks.</summary>
    public static bool HasCondition(ItemDef item) =>
        item.Stack is null && item.Category is not (ItemCategory.E or ItemCategory.F);

    /// <summary>Lifts a carried item's curse for good.</summary>
    /// <returns>False when it has none.</returns>
    public bool LiftCurse(string instanceId)
    {
        RequireActive();
        var lifted = Sack.Cleanse(instanceId);
        if (lifted)
        {
            _changed();
        }

        return lifted;
    }

    /// <summary>Sends loot home ahead of the goblin. Items a curse keeps in the sack cannot go.</summary>
    public void SendHome(IEnumerable<string> instanceIds)
    {
        RequireActive();
        foreach (var id in instanceIds)
        {
            if (Sack.Remove(id, out var item) == SackResult.OK)
            {
                _sentHome.Add(item!);
            }
        }

        _changed();
    }

    /// <summary>True for loot that the dumbwaiter could take home without the goblin now.</summary>
    /// <param name="instanceIds">No more squares together than <see cref="GoblinPerks.BasketCells"/>.</param>
    public bool CanSendBasket(IReadOnlyCollection<string> instanceIds)
    {
        var items = instanceIds.Distinct().Select(Find).ToArray();
        return !BasketSent && items.Length > 0 && items.All(item => item is { Placement.Locked: false }) &&
            items.Sum(item => item!.Def.Footprint.Cells) <= Perks.BasketCells;
    }

    /// <summary>Sends loot home by the dumbwaiter, once per floor. Getting caught no longer loses it.</summary>
    /// <returns>False when it cannot go.</returns>
    public bool SendBasket(IReadOnlyCollection<string> instanceIds)
    {
        RequireActive();
        if (!CanSendBasket(instanceIds))
        {
            return false;
        }

        BasketSent = true;
        SendHome(instanceIds.Distinct());
        return true;
    }

    /// <summary>Counts something the goblin did toward earning a trick. The next change saves it.</summary>
    public void Achieve(TrickId trick, int times) => _achieve?.Invoke(trick, times);

    internal IReadOnlySet<int> Sold => _sold;

    /// <summary>How often Barnaby has put out new things for sale.</summary>
    internal int Restocks { get; private set; }

    internal void Restock(string jerkyId)
    {
        RequireActive();
        UseUp(jerkyId);
        Restocks++;
        _sold.Clear();
        _changed();
    }

    /// <summary>Puts a bought item straight in the sack. Like packed items, it adds no Heat.</summary>
    internal SackResult Buy(int slot, string defId, SackArea area, GridPoint origin, int rotation)
    {
        RequireActive();
        var item = new ItemInstance($"handed{_handed + 1}", defId);
        var result = Sack.Place(item, area, origin, rotation);
        if (result == SackResult.OK)
        {
            _handed++;
            _sold.Add(slot);
            _packed.Add(item.InstanceId);
        }

        return result;
    }

    internal void Appraise(string instanceId) => Sack.Improve(instanceId, old => old with { Identified = true });

    internal void MendFully() => SackDurability = Math.Max(SackDurability, Perks.NewSack);

    private string NextHandedId() => $"handed{++_handed}";

    /// <summary>
    /// Takes one item, or one unit of a stack, out of the sack and breaks it on a tile. It lies there shattered. What was
    /// shattered before is gone, and so is what has no condition, such as a supply.
    /// </summary>
    /// <returns>False when a curse keeps it in the sack.</returns>
    public bool Smash(string instanceId, GridPoint tile)
    {
        RequireActive();
        var item = Sack.Items.First(item => item.Instance.InstanceId == instanceId);
        if (Sack.RemoveOne(instanceId, out var thrown) != SackResult.OK)
        {
            return false;
        }

        Achieve(TrickId.VOLATILE_RECYCLING, 1);
        if (HasCondition(item.Def) && item.Instance.Condition != ConditionTier.SHATTERED)
        {
            _dropped.Add(new DroppedItem(thrown! with { Condition = ConditionTier.SHATTERED }, tile));
        }

        _changed();
        return true;
    }

    /// <summary>A hero picks up loot. <see cref="KeepFloor"/> saves it together with who carries it.</summary>
    /// <returns>The item as it lay there.</returns>
    public ItemInstance HeroTakes(ItemInstance loot)
    {
        var (item, dropped) = OnFloor(loot);
        PickedUp(item, dropped);
        return item;
    }

    /// <summary>
    /// The goblin takes loot out of a hero's hands. Without room in the sack it lands on the floor.
    /// <see cref="KeepFloor"/> saves it together with who no longer carries it.
    /// </summary>
    public void TakeFromHero(ItemInstance item, GridPoint tile)
    {
        RequireActive();
        if (Sack.FindPlace(item) is not { } place ||
            Sack.Place(item, place.Area, place.Origin, place.Rotation) != SackResult.OK)
        {
            _dropped.Add(new DroppedItem(item, tile));
        }
    }

    /// <summary>A hero falls or panics. <see cref="KeepFloor"/> saves it.</summary>
    public void HeroDrops(ItemInstance item, GridPoint tile)
    {
        RequireActive();
        _dropped.Add(new DroppedItem(item, tile));
    }

    /// <summary>Saves what the heroes are doing, so that quitting cannot shake off a chase.</summary>
    public void KeepFloor(FloorState state)
    {
        RequireActive();
        FloorNow = state;
        _changed();
    }

    public void Heal(int hp)
    {
        RequireActive();
        ArgumentOutOfRangeException.ThrowIfNegative(hp);
        Hp = (int)Math.Min((long)Hp + hp, Perks.HpMax);
        _changed();
    }

    /// <summary>A goblin that would be caught slips away once per trip, if it has the trick for it.</summary>
    internal void Hurt(int damage)
    {
        RequireActive();
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        Hp = Math.Max(0, Hp - damage);
        if (Hp == 0 && Perks.Has(TrickId.SLIPPERY) && !Slipped)
        {
            Slipped = true;
            Hp = Perks.SlipperyHealth;
        }
    }

    /// <summary>Adds a trick for the rest of the run. One that changes the most health keeps the share that is left.</summary>
    /// <param name="perks">With the new trick.</param>
    internal void Learn(GoblinPerks perks)
    {
        RequireActive();
        Hp = (int)Math.Ceiling((double)Hp * perks.HpMax / Perks.HpMax);
        Perks = perks;
        PicksLeft--;
        Picked++;
    }

    /// <summary>The first thing on each floor, before the floor is made.</summary>
    internal void Enter(Way way)
    {
        RequireActive();
        _ways.Add(way);
    }

    internal void GoDown()
    {
        RequireActive();
        if (ChoosesWay)
        {
            Enter(Way.Usual);
        }

        UnseenFloors += SpottedHere ? 0 : 1;
        SpottedHere = false;
        Floor++;
        _taken.Clear();
        _dropped.Clear();
        PassageOpen = false;
        BasketSent = false;
        _crawled.Clear();
        FloorNow = null;
        PicksLeft = SparePick is null ? 1 : 2;
    }

    /// <summary>The way that was left behind last, when it pays one more trick. The spare one is picked last.</summary>
    internal Way? SparePick => FloorOfTrip > 1 && _ways[FloorOfTrip - 2] is { Prize: PrizeId.SPARE_TRICK } way ? way : null;

    /// <summary>Leaves something out when this floor is rebuilt, without putting it in the sack.</summary>
    /// <returns>False when it was already taken.</returns>
    internal bool MarkTaken(string id)
    {
        RequireActive();
        return _taken.Add(id);
    }

    /// <returns>False when this tunnel has counted already.</returns>
    internal bool Crawl(int tunnel) => _crawled.Add(tunnel);

    internal void End() => _ended = true;

    internal RunState ToState() => new(
        Seed,
        StartHeat,
        Floor,
        Goblin,
        Hp,
        Spotted,
        [
            .. Sack.Items.Select(item => new CarriedItem(item.Instance, item.Area == SackArea.SECRET_POCKET)
            {
                InPotionSlot = item.Area == SackArea.POTION_SLOTS,
                InHand = item.Area is SackArea.WEAPON_HAND or SackArea.SHIELD_HAND,
            }),
        ],
        [.. _packed.Order(StringComparer.Ordinal)],
        [.. _taken.Order(StringComparer.Ordinal)],
        [.. _dropped])
    {
        PassageOpen = PassageOpen,
        SackDurability = SackDurability,
        TearChecks = _tearChecks,
        PoisonSeconds = PoisonSeconds,
        Food = Food,
        FloorNow = FloorNow,
        SentHome = [.. _sentHome],
        Handed = _handed,
        Sold = [.. _sold],
        Restocks = Restocks,
        Perks = Perks.Equipped,
        SpottedHere = SpottedHere,
        UnseenFloors = UnseenFloors,
        Crawled = [.. _crawled],
        Tricks = Perks.Tricks,
        PicksLeft = PicksLeft,
        Picked = Picked,
        Slipped = Slipped,
        BasketSent = BasketSent,
        Ways = [.. _ways],
    };

    // A dropped item is used as it was dropped, because it can differ from the generated one.
    private (ItemInstance Item, DroppedItem? Dropped) OnFloor(ItemInstance loot)
    {
        RequireActive();
        var dropped = _dropped.Find(entry => entry.Item.InstanceId == loot.InstanceId);
        if (dropped is null && _taken.Contains(loot.InstanceId))
        {
            throw new ArgumentException($"Instance '{loot.InstanceId}' was already taken.", nameof(loot));
        }

        return (dropped?.Item ?? loot, dropped);
    }

    private void PickedUp(ItemInstance item, DroppedItem? dropped)
    {
        if (dropped is null)
        {
            _taken.Add(item.InstanceId);
        }
        else
        {
            _dropped.Remove(dropped);
        }
    }

    private SackResult ChangeSack(Func<SackResult> change)
    {
        RequireActive();
        var result = change();
        if (result == SackResult.OK)
        {
            _changed();
        }

        return result;
    }

    private SackItem? Find(string instanceId) => Sack.Items.FirstOrDefault(item => item.Instance.InstanceId == instanceId);

    private void UseUp(string instanceId)
    {
        if (Sack.Remove(instanceId, out _) != SackResult.OK)
        {
            throw new InvalidOperationException($"Instance '{instanceId}' is locked in the sack.");
        }
    }

    private void RequireActive()
    {
        if (_ended)
        {
            throw new InvalidOperationException("This run is over.");
        }
    }
}
