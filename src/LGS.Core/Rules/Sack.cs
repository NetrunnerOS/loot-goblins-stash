using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum SackArea
{
    MAIN,
    SECRET_POCKET,

    /// <summary>The Alchemist's row of single squares for potions, powders and herbs. Nothing in it clinks.</summary>
    POTION_SLOTS,

    /// <summary>What the Hobgoblin fights with. See <see cref="HandRules"/>.</summary>
    WEAPON_HAND,

    /// <summary>What the Hobgoblin wards off blows with.</summary>
    SHIELD_HAND,
}

/// <summary>Why a player's action worked or was refused. A refusal changes nothing.</summary>
public enum SackResult
{
    OK, OUT_OF_BOUNDS, OVERLAP, CANNOT_TURN, NOT_FOR_POCKET, LOCKED, CANNOT_STACK, STACK_FULL,
    NOT_FOR_POTION_SLOTS, NOT_FOR_HAND,
}

public sealed record SackItem(ItemDef Def, ItemInstance Instance, SackArea Area)
{
    public Placement Placement => Instance.Placement!;
}

public sealed record PackedPlace(SackArea Area, GridPoint Origin, int Rotation);

/// <summary>
/// What one goblin carries: the main sack, the secret pocket and for some also potion slots or two hands, each its own
/// grid with (0, 0) at the top left. The pocket takes only SECRET_POCKET_OK items, and a hand takes one item with the
/// HOBGOBLIN_COMBAT tag. An item with an active GRID_LOCK curse can be put in, but not moved or taken out until it is
/// cleansed.
/// </summary>
public sealed class Sack
{
    // The longest weapon and the largest shield that he can hold.
    private static readonly GridFootprint WeaponHand = new(1, 3);
    private static readonly GridFootprint ShieldHand = new(2, 2);

    private readonly IReadOnlyDictionary<string, ItemDef> _catalog;
    private readonly List<SackItem> _items = [];

    private readonly GoblinPerks? _perks;

    /// <param name="perks">Null for a goblin with only what is in its own data.</param>
    public Sack(GoblinVariantDef goblin, IReadOnlyDictionary<string, ItemDef> catalog, GoblinPerks? perks = null)
        : this(goblin.SackGrid, perks?.SecretPocket ?? goblin.SecretPocket, catalog)
    {
        _perks = perks;
        PotionGrid = goblin.ReagentSlots > 0 ? new GridFootprint(goblin.ReagentSlots, 1) : default;
        CanHoldGear = goblin.Id == GoblinVariantId.HOBGOBLIN;
    }

    public Sack(GridFootprint mainGrid, GridFootprint pocketGrid, IReadOnlyDictionary<string, ItemDef> catalog)
    {
        if (!mainGrid.IsValid || !pocketGrid.IsValid)
        {
            throw new ArgumentException("Sack and secret-pocket grids must be positive.");
        }

        MainGrid = mainGrid;
        PocketGrid = pocketGrid;
        _catalog = catalog;
    }

    public GridFootprint MainGrid { get; }

    public GridFootprint PocketGrid { get; }

    /// <summary>0 by 0 for goblins without potion slots.</summary>
    public GridFootprint PotionGrid { get; }

    /// <summary>True for the Hobgoblin, who can hold a weapon and a shield.</summary>
    public bool CanHoldGear { get; }

    /// <summary>What he holds, one or two items.</summary>
    public IEnumerable<SackItem> Held => _items.Where(item => item.Area is SackArea.WEAPON_HAND or SackArea.SHIELD_HAND);

    public IReadOnlyList<SackItem> Items => _items.AsReadOnly();

    /// <summary>Weight of everything carried, pocket and curses included.</summary>
    public double CarriedKg => _items.Sum(item =>
        CurseRules.WeightKg(item.Def, item.Instance) * (IsPaddedMetal(item) ? _perks!.PaddedMetalMult : 1));

    /// <summary>Extra tear chance from sharp items that touch the edge of the main sack.</summary>
    public double SharpPenalty => ItemsIn(SackArea.MAIN).Where(TouchesEdge).Sum(item => item.Def.SharpBorderPenalty ?? 0);

