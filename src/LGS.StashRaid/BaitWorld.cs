using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;

namespace LGS.StashRaid;

/// <summary>The bait, as raiders find it. The goblin sees the same pieces, through the same <see cref="Run"/>.</summary>
internal sealed class BaitWorld(Raid raid, CatalogBundle catalog, Tuning tuning) : IRaidWorld
{
    private readonly ValuationRules _valuation = new(tuning);

    public IReadOnlyList<HeroLoot> Bait =>
    [
        .. raid.Defender.Dropped
            .Where(piece => Burrow.IsIn(RaiderSquad.FalseVault, WorldPoint.MiddleOf(piece.Tile)))
            .Select(piece => new HeroLoot(piece.Item, piece.Tile))
            .OrderByDescending(piece => ValueOf(piece.Item))
            .ThenBy(piece => piece.Item.InstanceId, StringComparer.Ordinal),
    ];

    public bool IsEnough(IEnumerable<ItemInstance> carried) => carried.Sum(ValueOf) >= raid.WantsGP;

    public void Take(ItemInstance item) => raid.Defender.HeroTakes(item);

    public void Drop(ItemInstance item, GridPoint tile) => raid.Defender.HeroDrops(item, tile);

    public WorldPoint? MonstersIn(int room) => null;

    public void Beat(int room)
    {
    }

    public bool IsHeld(WorldPoint hero) => false;

    public HeroLoot? BestLootIn(int room) => null;

    private double ValueOf(ItemInstance item) => _valuation.GrossGP(new LootItem(catalog.Items[item.DefId], item));
}
