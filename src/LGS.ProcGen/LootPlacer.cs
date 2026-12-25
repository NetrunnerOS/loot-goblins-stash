using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.ProcGen;

/// <summary>
/// PROPOSED stages 4 and 5 of dungeon generation: the mess left by earlier fights, then the loot.
/// Each room has its own kind of loot, about half of all loot suits the floor's theme, and no room
/// goes over its budget.
/// </summary>
public sealed class LootPlacer
{
    private const string CoinPouchId = "041";
    private const string DogTagsId = "043";

    // For loose coins, on top of a room's items.
    private const int SpareTiles = 3;

    private readonly Tuning _tuning;
    private readonly ValuationRules _valuation;
    private readonly ItemDef[] _items;
    private readonly ItemDef _coins;
    private readonly int _maxItems;
    private readonly int _haulItems;
    private readonly int _maxCopies;

    public LootPlacer(CatalogBundle catalog, Tuning tuning)
    {
        _tuning = tuning;
        _valuation = new ValuationRules(tuning);
        _coins = catalog.Items[CoinPouchId];

        // Coins fill what is left of a room's budget, so they are not picked like other items.
        _items = [.. catalog.Items.Values
            .Where(item => item.Id != CoinPouchId)
            .OrderBy(item => item.Id, StringComparer.Ordinal)];
        _maxItems = (int)tuning.Value("loot.maxItemsPerRoom");
        _haulItems = (int)tuning.Value("mood.haulDay.campItems");
        _maxCopies = (int)tuning.Value("loot.maxCopiesPerRun");
    }

    /// <param name="timesSeen">
    /// How often each item has turned up in this run so far. Updated with this floor's loot.
    /// </param>
    /// <param name="population">Already placed, so loot and mess keep off their tiles.</param>
    /// <param name="chests">How many treasures to put in a side room, on top of the floor's budget.</param>
    public DungeonContents Fill(
        Dungeon dungeon, FloorDef theme, DungeonPopulation population, IDictionary<string, int> timesSeen, int chests = 0)
    {
        var random = new RandomStream(dungeon.Seed, $"floor{dungeon.FloorNumber}.items");
        var messRandom = new RandomStream(dungeon.Seed, $"floor{dungeon.FloorNumber}.mess");
        var contents = new Builder(dungeon);
        foreach (var room in dungeon.AllRooms)
        {
            var spots = new RoomSpots(room, dungeon);
            foreach (var taken in population.Tiles.Where(tile => room.Contains(tile)))
            {
                spots.Remove(taken);
            }

            if (room.Archetype == RoomArchetypeId.SKIRMISH)
            {
                PlaceMess(contents, room, spots, dungeon.FloorNumber, messRandom);
            }

            var hauled = dungeon.Mood == MoodId.HAUL_DAY && room.Archetype == RoomArchetypeId.CAMP_ALCOVE;
            FillRoom(contents, room, spots, theme, timesSeen, random, hauled);
        }

        if (dungeon.HiddenPassage?.SecretRoom is { } secret)
        {
            FillSecretRoom(contents, secret, new RoomSpots(secret.Room, dungeon), theme, random);
        }

        var first = contents.Loot.Count;
        PlaceChests(contents, dungeon, population, chests);
        return new DungeonContents(contents.Loot, contents.Mess)
        {
            Chests = [.. contents.Loot.Skip(first).Select(loot => loot.Item.InstanceId)],
            Cogs = PlaceCogs(contents, dungeon, population),
        };
    }

    /// <summary>
    /// All in one side room, where heroes don't look for loot, and not in a lair. Comes last and has its own random
    /// stream, so that it changes no other loot on the floor.
    /// </summary>
    private static void PlaceChests(Builder contents, Dungeon dungeon, DungeonPopulation population, int count)
    {
        var random = new RandomStream(dungeon.Seed, $"floor{dungeon.FloorNumber}.chests");
        string[] treasures = [.. TreasureIds.ForChests];
        random.Shuffle(treasures);
        DungeonRoom[] rooms =
            [.. dungeon.Branches.Where(room => room.Archetype is RoomArchetypeId.SKIRMISH or RoomArchetypeId.STOREROOM)];
        random.Shuffle(rooms);
        var spots = rooms.Select(room => (Room: room, Spots: FreeSpots(room, dungeon, contents, population)))
            .MaxBy(entry => Math.Min(count, entry.Spots.Count));
        foreach (var treasure in treasures.Take(count))
        {
            if (spots.Spots?.Take(random) is { } tile)
            {
                contents.Add(new ItemInstance("", treasure, ConditionTier.INTACT), spots.Room, tile, bonus: true);
            }
        }
    }

    /// <summary>What is left of a room once everything else on the floor is in its place.</summary>
    private static RoomSpots FreeSpots(DungeonRoom room, Dungeon dungeon, Builder contents, DungeonPopulation population)
    {
        var spots = new RoomSpots(room, dungeon);
        foreach (var tile in population.Tiles.Concat(contents.Loot.Select(loot => loot.Tile))
            .Concat(contents.Mess.Select(mess => mess.Tile)).Where(tile => room.Contains(tile)))
        {
            spots.Remove(tile);
        }

        return spots;
    }

