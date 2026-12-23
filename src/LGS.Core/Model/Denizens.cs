namespace LGS.Core.Model;

public enum FloorId { F1_SUNKEN_CISTERN, F2_CLOCKWORK_RELIQUARY, F3_ASHFALL_OSSUARY, F4_SOVEREIGNS_VAULT }

public enum RoomArchetypeId
{
    HERO_SPINE_HUB, SKIRMISH, HIGH_SECURITY_VAULT, CAMP_ALCOVE, SILK_VAULT_CAVERN,
    HEX_WEAVER_SHRINE, MURK_CANAL, SUMP_SLUICE_BASIN, GRAND_HALL, CARRION_RAFTERS, EXTRACTION,
    STOREROOM,
}

public enum DenizenId
{
    ORC_BRUISER, SKELETON_CREW, TRAPSMITH, BARNABY, CRUCIBLE_OOZE, HEX_WEAVER,
    SKITTER_QUEEN_VESPERA, CLOCKWORK_TAX_CUSTODIAN, CARRION_ROOKS, SUMP_WARDEN_MURK,
}

public enum DenizenRole
{
    CORE_FACTION, NPC_BROKER, SPECIALIST_MONSTER, ANOMALY, AUTOMATON, RIVAL_SCAVENGER,
}

public enum DenizenRelation { HOSTILE, NEUTRAL, FRIENDLY }

public enum BribeCurrency { HP_TITHE, DOG_TAGS, LEECHES }

public sealed record DenizenSenses(bool Sight, bool Hearing)
{
    public bool WebTremor { get; init; }
    public bool WaterSplash { get; init; }
    public bool Scent { get; init; }
    public int? MetallicClinkMin { get; init; }
}

public sealed record DenizenBribe(IReadOnlyList<string> Accepts)
{
    public BribeCurrency? AltCurrency { get; init; }
    public int? GuardSeconds { get; init; }
    public int? GuardSecondsBoosted { get; init; }
}

public sealed record DenizenSpawn(double BaseChance)
{
    /// <summary>Floor numbers, 1 to 12. The other floors of the theme use the base chance.</summary>
    public IReadOnlyList<int>? GuaranteedFloors { get; init; }
}

public sealed record DenizenDef(
    DenizenId Id,
    string DisplayName,
    DenizenRole Role,
    IReadOnlyList<FloorId> Habitats,
    IReadOnlyList<RoomArchetypeId> RoomArchetypes,
    DenizenSenses Senses,
    IReadOnlyList<string> AggroTriggers,
    DenizenBribe Bribe,
    string SignatureExploit,
    DenizenSpawn Spawn)
{
    public Dictionary<string, DenizenRelation> Relations { get; init; } = new();
}

public static class DenizenDefValidator
{
    private static readonly HashSet<string> KnownRelationKeys =
        Enum.GetNames<DenizenId>().Append("HERO_PARTY").Append("GOBLIN_PLAYER")
            .ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<string> Validate(DenizenDef denizen)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(denizen.DisplayName))
        {
            errors.Add("displayName is required.");
        }

        if (denizen.Habitats.Count == 0)
        {
            errors.Add("at least one habitat is required.");
        }

        if (denizen.Spawn.BaseChance is < 0 or > 1)
        {
            errors.Add("spawn.baseChance must be in [0, 1].");
        }

        foreach (var floor in denizen.Spawn.GuaranteedFloors ?? [])
        {
            if (!denizen.Habitats.Any(theme => (int)theme == (floor - 1) / FloorDef.FloorsPerTheme))
            {
                errors.Add($"guaranteed floor {floor} must be in one of its habitats.");
            }
        }

        foreach (var itemId in denizen.Bribe.Accepts)
        {
            if (!ItemIdRules.IsValid(itemId))
            {
                errors.Add($"bribe item '{itemId}' is not a valid item id.");
            }
        }

        foreach (var key in denizen.Relations.Keys)
        {
            if (!KnownRelationKeys.Contains(key))
            {
                errors.Add($"unknown relation key '{key}'.");
            }
        }

        return errors;
    }
}
