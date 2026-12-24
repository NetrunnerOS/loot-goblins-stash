using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Cli;

/// <summary>Draws a sack as text: one letter per item, a dot per free cell, then a key.</summary>
public static class SackPrinter
{
    private const string Symbols = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public static void Print(Sack sack, string owner, TextWriter output)
    {
        var symbols = sack.Items
            .Select((item, index) => (item.Instance.InstanceId, Symbol: index < Symbols.Length ? Symbols[index] : '?'))
            .ToDictionary(entry => entry.InstanceId, entry => entry.Symbol);

        PrintGrid($"{owner} sack", sack.MainGrid, SackArea.MAIN);
        PrintGrid("Secret pocket", sack.PocketGrid, SackArea.SECRET_POCKET);
        if (sack.CanHoldGear)
        {
            PrintGrid("Weapon hand", sack.GridOf(SackArea.WEAPON_HAND), SackArea.WEAPON_HAND);
            PrintGrid("Shield hand", sack.GridOf(SackArea.SHIELD_HAND), SackArea.SHIELD_HAND);
        }

        if (sack.Items.Count > 0)
        {
            output.WriteLine();
        }

        foreach (var (def, instance, _) in sack.Items)
        {
            var units = def.Stack is null ? "" : $" x{instance.StackUnits}";
            var locked = instance.Placement!.Locked ? " (locked)" : "";
            output.WriteLine($"  {symbols[instance.InstanceId]}  {def.DisplayId} {def.Name}{units}{locked}");
        }

        void PrintGrid(string title, GridFootprint grid, SackArea area)
        {
            output.WriteLine($"{title}, {grid.Width}x{grid.Height}");
            var cells = Enumerable.Range(0, grid.Height).Select(_ => Enumerable.Repeat('.', grid.Width).ToArray()).ToArray();
            foreach (var item in sack.ItemsIn(area))
            {
                var packed = PackedItem.From(item.Def, item.Instance);
                for (var y = 0; y < packed.Footprint.Height; y++)
                {
                    Array.Fill(cells[packed.Origin.Y + y], symbols[packed.InstanceId], packed.Origin.X, packed.Footprint.Width);
                }
            }

            foreach (var row in cells)
            {
                output.WriteLine($"  {string.Join(' ', row)}");
            }
        }
    }
}
