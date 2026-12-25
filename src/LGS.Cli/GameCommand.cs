using System.Globalization;
using LGS.Core.Data;
using LGS.Core.Determinism;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Save;

namespace LGS.Cli;

/// <summary>Plays a saved game by typed steps, to try runs and the stash before there is a real game.</summary>
public static class GameCommand
{
    private const string Usage = """
        Usage: game <save file> [step ...]
          start:<goblin>:<theme 1-4>[:<stash id>@<column>,<row> ...]
          take:<item>   trick:<name>   way:<squad>   down   home   caught   spotted   hurt:<hp>   sell
          A taken item is written as for the sack: [pocket:]<id>[x<units>]@<column>,<row>[r<turn>]
        Example: game my.save start:SNEAK:1 take:046@0,0 down take:041x100@1,0 home sell
        """;

    /// <returns>0 when every step worked, 1 when the rules refused one, 2 for bad input.</returns>
    public static int Run(string[] args, string dataRoot, TextWriter output)
    {
        if (args.Length == 0)
        {
            output.WriteLine(Usage);
            return 2;
        }

        var tuning = TuningLoader.LoadFromFile(Path.Combine(dataRoot, "tuning", "balance.json"));
        try
        {
            var campaign = new SaveFile(args[0], CatalogLoader.LoadFromDirectory(dataRoot), tuning).Open();
            foreach (var step in args[1..])
            {
                output.WriteLine($"> {step}");
                Step(campaign, step, output);
            }

            Print(campaign, output);
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or SaveException)
        {
            output.WriteLine(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or KeyNotFoundException)
        {
            output.WriteLine(ex.Message);
            output.WriteLine(Usage);
            return 2;
        }
    }

    private static void Step(Campaign campaign, string step, TextWriter output)
    {
        var tax = new TaxStatus();
        var (verb, rest) = step.Split(':', 2) is [var first, var second] ? (first, second) : (step, "");
        switch (verb, rest)
        {
            case ("start", _) when rest.Split(':') is [var goblin, var theme, .. var pack]:
                campaign.StartRun(
                    Enum.Parse<GoblinVariantId>(goblin, ignoreCase: true), Number(theme), RandomStream.FreshSeed(), [.. pack.Select(Pack)]);
                break;
            case ("take", _):
                var run = Run();
                var (item, area, origin, rotation) =
                    SackCommand.ParseItem($"floor{run.Floor}.{run.Taken.Count + 1}", rest);
                var result = run.Take(item, area, origin, rotation);
                if (result != SackResult.OK)
                {
                    throw new InvalidOperationException($"The sack refused it: {result}");
                }

                break;
            case ("trick", _):
                if (!campaign.PickTrick(Enum.Parse<TrickId>(rest, ignoreCase: true)))
                {
                    throw new InvalidOperationException($"Not on offer. Pick from: {string.Join(", ", campaign.TrickOffer)}");
                }

                break;
            case ("way", _):
                var squad = Enum.Parse<SquadId>(rest, ignoreCase: true);
                if (campaign.WayOffer.FirstOrDefault(way => way.Squad == squad) is not { } chosen || !campaign.TakeWay(chosen))
                {
                    throw new InvalidOperationException($"Not on offer. Pick from: {string.Join(", ", campaign.WayOffer.Select(way => way.Squad))}");
                }

                break;
            case ("down", ""):
                Report(campaign.Leave(FloorExit.DOWN, tax));
                break;
            case ("home", ""):
                Report(campaign.Leave(FloorExit.HOME, tax));
                break;
            case ("caught", ""):
                Report(campaign.GetCaught(tax));
                break;
            case ("hurt", _):
                Report(campaign.Hurt(Number(rest), tax));
                break;
            case ("spotted", ""):
                Run().MarkSpotted();
                break;
            case ("sell", ""):
                var sale = campaign.Sell(campaign.Stash.Select(loot => loot.InstanceId).ToArray(), tax);
                output.WriteLine(Text($"  Sold for {sale.NetGP} GP after {sale.TaxRate:0%} tax"));
                break;
            default:
                throw new FormatException($"Unknown step '{step}'.");
        }

        Run Run() => campaign.Run ?? throw new InvalidOperationException("The goblin is at home.");

        void Report(RunResult? result)
        {
            if (result is not null)
            {
                output.WriteLine(Text(
                    $"  {result.End}: kept {result.Kept.Count} items, lost {result.Lost.Count}, +{result.CoinsGP} GP in coins, +{result.HeatGained:0.##} Heat"));
            }
        }
    }

    private static PackedLoot Pack(string text) =>
        text.Split('@', ',') is [var id, var x, var y]
            ? new PackedLoot(id, SackArea.MAIN, new GridPoint(Number(x), Number(y)), 0)
            : throw new FormatException($"'{text}' is not a stash item and a place for it.");

    private static void Print(Campaign campaign, TextWriter output)
    {
        output.WriteLine(Text(
            $"Purse {campaign.GoldGP} GP, stash {campaign.Stash.Count} items, Heat {campaign.Heat:0.##} of 100, themes unlocked {campaign.DeepestTheme} of {FloorDef.ThemeCount}"));
        output.WriteLine(campaign.Run is { } run
            ? Text($"{run.Goblin} on Floor {run.Floor}, {run.Hp} HP, {run.Sack.Items.Count} items in the sack, seed {run.Seed}")
            : "The goblin is at home.");
        if (campaign.TrickOffer is { Count: > 0 } offer)
        {
            output.WriteLine($"Tricks to pick from: {string.Join(", ", offer)}");
        }

        foreach (var way in campaign.WayOffer)
        {
            output.WriteLine($"A way down: {way.Squad}, {way.Mood}, {WayRules.Marks(way)} marks, {way.Prize?.ToString() ?? "no prize"}");
        }

        foreach (var item in campaign.Stash)
        {
            output.WriteLine($"  {item.InstanceId}  #{item.DefId}");
        }
    }

    private static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
