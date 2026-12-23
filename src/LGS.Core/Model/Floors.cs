namespace LGS.Core.Model;

public enum RoomShape { RECTANGLE, L_SHAPE, ROUND, COLLAPSED, PILLARS }

/// <summary>
/// One theme, which covers <see cref="FloorsPerTheme"/> floors in a row: theme 1 is Floors 1 to 3
/// and theme 4 is Floors 10 to 12. The loot budget and room counts apply to each of its floors.
/// <c>FavouredItems</c> are the ids that match the <c>LootBias</c> text.
/// </summary>
public sealed record FloorDef(
    FloorId Id,
    int Index,
    string Name,
    string Theme,
    int LootBudgetGP,
    int MinRooms,
    int MaxRooms,
    IReadOnlyList<int> HeroLevels,
    IReadOnlyDictionary<RoomShape, int> RoomShapes,
    IReadOnlyList<string> Hazards,
    IReadOnlyList<RoomArchetypeId> SpecialistLairs,
    IReadOnlyList<string> LootBias,
    IReadOnlyList<string> FavouredItems)
{
    public const int FloorsPerTheme = 3;
    public const int ThemeCount = 4;
    public const int FloorCount = ThemeCount * FloorsPerTheme;

    public int FirstFloor => ((Index - 1) * FloorsPerTheme) + 1;

    public int LastFloor => Index * FloorsPerTheme;

    public bool Covers(int floorNumber) => floorNumber >= FirstFloor && floorNumber <= LastFloor;

    /// <summary>Only a theme's last floor, which ends a run, has a vault.</summary>
    public bool HasVault(int floorNumber) => floorNumber == LastFloor;

    public int HeroLevelOn(int floorNumber) => Covers(floorNumber)
        ? HeroLevels[floorNumber - FirstFloor]
        : throw new ArgumentOutOfRangeException(nameof(floorNumber), floorNumber, $"{Id} does not cover this floor.");
}

public static class FloorDefValidator
{
    public static IReadOnlyList<string> Validate(FloorDef floor)
    {
        var errors = new List<string>();

        if (floor.Index is < 1 or > FloorDef.ThemeCount)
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

        // A main route needs an entrance, a fight, a camp and a last room.
        if (floor.MinRooms < 4 || floor.MaxRooms < floor.MinRooms)
        {
            errors.Add("minRooms must be at least 4, and maxRooms at least minRooms.");
        }

        if (floor.RoomShapes.Values.Any(weight => weight < 0) || floor.RoomShapes.Values.Sum() == 0)
        {
            errors.Add("roomShapes needs weights of 0 or more, with at least one above 0.");
        }

        if (floor.HeroLevels.Count != FloorDef.FloorsPerTheme || floor.HeroLevels.Any(level => level < 1))
        {
            errors.Add($"heroLevels needs {FloorDef.FloorsPerTheme} levels of 1 or more, one per floor.");
        }

        if (floor.Hazards.Count == 0 || floor.LootBias.Count == 0)
        {
            errors.Add("each floor needs at least one hazard and one loot bias.");
        }

        if (floor.FavouredItems.Count == 0 || floor.FavouredItems.Any(id => !ItemIdRules.IsValid(id)))
        {
            errors.Add("favouredItems needs at least one valid item id.");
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

        if (list.Count != FloorDef.ThemeCount)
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
