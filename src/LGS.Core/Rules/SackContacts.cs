using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>An item as it sits in the sack. Clink is the value after any wrap.</summary>
public sealed record PackedItem(
    string InstanceId,
    GridPoint Origin,
    GridFootprint Footprint,
    int Clink,
    bool IsPad)
{
    /// <summary>It makes no noise at all while it touches a PAD item.</summary>
    public bool SilentInCloth { get; init; }

    /// <summary>Combines a catalog item with its placed instance. Any wrap silences the item.</summary>
    public static PackedItem From(ItemDef def, ItemInstance instance)
    {
        if (instance.DefId != def.Id)
        {
            throw new ArgumentException($"Instance '{instance.InstanceId}' is not item {def.Id}.", nameof(instance));
        }

        var placement = instance.Placement
            ?? throw new ArgumentException($"Instance '{instance.InstanceId}' is not placed.", nameof(instance));
        if (!placement.HasValidRotation)
        {
            throw new ArgumentException($"Instance '{instance.InstanceId}' has an invalid rotation.", nameof(instance));
        }

        var footprint = placement.Rotation is 90 or 270
            ? new GridFootprint(def.Footprint.Height, def.Footprint.Width)
            : def.Footprint;

        return new PackedItem(
            instance.InstanceId,
            placement.Origin,
            footprint,
            instance.Wrap is null ? def.Clink : 0,
            def.Tags.Contains(ItemTag.PAD))
        {
            SilentInCloth = def.Id == TreasureIds.PairedStilettos,
        };
    }
}

public sealed record HardContact(string FirstId, string SecondId);

/// <param name="TotalClink">Sum of clink over every item, without those that cloth silences.</param>
/// <param name="UnpaddedContacts">Hard pairs that knock together, each counted once.</param>
public sealed record SackContactReport(int TotalClink, IReadOnlyList<HardContact> UnpaddedContacts);

/// <summary>
/// PROPOSED padding rules, built around the GDD §6 constants. Items touch when they share
/// a cell edge; corners do not count. Two touching items knock together when both are hard
/// (clink at or above noise.hardClinkMin) and neither one touches a PAD item.
/// </summary>
public sealed class SackContactResolver
{
    private readonly int _hardClinkMin;

    public SackContactResolver(Tuning tuning) => _hardClinkMin = (int)tuning.Value("noise.hardClinkMin");

    public SackContactReport Resolve(IReadOnlyList<PackedItem> items)
    {
        var touching = new List<(int First, int Second)>();
        var padded = new bool[items.Count];

        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (!Touches(items[i], items[j]))
                {
                    continue;
                }

                touching.Add((i, j));
                padded[i] |= items[j].IsPad;
                padded[j] |= items[i].IsPad;
            }
        }

        var contacts = touching
            .Where(pair => IsLoud(pair.First) && IsLoud(pair.Second))
            .Select(pair => new HardContact(items[pair.First].InstanceId, items[pair.Second].InstanceId))
            .ToArray();

        var clink = items.Where((item, index) => !(item.SilentInCloth && padded[index])).Sum(item => item.Clink);
        return new SackContactReport(clink, contacts);

        bool IsLoud(int index) => items[index].Clink >= _hardClinkMin && !padded[index];
    }

    /// <summary>
    /// The main sack and what is held. A held item touches nothing, so it only adds its own clink. What is in the pocket
    /// or a potion slot makes no sound.
    /// </summary>
    public SackContactReport Resolve(Sack sack)
    {
        var report = Resolve([.. sack.ItemsIn(SackArea.MAIN).Select(Packed)]);
        return report with { TotalClink = report.TotalClink + sack.Held.Sum(item => Packed(item).Clink) };

        static PackedItem Packed(SackItem item) => PackedItem.From(item.Def, item.Instance);
    }

    private static bool Touches(PackedItem a, PackedItem b)
    {
        var overlapX = Overlap(a.Origin.X, a.Footprint.Width, b.Origin.X, b.Footprint.Width);
        var overlapY = Overlap(a.Origin.Y, a.Footprint.Height, b.Origin.Y, b.Footprint.Height);

        if (overlapX > 0 && overlapY > 0)
        {
            throw new ArgumentException($"Items '{a.InstanceId}' and '{b.InstanceId}' overlap.");
        }

        return (overlapX > 0 && overlapY == 0) || (overlapX == 0 && overlapY > 0);
    }

    // Positive: shared cells on this axis. Zero: the spans meet. Negative: there is a gap.
    private static int Overlap(int startA, int sizeA, int startB, int sizeB) =>
        Math.Min(startA + sizeA, startB + sizeB) - Math.Max(startA, startB);
}
