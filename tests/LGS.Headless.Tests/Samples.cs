using LGS.Core.Data;

namespace LGS.Headless.Tests;

internal static class Samples
{
    public static readonly string Root = FindRoot();
    public static readonly string DataRoot = Path.Combine(Root, "data");
    public static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    public static readonly Tuning Balance = TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    /// <summary>Plays a run to its end.</summary>
    public static HeadlessRun Play(RunSetup setup, double maxLoad = 1, double staySeconds = 0)
    {
        var run = new HeadlessRun(Catalog, Balance, setup);
        new AutoPlayer(run, Catalog, Balance, maxLoad, staySeconds).PlayToEnd();
        return run;
    }

    private static string FindRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(current.FullName, "LootGoblinsStash.sln")))
        {
            current = current.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return current.FullName;
    }
}
