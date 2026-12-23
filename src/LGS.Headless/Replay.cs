using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Headless;

public sealed class ReplayException(string message, Exception? inner = null) : Exception(message, inner);

/// <param name="DifferentAfterSeconds">
/// Null when the replay matches. Otherwise the last moment, in seconds played, at which it still did.
/// </param>
public sealed record ReplayCheck(HeadlessStage Stage, int? DifferentAfterSeconds)
{
    public bool Matches => DifferentAfterSeconds is null;
}

/// <summary>
/// A recorded run or raid: the saved game it started from, everything the player did, and a fingerprint of the game every 10 s.
/// It only matches on a version of the game with the same rules and data.
/// </summary>
public sealed record Replay(
    int Version, CampaignState Start, IReadOnlyList<PlayerAction> Actions, IReadOnlyList<string> Fingerprints)
{
    /// <summary>Raise this when a change would misread older recordings.</summary>
    public const int CurrentVersion = 3;

    /// <exception cref="ReplayException">This is not a replay, or it is from another version.</exception>
    public static Replay FromJson(string json)
    {
        try
        {
            var replay = JsonSerializer.Deserialize<Replay>(json, LgsJson.Options);
            return replay is { Version: CurrentVersion, Actions: not null, Fingerprints: not null } &&
                (replay.Start?.Run is not null || replay.Start?.Raid is not null)
                ? replay
                : throw new ReplayException("This is not a replay, or it is from another version of the game.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new ReplayException($"This replay cannot be read: {ex.Message}", ex);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, LgsJson.Options);

    /// <summary>Plays it again and compares every fingerprint. Stops at the first difference.</summary>
    public ReplayCheck Check(CatalogBundle catalog, Tuning tuning)
    {
        var stage = HeadlessStage.Open(catalog, tuning, new Campaign(Start, catalog, tuning));
        foreach (var action in Actions)
        {
            if (stage.IsOver)
            {
                break;
            }

            stage.Do(action);
            if (FirstDifference(stage) is { } early)
            {
                return new ReplayCheck(stage, early);
            }
        }

        return new ReplayCheck(stage, FirstDifference(stage) ?? (
            stage.Fingerprints.Count == Fingerprints.Count ? null : SecondsAt(stage.Fingerprints.Count)));
    }

    private static int SecondsAt(int fingerprints) =>
        (int)Math.Round(fingerprints * HeadlessStage.TicksPerFingerprint * HeadlessStage.TickSeconds);

    private int? FirstDifference(HeadlessStage stage)
    {
        // Each fingerprint includes the one before, so only the newest matters until one differs.
        var count = stage.Fingerprints.Count;
        if (count == 0 || (count <= Fingerprints.Count && stage.Fingerprints[^1] == Fingerprints[count - 1]))
        {
            return null;
        }

        var same = stage.Fingerprints.Zip(Fingerprints).TakeWhile(pair => pair.First == pair.Second).Count();
        return SecondsAt(same);
    }
}
