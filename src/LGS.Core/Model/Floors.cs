namespace LGS.Core.Model;

public sealed record FloorDef(
    FloorId Id,
    int Index,
    string Name,
    string Theme,
    int LootBudgetGP,
    IReadOnlyList<string> Hazards,
    IReadOnlyList<RoomArchetypeId> SpecialistLairs,
    IReadOnlyList<string> LootBias);

public static class FloorDefValidator
{
    public static IReadOnlyList<string> Validate(FloorDef floor)
    {
        var errors = new List<string>();

        if (floor.Index is < 1 or > 4)
        {
            errors.Add("floor index must be in [1, 4].");
        }
        else if (!floor.Id.ToString().StartsWith($"F{floor.Index}_", StringComparison.Ordinal))
        {
            errors.Add($"floor id {floor.Id} does not match index {floor.Index}.");
        }

        if (string.IsNullOrWhiteSpace(floor.Name) || string.IsNullOrWhiteSpace(floor.Theme))
        {
            errors.Add("floor name and theme are required.");
        }

        if (floor.LootBudgetGP <= 0)
        {
            errors.Add("lootBudgetGP must be positive.");
        }

        if (floor.Hazards.Count == 0 || floor.LootBias.Count == 0)
        {
            errors.Add("each floor needs at least one hazard and one loot bias.");
        }

        if (floor.SpecialistLairs.Count == 0)
        {
            errors.Add("each floor needs at least one specialist lair.");
        }

        return errors;
    }

    public static IReadOnlyList<string> ValidateSet(IEnumerable<FloorDef> floors)
    {
        var list = floors.ToList();
        var errors = new List<string>();

        if (list.Count != 4)
        {
            errors.Add("exactly four floors are required.");
        }

        if (list.Select(f => f.Id).Distinct().Count() != list.Count)
        {
            errors.Add("floor ids must be unique.");
        }

        if (!list.Select(f => f.Index).OrderBy(i => i).SequenceEqual([1, 2, 3, 4]))
        {
            errors.Add("floor indices must be exactly 1, 2, 3, 4.");
        }

        foreach (var floor in list)
        {
            errors.AddRange(Validate(floor).Select(error => $"{floor.Id}: {error}"));
        }

        return errors;
    }
}