    /// <summary>Has its own random stream, so that it changes nothing else on the floor.</summary>
    private CogPile? PlaceCogs(Builder contents, Dungeon dungeon, DungeonPopulation population)
    {
        var random = new RandomStream(dungeon.Seed, $"floor{dungeon.FloorNumber}.cogs");
        var chance = _tuning.Value(dungeon.Theme == FloorId.F2_CLOCKWORK_RELIQUARY ? "cogs.loose.clockworkChance" : "cogs.loose.chance");
        if (random.NextDouble() >= chance)
        {
            return null;
        }

        var cogs = random.Next((int)_tuning.Value("cogs.loose.min"), (int)_tuning.Value("cogs.loose.max"));
        DungeonRoom[] rooms = [.. dungeon.AllRooms];
        random.Shuffle(rooms);
        foreach (var room in rooms)
        {
            if (FreeSpots(room, dungeon, contents, population).Take(random) is { } spot)
            {
                return new CogPile($"floor{dungeon.FloorNumber}.cogs", cogs, spot);
            }
        }

        return null;
    }

    private void PlaceMess(Builder contents, DungeonRoom room, RoomSpots spots, int floorNumber, RandomStream random)
    {
        var count = (int)_tuning.Value("aftermath.messBase") + ((floorNumber - 1) / FloorDef.FloorsPerTheme) +
            random.Next(0, (int)_tuning.Value("aftermath.messExtraMax"));
        for (var i = 0; i < count; i++)
        {
            // Small rooms get less mess, to leave tiles for all of their loot.
            if (i > 0 && spots.Count <= _maxItems + SpareTiles)
            {
                break;
            }

            // There is always a body, so a fight room can be told apart from the others.
            var kind = i == 0 ? FightMessKind.BODY : (FightMessKind)random.Next(0, 2);
            if (spots.Take(random) is { } tile)
            {
                contents.Mess.Add(new FightMess(kind, room.Index, tile));
            }
        }

        foreach (var mess in contents.Mess.Where(mess => mess.RoomIndex == room.Index))
        {
            spots.PreferBeside(mess.Tile);
        }
    }

    private void FillRoom(
        Builder contents,
        DungeonRoom room,
        RoomSpots spots,
        FloorDef theme,
        IDictionary<string, int> timesSeen,
        RandomStream random,
        bool hauled)
    {
        double left = room.LootBudgetGP;
        for (var i = 0; i < (hauled ? _haulItems : _maxItems); i++)
        {
            if (Pick(room, theme, left, timesSeen, random, hauled) is not { } item || spots.Take(random) is not { } tile)
            {
                break;
            }

            contents.Add(item, room, tile);
            left -= GrossGP(item);
            timesSeen[item.DefId] = Seen(timesSeen, item.DefId) + 1;
        }

        // Loose change makes up the rest.
        while (left >= _tuning.Value("loot.minCoins") && spots.Take(random) is { } tile)
        {
            var coins = Math.Min((int)left, _coins.Stack!.MaxUnits);
            contents.Add(Coins(coins), room, tile);
            left -= coins;
        }
    }

    private ItemInstance? Pick(
        DungeonRoom room,
        FloorDef theme,
        double budget,
        IDictionary<string, int> timesSeen,
        RandomStream random,
        bool anyKind)
    {
        var condition = RollCondition(room, random);
        var affordable = _items
            .Where(def => (anyKind || Suits(room, def)) && Seen(timesSeen, def.Id) < _maxCopies)
            .Select(def => (Def: def, Item: new ItemInstance("", def.Id, HasCondition(def) ? condition : ConditionTier.INTACT)))
            .Where(entry => GrossGP(entry.Item, entry.Def) <= budget)
            .ToArray();
        var themed = affordable.Where(entry => theme.FavouredItems.Contains(entry.Def.Id)).ToArray();
        var plain = affordable.Except(themed).ToArray();
        var wantsThemed = random.NextDouble() < _tuning.Value("loot.themeChance");
        var pool = (wantsThemed && themed.Length > 0) || plain.Length == 0 ? themed : plain;
        if (pool.Length == 0)
        {
            return null;
        }

        // Dearer items are likelier, above all in vaults and storerooms, so a budget is not spent on scraps.
        var pull = _tuning.Value(
            room.Archetype is RoomArchetypeId.HIGH_SECURITY_VAULT or RoomArchetypeId.STOREROOM
                ? "loot.valuePull.vault"
                : "loot.valuePull.other");
        var repeat = _tuning.Value("loot.repeatWeight");
        var weights = pool
            .Select(entry => Math.Pow(GrossGP(entry.Item, entry.Def), pull) *
                Math.Pow(repeat, Seen(timesSeen, entry.Def.Id)))
            .ToArray();
        return pool[Weighted(weights, random)].Item;
    }