    /// <summary>
    /// Items that a tear can spill: those at the edge of the main sack, unless they are locked in by a
    /// curse or wrapped in gossamer silk.
    /// </summary>
    public IEnumerable<SackItem> CanSpill => ItemsIn(SackArea.MAIN).Where(item =>
        TouchesEdge(item) && !item.Placement.Locked && item.Instance.Wrap != ItemWrap.GOSSAMER_SILK);

    public IEnumerable<SackItem> ItemsIn(SackArea area) => _items.Where(item => item.Area == area);

    public SackResult Place(ItemInstance item, SackArea area, GridPoint origin, int rotation)
    {
        var def = RequireValid(item);
        if (_items.Any(other => other.Instance.InstanceId == item.InstanceId))
        {
            throw new ArgumentException($"Instance '{item.InstanceId}' is already in the sack.", nameof(item));
        }

        var placed = At(def, item, area, origin, rotation);
        var result = CheckFit(placed);
        if (result == SackResult.OK)
        {
            _items.Add(placed);
        }

        return result;
    }

    /// <summary>The first free place for an item, in a hand or the secret pocket if it may go there. Changes nothing.</summary>
    public PackedPlace? FindPlace(ItemInstance item)
    {
        var def = RequireValid(item);
        return (
            from area in new[]
            {
                SackArea.WEAPON_HAND, SackArea.SHIELD_HAND, SackArea.SECRET_POCKET, SackArea.POTION_SLOTS, SackArea.MAIN,
            }
            let grid = GridOf(area)
            from rotation in new[] { 0, 90 }
            from y in Enumerable.Range(0, grid.Height)
            from x in Enumerable.Range(0, grid.Width)
            where CheckFit(At(def, item, area, new GridPoint(x, y), rotation)) == SackResult.OK
            select new PackedPlace(area, new GridPoint(x, y), rotation)).FirstOrDefault();
    }

    /// <summary>A stack that has room for at least one unit of another. Changes nothing.</summary>
    public SackItem? FindStack(ItemInstance loose) =>
        RequireValid(loose).Stack is { } stack
            ? _items.FirstOrDefault(item => IsSameKind(item.Instance, loose) && item.Instance.StackUnits < stack.MaxUnits)
            : null;

    /// <summary>Moves and turns an item in one step. To only turn it, pass its current origin.</summary>
    public SackResult Move(string instanceId, SackArea area, GridPoint origin, int rotation)
    {
        var result = CheckMove(instanceId, area, origin, rotation);
        if (result == SackResult.OK)
        {
            var index = IndexOf(instanceId);
            _items[index] = At(_items[index].Def, _items[index].Instance, area, origin, rotation);
        }

        return result;
    }

    /// <summary>What <see cref="Move"/> would answer. Changes nothing.</summary>
    public SackResult CheckMove(string instanceId, SackArea area, GridPoint origin, int rotation)
    {
        var current = _items[IndexOf(instanceId)];
        return current.Placement.Locked
            ? SackResult.LOCKED
            : CheckFit(At(current.Def, current.Instance, area, origin, rotation));
    }

    public GridFootprint GridOf(SackArea area) => area switch
    {
        SackArea.MAIN => MainGrid,
        SackArea.SECRET_POCKET => PocketGrid,
        SackArea.POTION_SLOTS => PotionGrid,
        SackArea.WEAPON_HAND => CanHoldGear ? WeaponHand : default,
        SackArea.SHIELD_HAND => CanHoldGear ? ShieldHand : default,
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };

    public SackResult Remove(string instanceId, out ItemInstance? removed)
    {
        var index = IndexOf(instanceId);
        if (_items[index].Placement.Locked)
        {
            removed = null;
            return SackResult.LOCKED;
        }

        removed = _items[index].Instance with { Placement = null };
        _items.RemoveAt(index);
        return SackResult.OK;
    }

    /// <summary>Takes one unit off a stack, or the whole item when it is the last.</summary>
    public SackResult RemoveOne(string instanceId, out ItemInstance? removed)
    {
        var index = IndexOf(instanceId);
        var item = _items[index].Instance;
        if (item.StackUnits == 1 || _items[index].Placement.Locked)
        {
            return Remove(instanceId, out removed);
        }

        removed = item with { StackUnits = 1, Placement = null };
        _items[index] = _items[index] with { Instance = item with { StackUnits = item.StackUnits - 1 } };
        return SackResult.OK;
    }

