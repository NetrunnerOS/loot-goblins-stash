using LGS.Core.Data;

namespace LGS.Core.Tests;

/// <summary>
/// The gdd-anchor-check: every gddRef in balance.json either starts with an entry of
/// docs/contracts/gdd-anchors.txt, or says plainly that it is not in the design document yet.
/// </summary>
public sealed class GddAnchorCheckTests
{
    private static readonly string[] Anchors =
        File.ReadAllLines(Path.Combine(RepoPaths.Root(), "docs", "contracts", "gdd-anchors.txt"));

    [Fact]
    public void EveryConstant_PointsAtAKnownAnchor()
    {
        var tuning = Balance();

        Assert.Empty(tuning.Keys.Where(key => !IsAnchored(tuning[key].GddRef)));
    }

    [Fact]
    public void EveryAnchor_IsUsed()
    {
        var tuning = Balance();

        Assert.Empty(Anchors.Where(anchor => !tuning.Keys.Any(key => StartsWith(tuning[key].GddRef, anchor))));
    }

    [Theory]
    [InlineData("GDD §6 Load Tier table", true)]
    [InlineData("GDD §6 Load Tier table (sprint disabled when L > 1.25)", true)]
    [InlineData("GDD §9 PROPOSED, not in the GDD yet: rooms", true)]
    [InlineData("GDD §9 PROPOSED, not in the GDD yet: ", false)]
    [InlineData("GDD §6 Load Tier tables", false)]
    [InlineData("GDD §7 Load Tier table", false)]
    [InlineData("GDD §6", false)]
    public void Check_AcceptsOnlyKnownAnchorsAndMarkedProposals(string gddRef, bool expected) =>
        Assert.Equal(expected, IsAnchored(gddRef));

    private static bool IsAnchored(string gddRef) =>
        Anchors.Any(anchor => StartsWith(gddRef, anchor)) || IsProposal(gddRef);

    private static bool IsProposal(string gddRef)
    {
        const string marker = " PROPOSED, not in the GDD yet: ";
        var at = gddRef.IndexOf(marker, StringComparison.Ordinal);
        return at > 0 && gddRef[..at] is ['G', 'D', 'D', ' ', '§', .. var section]
            && int.TryParse(section, out var number) && number is >= 1 and <= 11
            && gddRef.Length > at + marker.Length;
    }

    // Text after the anchor may only add a note.
    private static bool StartsWith(string gddRef, string anchor) =>
        gddRef.StartsWith(anchor, StringComparison.Ordinal)
        && (gddRef.Length == anchor.Length || gddRef[anchor.Length] is ' ' or ';');

    private static Tuning Balance() =>
        TuningLoader.LoadFromFile(Path.Combine(RepoPaths.Root(), "data", "tuning", "balance.json"));
}
