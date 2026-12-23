using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;

namespace LGS.ProcGen;

/// <summary>
/// What a run settles once for its three floors: which floor gets which lair, and where Barnaby
/// waits. It depends only on the theme and the seed, so each floor can be built on its own.
/// </summary>
public sealed record RunPlan(IReadOnlyDictionary<int, RoomArchetypeId> Lairs, int BarnabyFloor)
{
    public static RunPlan For(CatalogBundle catalog, FloorDef theme, long seed)
    {
        var random = new RandomStream(seed, "run.lairs");
        var lairs = new Dictionary<int, RoomArchetypeId>();
        var open = new List<RoomArchetypeId>();
        foreach (var lair in theme.SpecialistLairs.Where(lair => lair != RoomArchetypeId.HIGH_SECURITY_VAULT))
        {
            var owner = OwnerOf(catalog, theme, lair);
            if (owner.Spawn.GuaranteedFloors?.Where(theme.Covers).ToArray() is [var floor, ..])
            {
                lairs.Add(floor, lair);
            }
            else
            {
                open.Add(lair);
            }
        }

        var free = Enumerable.Range(theme.FirstFloor, FloorDef.FloorsPerTheme).Except(lairs.Keys).ToArray();
        random.Shuffle(free);
        foreach (var (floor, lair) in free.Zip(open))
        {
            lairs.Add(floor, lair);
        }

        // Before the vault floor, so that he can still buy cursed loot from the way there.
        var barnaby = new RandomStream(seed, "run.barnaby").Next(theme.FirstFloor, theme.LastFloor - 1);
        return new RunPlan(lairs, barnaby);
    }

    public static DenizenDef OwnerOf(CatalogBundle catalog, FloorDef theme, RoomArchetypeId lair) =>
        catalog.Denizens.Values.Single(
            denizen => denizen.Habitats.Contains(theme.Id) && denizen.RoomArchetypes.Contains(lair));
}
