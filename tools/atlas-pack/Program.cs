using LGS.Art;

if (args is not ([] or ["--check"]))
{
    Console.Error.WriteLine("Usage: atlas-pack [--check]");
    return 2;
}

try
{
    var project = ArtProject.OpenCurrent();
    if (args is ["--check"])
    {
        var stale = project.StaleFiles();
        Console.WriteLine(stale.Count == 0
            ? "The atlases and manifest are up to date."
            : $"Out of date, run atlas-pack:\n  {string.Join("\n  ", stale)}");
        return stale.Count == 0 ? 0 : 1;
    }

    var entries = project.WriteBuild().Manifest.Entries.Values;
    var placeholders = entries.Count(entry => entry.Placeholder);
    Console.WriteLine($"Packed {entries.Count() - placeholders} finished pictures and {placeholders} placeholders.");
    return 0;
}
catch (ArtException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
