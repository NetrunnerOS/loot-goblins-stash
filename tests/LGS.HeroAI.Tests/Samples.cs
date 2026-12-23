using System.Text.Json.Nodes;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;

namespace LGS.HeroAI.Tests;

internal static class Samples
{
    public const double Tick = 0.1;

    public static readonly string DataRoot = Path.Combine(Root(), "data");
    public static readonly Tuning Balance = WithTuning();
    public static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    public static readonly DungeonGenerator Generator = new(Catalog, Balance);

    /// <summary>
    /// Two rooms, 10 x 6 tiles, joined by a corridor of 10 tiles. The route runs straight along
    /// y = 6 m, from x = 10 m to x = 50 m. A solid pillar stands in the first room.
    /// </summary>
    public static readonly Dungeon Straight = new(
        Seed: 0,
        FloorNumber: 1,
        FloorId.F1_SUNKEN_CISTERN,
        new GridFootprint(30, 6),
        [Room(0, 0, RoomArchetypeId.HERO_SPINE_HUB), Room(1, 20, RoomArchetypeId.HIGH_SECURITY_VAULT)],
        Branches: [],
        Dens: [],
        [new Passage(PassageKind.CORRIDOR, 0, 1, [.. Enumerable.Range(10, 10).Select(x => new GridPoint(x, 2))])],
        Tunnels: [],
        HiddenPassage: null);

    public static HeroSquad Squad(Dungeon? dungeon = null, int level = 1, Tuning? tuning = null) =>
        new(dungeon ?? Straight, Catalog.Heroes, level, tuning ?? Balance);

    public static Tuning WithTuning(params (string Key, double Value)[] changes)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(DataRoot, "tuning", "balance.json")))!;
        foreach (var (key, value) in changes)
        {
            json["constants"]![key]!["value"] = value;
        }

        return TuningLoader.Load(json.ToJsonString());
    }

    public static Dungeon Generate(int floor, long seed) => Generator.Generate(Catalog.ThemeOf(floor)!, floor, seed);

    public static Hero Get(this HeroSquad squad, HeroClassId id) => squad.Heroes.Single(hero => hero.Def.Id == id);

    public static HeroState State(this HeroSquad squad, HeroClassId id) => squad.StateOf(squad.Get(id));

    public static void Run(this HeroSquad squad, double seconds, GoblinPresence? goblin = null)
    {
        for (var i = 0; i < Math.Round(seconds / Tick); i++)
        {
            squad.Step(Tick, goblin);
        }
    }

    /// <summary>Puts a standing, silent Sneak somewhere.</summary>
    public static GoblinPresence Standing(double x, double y, bool playingDead = false) => new(
        new WorldPoint(x, y),
        DetectionRules.Visibility(Catalog.GoblinVariants[GoblinVariantId.SNEAK], Posture.STAND),
        NoiseRadiusM: 0,
        playingDead);

    private static DungeonRoom Room(int index, int x, RoomArchetypeId archetype) =>
        new(index, new GridPoint(x, 0), new GridFootprint(10, 6), 100)
        {
            Shape = RoomShape.PILLARS,
            Archetype = archetype,
            Floor = (from tileX in Enumerable.Range(x, 10)
                     from tileY in Enumerable.Range(0, 6)
                     where (tileX, tileY) != (7, 1)
                     select new GridPoint(tileX, tileY)).ToHashSet(),
        };

    private static string Root()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(current.FullName, "LootGoblinsStash.sln")))
        {
            current = current.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return current.FullName;
    }
}
