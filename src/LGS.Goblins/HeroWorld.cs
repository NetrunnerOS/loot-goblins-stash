using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>What the heroes find on the run's floor. The goblin sees the same loot, through the same <see cref="Run"/>.</summary>
internal sealed class HeroWorld : IHeroWorld
{
    private readonly Run _run;
    private readonly RunFloor _floor;
    private readonly CatalogBundle _catalog;
    private readonly ValuationRules _valuation;
    private readonly SortedSet<int> _beaten;

    public HeroWorld(Run run, RunFloor floor, CatalogBundle catalog, Tuning tuning)
    {
        _run = run;
        _floor = floor;
        _catalog = catalog;
        _valuation = new ValuationRules(tuning);
        _beaten = [.. run.FloorNow?.BeatenRooms ?? []];
    }

    public IReadOnlyCollection<int> BeatenRooms => _beaten;

    /// <summary>Goes up with every change, to know when to save.</summary>
    public int Changes { get; private set; }

    /// <summary>Lair owners and Barnaby keep out of the squad's way. Only ordinary groups and oozes fight.</summary>
    public WorldPoint? MonstersIn(int room)
    {
        var monsters = _beaten.Contains(room) ? null : _floor.Population.Denizens.FirstOrDefault(denizen =>
            denizen.RoomIndex == room && _catalog.Denizens[denizen.Id].Role is DenizenRole.CORE_FACTION or DenizenRole.ANOMALY);
        return monsters is null ? null : WorldPoint.MiddleOf(monsters.Tile);
    }

    public void Beat(int room)
    {
        _beaten.Add(room);
        Changes++;
    }

    public HeroLoot? BestLootIn(int room) => _floor.Contents.Loot
        .Where(loot => loot.RoomIndex == room && !_run.Taken.Contains(loot.Item.InstanceId))
        .Select(loot => new HeroLoot(loot.Item, loot.Tile))
        .Concat(_run.Dropped
            .Where(dropped => _floor.Dungeon.Rooms[room].Contains(dropped.Tile))
            .Select(dropped => new HeroLoot(dropped.Item, dropped.Tile)))
        .MaxBy(loot => _valuation.GrossGP(new LootItem(_catalog.Items[loot.Item.DefId], loot.Item)));

    public void Take(ItemInstance item)
    {
        _run.HeroTakes(item);
        Changes++;
    }

    public void Drop(ItemInstance item, GridPoint tile)
    {
        _run.HeroDrops(item, tile);
        Changes++;
    }
}
