using System.Globalization;
using System.Text.RegularExpressions;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Cli;

/// <summary>Packs a sack from the command line and prints it.</summary>
public static partial class SackCommand
{
    private const string Usage = """
        Usage: <goblin> [item ...]
          goblin  SNEAK, HOARDER, ALCHEMIST, PRY_RAT or HOBGOBLIN
          item    [pocket:]<id>[x<units>]@<column>,<row>[r<0|90|180|270>]
        Example: SNEAK 001@0,0 041x150@1,0 071@2,0r90 pocket:046@0,0
        """;

    /// <returns>0 when everything fits, 1 when an item was refused, 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        var catalog = CatalogLoader.LoadFromDirectory(dataRoot);
        var goblin = args.Length == 0
            ? null
            : catalog.GoblinVariants.Values.FirstOrDefault(variant =>
                variant.Id.ToString().Equals(args[0], StringComparison.OrdinalIgnoreCase));
        if (goblin is null)
        {
            output.WriteLine(Usage);
            return 2;
        }

        var sack = new Sack(goblin, catalog.Items);
        var refused = false;
        for (var i = 1; i < args.Length; i++)
        {
            try
            {
                var result = Place(sack, $"item{i}", args[i]);
                if (result != SackResult.OK)
                {
                    output.WriteLine($"{args[i]}: {result}");
                    refused = true;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
            {
                output.WriteLine($"{args[i]}: {ex.Message}");
                output.WriteLine(Usage);
                return 2;
            }
        }

        var load = new LoadRules(TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json")))
            .Evaluate(sack.CarriedKg, goblin.SafeLoadKg);

        SackPrinter.Print(sack, goblin.DisplayName, output);
        output.WriteLine();
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Carrying {sack.CarriedKg:0.##} kg of {goblin.SafeLoadKg:0.##} kg safe load, {load.Tier}"));
        return refused ? 1 : 0;
    }

    private static SackResult Place(Sack sack, string instanceId, string text)
    {
        var (item, area, origin, rotation) = ParseItem(instanceId, text);
        return sack.Place(item, area, origin, rotation);
    }

    internal static (ItemInstance Item, SackArea Area, GridPoint Origin, int Rotation) ParseItem(string instanceId, string text)
    {
        var match = ItemPattern().Match(text);
        if (!match.Success)
        {
            throw new FormatException("Not a valid item.");
        }

        var item = new ItemInstance(instanceId, match.Groups["id"].Value) { StackUnits = Number("units", 1) };
        var area = match.Groups["pocket"].Success ? SackArea.SECRET_POCKET : SackArea.MAIN;
        return (item, area, new GridPoint(Number("x", 0), Number("y", 0)), Number("turn", 0));

        int Number(string group, int fallback) => match.Groups[group].Success
            ? int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture)
            : fallback;
    }

    [GeneratedRegex(@"^(?<pocket>pocket:)?(?<id>[0-9]{3})(x(?<units>[0-9]+))?@(?<x>[0-9]+),(?<y>[0-9]+)(r(?<turn>[0-9]+))?$")]
    private static partial Regex ItemPattern();
}