    /// <summary>Replaces an item with a changed version of itself, in the same place. Its curse can let go of it or lock it in.</summary>
    internal void Improve(string instanceId, Func<ItemInstance, ItemInstance> change)
    {
        var index = IndexOf(instanceId);
        var item = _items[index];
        var changed = change(item.Instance);
        _items[index] = item with
        {
            Instance = changed with { Placement = item.Placement with { Locked = IsGridLocked(item.Def, changed) } },
        };
    }

    /// <summary>Takes gold from a coin pouch that touches an item. An emptied pouch is gone.</summary>
    /// <returns>False when no pouch beside it holds that much. Nothing is taken then.</returns>
    internal bool TakeCoinsBeside(string instanceId, int gold)
    {
        var item = _items[IndexOf(instanceId)];
        var index = _items.FindIndex(other => other.Def.Stack?.Unit == StackUnit.GOLD &&
            other.Instance.StackUnits >= gold && other.Area == item.Area && Touch(item, other));
        if (index < 0)
        {
            return false;
        }

        var left = _items[index].Instance.StackUnits - gold;
        if (left == 0)
        {
            _items.RemoveAt(index);
        }
        else
        {
            _items[index] = _items[index] with { Instance = _items[index].Instance with { StackUnits = left } };
        }

        return true;
    }

    /// <summary>Moves units between two stacks in the sack. What does not fit stays where it was.</summary>
    public SackResult Merge(string fromId, string intoId)
    {
        var from = IndexOf(fromId);
        if (from == IndexOf(intoId))
        {
            return SackResult.CANNOT_STACK;
        }

        var result = TopUp(_items[from].Instance, intoId, out var leftover);
        if (leftover is null)
        {
            _items.RemoveAt(from);
        }
        else
        {
            _items[from] = _items[from] with { Instance = leftover };
        }

        return result;
    }

    /// <summary>Adds loose units to a stack in the sack. The leftover is null when everything fits.</summary>
    public SackResult TopUp(ItemInstance loose, string intoId, out ItemInstance? leftover)
    {
        var def = RequireValid(loose);
        var index = IndexOf(intoId);
        var target = _items[index].Instance;
        leftover = loose;

        if (def.Stack is null || !IsSameKind(target, loose))
        {
            return SackResult.CANNOT_STACK;
        }

        var added = Math.Min(loose.StackUnits, def.Stack.MaxUnits - target.StackUnits);
        if (added == 0)
        {
            return SackResult.STACK_FULL;
        }

        _items[index] = _items[index] with { Instance = target with { StackUnits = target.StackUnits + added } };
        leftover = added == loose.StackUnits ? null : loose with { StackUnits = loose.StackUnits - added };
        return SackResult.OK;
    }

    /// <summary>Ends an item's curse and unlocks it. Paying the cost is the caller's job.</summary>
    /// <returns>False when the item is not cursed.</returns>
    public bool Cleanse(string instanceId)
    {
        var index = IndexOf(instanceId);
        var item = _items[index];
        if (!CurseRules.IsCursed(item.Def, item.Instance))
        {
            return false;
        }

        _items[index] = item with
        {
            Instance = item.Instance with
            {
                CurseState = new CurseState(false, []),
                Placement = item.Placement with { Locked = false },
            },
        };
        return true;
    }

    /// <summary>
    /// Only identical units combine, so merging can never raise the condition of worn ones. A wrapped stack still
    /// takes loose units.
    /// </summary>
    private static bool IsSameKind(ItemInstance target, ItemInstance loose) => target == loose with
    {
        InstanceId = target.InstanceId, StackUnits = target.StackUnits, Placement = target.Placement, Wrap = loose.Wrap ?? target.Wrap,
    };

    private static SackItem At(ItemDef def, ItemInstance item, SackArea area, GridPoint origin, int rotation)
    {
        var placement = new Placement(origin, rotation, IsGridLocked(def, item));
        if (!placement.HasValidRotation)
        {
            throw new ArgumentException($"Rotation {rotation} is not a quarter turn.", nameof(rotation));
        }

        return new SackItem(def, item with { Placement = placement }, area);
    }

