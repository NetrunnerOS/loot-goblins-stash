using LGS.Art;

const string Usage = "Usage: art-validate [--profile DEV|SWAP_FINAL] [--batch <name>] [--fix [--overwrite]]";

var gate = ArtGate.Dev;
string? batch = null;
bool fix = false, overwrite = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--profile" when i + 1 < args.Length && args[i + 1] is "DEV" or "SWAP_FINAL":
            gate = args[++i] == "DEV" ? ArtGate.Dev : ArtGate.SwapFinal;
            break;
        case "--batch" when i + 1 < args.Length:
            batch = args[++i];
            break;
        case "--fix":
            fix = true;
            break;
        case "--overwrite":
            overwrite = true;
            break;
        default:
            Console.Error.WriteLine(Usage);
            return 2;
    }
}

if ((fix && (batch is null || gate == ArtGate.SwapFinal)) || (overwrite && !fix))
{
    Console.Error.WriteLine($"{Usage}\n--fix needs a --batch and only works with DEV. --overwrite needs --fix.");
    return 2;
}

try
{
    var project = ArtProject.OpenCurrent();
    if (fix)
    {
        Console.WriteLine($"Wrote {project.FixBatch(batch!, overwrite).Count} pictures to {batch}.");
    }

    var problems = project.Validate(gate, batch);
    foreach (var problem in problems)
    {
        Console.WriteLine($"{(problem.IsError ? "ERROR  " : "warning")} {problem.File}\n        {problem.Rule}: {problem.Message}");
    }

    var errors = problems.Count(problem => problem.IsError);
    Console.WriteLine(
        $"Checked {project.CountPictures(batch)} pictures: {errors} errors, {problems.Count - errors} warnings.");
    return errors > 0 ? 1 : 0;
}
catch (ArtException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
