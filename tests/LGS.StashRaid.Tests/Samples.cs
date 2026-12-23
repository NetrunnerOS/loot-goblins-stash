using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.StashRaid.Tests;

/// <summary>A game with full Heat, twenty swords worth 1,900 GP and some supplies on the shelves.</summary>
internal static class Samples
{
    public const double Tick = 0.1;
    public const string SunMace = "006"; // 95 GP
    public const string Kris = "065"; // cursed, 210 GP

    public static readonly string DataRoot = Path.Combine(Root(), "data");
    public static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));
    public static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);

    /// <param name="extra">Item ids that also lie on the shelves, as x0, x1 and so on. The swords are s0 to s19.</param>
    public static Campaign Due(int gold = 0, int level = 1, params string[] extra) => Built(0, gold, level, extra);

    /// <param name="burrowLevel">How many upgrades are built.</param>
    public static Campaign Built(int burrowLevel, int gold = 0, int level = 1, params string[] extra) => new(
        new CampaignState(
            gold,
            100,
            0,
            1000,
            [
                .. Enumerable.Range(0, 20).Select(i => new ItemInstance($"s{i}", SunMace)),
                .. extra.Select((id, i) => new ItemInstance($"x{i}", id)),
            ],
            null)
        {
            RaidLevel = level,
            BurrowLevel = burrowLevel,
            Unlocked = [.. Catalog.GoblinVariants.Keys],
        },
        Catalog,
        Balance);

    public static RaidPlay Raid(Campaign campaign, RaidSetup? setup = null, long seed = 1)
    {
        campaign.StartRaid(setup ?? new RaidSetup(GoblinVariantId.SNEAK), seed);
        return new RaidPlay(campaign, Catalog, Balance);
    }

    public static IReadOnlyList<BaitSpot> Swords(int count) => Burrow.LayOut(Enumerable.Range(0, count).Select(i => $"s{i}"));

    public static Hero Get(this RaidPlay raid, HeroClassId id) => raid.Raiders.Heroes.Single(hero => hero.Def.Id == id);

    /// <summary>Lets the goblin stand still until something is true.</summary>
    /// <returns>False when that took too long, or the raid ended first.</returns>
    public static bool WaitUntil(this RaidPlay raid, Func<bool> isTrue, double atMostSeconds = 300)
    {
        for (var i = 0; i < atMostSeconds / Tick && raid.Result is null; i++)
        {
            if (isTrue())
            {
                return true;
            }

            raid.Step(Tick, GoblinInput.Wait);
        }

        return isTrue();
    }

    public static RaidResult Finish(this RaidPlay raid)
    {
        raid.WaitUntil(() => raid.Result is not null, 900);
        return raid.Result ?? throw new InvalidOperationException("The raid never ended.");
    }

    /// <summary>Walks through a list of spots.</summary>
    public static void Walk(this RaidPlay raid, Stance stance, params WorldPoint[] spots)
    {
        foreach (var spot in spots)
        {
            for (var i = 0; i < 1200 && raid.Goblin.Position.DistanceTo(spot) > 0.3; i++)
            {
                raid.Step(Tick / 2, new GoblinInput(spot.X - raid.Goblin.Position.X, spot.Y - raid.Goblin.Position.Y, stance));
            }

            Assert.True(raid.Goblin.Position.DistanceTo(spot) <= 0.3, $"Stuck at {raid.Goblin.Position} on the way to {spot}.");
        }
    }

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