    private SackResult CheckFit(SackItem item)
    {
        if (item.Placement.Rotation != 0 && !item.Def.Rotatable)
        {
            return SackResult.CANNOT_TURN;
        }

        if (item.Area == SackArea.SECRET_POCKET && !item.Def.Tags.Contains(ItemTag.SECRET_POCKET_OK))
        {
            return SackResult.NOT_FOR_POCKET;
        }

        if (item.Area == SackArea.POTION_SLOTS && item.Def is not { Category: ItemCategory.E, Footprint.Cells: 1 })
        {
            return SackResult.NOT_FOR_POTION_SLOTS;
        }

        var inHand = item.Area is SackArea.WEAPON_HAND or SackArea.SHIELD_HAND;
        if (inHand && HandFor(item.Def) != item.Area)
        {
            return SackResult.NOT_FOR_HAND;
        }

        var (origin, size) = Cells(item);
        var grid = GridOf(item.Area);
        if (origin.X < 0 || origin.Y < 0 || origin.X > grid.Width - size.Width || origin.Y > grid.Height - size.Height)
        {
            return SackResult.OUT_OF_BOUNDS;
        }

        return ItemsIn(item.Area).Any(other => other.Instance.InstanceId != item.Instance.InstanceId && (inHand || Overlaps(other)))
            ? SackResult.OVERLAP
            : SackResult.OK;

        bool Overlaps(SackItem other)
        {
            var (otherOrigin, otherSize) = Cells(other);
            return origin.X < otherOrigin.X + otherSize.Width && otherOrigin.X < origin.X + size.Width &&
                   origin.Y < otherOrigin.Y + otherSize.Height && otherOrigin.Y < origin.Y + size.Height;
        }
    }

    /// <summary>The hand that an item is made for, or null.</summary>
    internal static SackArea? HandFor(ItemDef def) => !def.Tags.Contains(ItemTag.HOBGOBLIN_COMBAT) ? null
        : def.Tags.Contains(ItemTag.SHIELD) ? SackArea.SHIELD_HAND : SackArea.WEAPON_HAND;

    /// <summary>True for items that share a side. Corners do not count.</summary>
    private static bool Touch(SackItem item, SackItem other)
    {
        var (a, aSize) = Cells(item);
        var (b, bSize) = Cells(other);
        var gapX = Math.Max(a.X, b.X) - Math.Min(a.X + aSize.Width, b.X + bSize.Width);
        var gapY = Math.Max(a.Y, b.Y) - Math.Min(a.Y + aSize.Height, b.Y + bSize.Height);
        return (gapX == 0 && gapY < 0) || (gapY == 0 && gapX < 0);
    }

    /// <summary>True for an item that shares a side with something soft, which has the PAD tag.</summary>
    public bool TouchesCloth(SackItem item) =>
        _items.Any(other => other.Area == item.Area && other.Def.Tags.Contains(ItemTag.PAD) && Touch(item, other));

    private bool IsPaddedMetal(SackItem item) => _perks is not null &&
        item.Def.Category is ItemCategory.A or ItemCategory.B or ItemCategory.C && item.Def.Clink > 0 && TouchesCloth(item);

    private bool TouchesEdge(SackItem item)
    {
        var (origin, size) = Cells(item);
        return origin.X == 0 || origin.Y == 0 ||
               origin.X + size.Width == MainGrid.Width || origin.Y + size.Height == MainGrid.Height;
    }

    private static (GridPoint Origin, GridFootprint Size) Cells(SackItem item)
    {
        var packed = PackedItem.From(item.Def, item.Instance);
        return (packed.Origin, packed.Footprint);
    }

    private static bool IsGridLocked(ItemDef def, ItemInstance item) =>
        CurseRules.Effect<GridLockCurseEffect>(def, item) is not null;

    private int IndexOf(string instanceId)
    {
        var index = _items.FindIndex(item => item.Instance.InstanceId == instanceId);
        return index >= 0
            ? index
            : throw new ArgumentException($"Instance '{instanceId}' is not in the sack.", nameof(instanceId));
    }

    private ItemDef RequireValid(ItemInstance item)
    {
        if (!_catalog.TryGetValue(item.DefId, out var def))
        {
            throw new ArgumentException($"Item {item.DefId} is not in the catalog.", nameof(item));
        }

        if (item.StackUnits < 1 || item.StackUnits > (def.Stack?.MaxUnits ?? 1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(item), item.StackUnits, $"Invalid stack size for item {def.Id}.");
        }

        return def;
    }
}