    private static int Seen(IDictionary<string, int> timesSeen, string itemId) =>
        timesSeen.TryGetValue(itemId, out var seen) ? seen : 0;

    private static bool Suits(DungeonRoom room, ItemDef item) => room.Archetype switch
    {
        // Weapons and armour, and the dog tags of whoever wore them.
        RoomArchetypeId.SKIRMISH => item.Category is ItemCategory.A or ItemCategory.B || item.Id == DogTagsId,

        // Potions and supplies.
        RoomArchetypeId.CAMP_ALCOVE => item.Category is ItemCategory.E or ItemCategory.F,

        // No supplies: the vault is for things worth guarding.
        RoomArchetypeId.HIGH_SECURITY_VAULT => item.Category is not (ItemCategory.E or ItemCategory.F),
        RoomArchetypeId.STOREROOM => item.Category is not ItemCategory.A,
        null => item.Category is (ItemCategory.C or ItemCategory.D) && item.Footprint.Cells <= 2,
        _ => true,
    };

    private ConditionTier RollCondition(DungeonRoom room, RandomStream random)
    {
        var name = room.Archetype switch
        {
            RoomArchetypeId.SKIRMISH => "fight",
            RoomArchetypeId.HIGH_SECURITY_VAULT => "vault",
            _ => "other",
        };
        double[] weights =
        [
            _tuning.Value($"loot.condition.{name}.shattered"),
            _tuning.Value($"loot.condition.{name}.battleWorn"),
            _tuning.Value($"loot.condition.{name}.intact"),
            _tuning.Value($"loot.condition.{name}.masterwork"),
        ];
        return (ConditionTier)Weighted(weights, random);
    }

    // Potions, supplies and stacks do not wear out.
    private static bool HasCondition(ItemDef item) =>
        item.Stack is null && item.Category is not (ItemCategory.E or ItemCategory.F);

    private void FillSecretRoom(
        Builder contents, SecretRoom secret, RoomSpots spots, FloorDef theme, RandomStream random)
    {
        switch (secret.Boon)
        {
            case SecretBoon.GOLD_HOARD:
                var gold = (int)Math.Round(theme.LootBudgetGP * _tuning.Value("loot.secret.hoardShare"));
                while (gold > 0 && spots.Take(random) is { } tile)
                {
                    var coins = Math.Min(gold, _coins.Stack!.MaxUnits);
                    contents.Add(Coins(coins), secret.Room, tile, bonus: true);
                    gold -= coins;
                }

                break;
            case SecretBoon.RARE_ITEM:
                Add(ConditionTier.INTACT, item => item.Tier == ItemTier.T4);
                break;
            case SecretBoon.FALLEN_LEGEND:
                contents.Mess.Add(new FightMess(FightMessKind.BODY, secret.Room.Index, secret.Room.Center));
                spots.Remove(secret.Room.Center);
                spots.PreferBeside(secret.Room.Center);
                Add(ConditionTier.MASTERWORK, item => item.Category == ItemCategory.A && item.Tier is (ItemTier.T3 or ItemTier.T4));
                Add(ConditionTier.BATTLE_WORN, item => item.Category == ItemCategory.B && item.Tier == ItemTier.T3);
                Add(ConditionTier.INTACT, item => item.Id == DogTagsId);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(secret), secret.Boon, null);
        }

        void Add(ConditionTier condition, Func<ItemDef, bool> suits)
        {
            var pool = _items.Where(suits).ToArray();
            var item = new ItemInstance("", pool[random.Next(0, pool.Length - 1)].Id, condition);
            contents.Add(item, secret.Room, spots.Take(random)!.Value, bonus: true);
        }
    }

    private static ItemInstance Coins(int units) => new("", CoinPouchId) { StackUnits = units };

    private double GrossGP(ItemInstance item) => GrossGP(item, _items.First(def => def.Id == item.DefId));

    private double GrossGP(ItemInstance item, ItemDef def) => _valuation.GrossGP(new LootItem(def, item));

    private static int Weighted(double[] weights, RandomStream random)
    {
        var roll = random.NextDouble() * weights.Sum();
        for (var i = 0; i < weights.Length; i++)
        {
            roll -= weights[i];
            if (roll < 0)
            {
                return i;
            }
        }

        return Array.FindLastIndex(weights, weight => weight > 0);
    }

    private sealed class Builder(Dungeon dungeon)
    {
        // Two copies of an item need different ids once they are in the same sack.
        private readonly string _prefix = $"{dungeon.Seed}-{dungeon.FloorNumber}";

        public List<PlacedLoot> Loot { get; } = [];

        public List<FightMess> Mess { get; } = [];

        public void Add(ItemInstance item, DungeonRoom room, GridPoint tile, bool bonus = false) =>
            Loot.Add(new PlacedLoot(item with { InstanceId = $"{_prefix}-{Loot.Count + 1}" }, room.Index, tile, bonus));
    }
}
