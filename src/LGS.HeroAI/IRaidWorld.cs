using LGS.Core.Model;

namespace LGS.HeroAI;

/// <summary>What raiders find in a goblin's burrow.</summary>
public interface IRaidWorld : IHeroWorld
{
    /// <summary>Bait lying in the False Vault, the most valuable first.</summary>
    IReadOnlyList<HeroLoot> Bait { get; }

    /// <summary>True when this is all the squad came for.</summary>
    bool IsEnough(IEnumerable<ItemInstance> carried);
}
