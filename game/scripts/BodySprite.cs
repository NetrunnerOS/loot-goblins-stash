using Godot;

namespace LGS.Game;

/// <summary>How a body moves right now, in the words that its pictures use.</summary>
/// <param name="Moving">The pictures for walking, such as "walk" or "sneak".</param>
/// <param name="Still">The pictures for standing still.</param>
/// <param name="CycleM">How many metres one round of the walking pictures covers. It must match the pictures, or feet slide.</param>
public readonly record struct Gait(string Moving, string Still, double CycleM)
{
    public static readonly Gait Walk = new("walk", "stand", 1.8);
    public static readonly Gait Run = new("run", "stand", 2.8);
    public static readonly Gait Sneak = new("sneak", "crouch", 1.2);

    /// <summary>Carrying more than is safe.</summary>
    public static readonly Gait Heavy = new("heavy", "strain", 1.2);

    /// <summary>In the air, also over one spot.</summary>
    public static readonly Gait Fly = new("walk", "walk", 1.8) { BeatSeconds = 0.6 };

    /// <summary>For wings: how long one round of the pictures lasts, whatever the distance. 0 for legs.</summary>
    public double BeatSeconds { get; init; }
}

/// <summary>
/// Picks the painted picture for a body. The pictures face the left of the screen, and are mirrored for the right.
/// Their keys are who, move, view and number, such as char.goblin.sneak.walk.sw.0.
/// </summary>
public static class BodySprite
{
    private const int WalkPictures = 8;
    private const int StillPictures = 4;
    private const string FrontView = "sw";
    private const string BackView = "nw";

    /// <summary>One breath takes four of these.</summary>
    private const ulong StillMilliseconds = 500;

    /// <summary>From straight right on the screen, clockwise in steps of 45 degrees on the floor.</summary>
    private static readonly string[] Views = ["w", "sw", "s", "sw", "w", "nw", "n", "nw"];

    /// <param name="who">The start of the key, such as char.goblin.sneak.</param>
    /// <returns>Null when there are no pictures of this body yet.</returns>
    public static string? KeyOf(GameData data, string who, Gait gait, Walker walker, float between)
    {
        var view = ViewOf(walker.Heading);
        if (walker.Moving || gait.BeatSeconds > 0)
        {
            var rounds = gait.BeatSeconds > 0 ? Time.GetTicksMsec() / 1000.0 / gait.BeatSeconds : walker.CyclesAt(between);
            var number = (int)(rounds * WalkPictures) % WalkPictures;
            return Find(data, who, gait.Moving, Gait.Walk.Moving, view, number);
        }

        // Someone who stands still turns a little toward the viewer.
        var still = view is "w" or "s" ? FrontView : view;
        var breath = (int)(Time.GetTicksMsec() / StillMilliseconds % StillPictures);
        return Find(data, who, gait.Still, Gait.Walk.Still, still, breath);
    }

    /// <summary>For moves that are painted from one front and one back only.</summary>
    public static string FrontOrBack(Vector2 heading) => ViewOf(heading).StartsWith('n') ? BackView : FrontView;

    /// <summary>The picture itself, or the plain walk, or the front view when nobody has painted the back yet.</summary>
    private static string? Find(GameData data, string who, string move, string plainMove, string view, int number)
    {
        string[] keys =
        [
            $"{who}.{move}.{view}.{number}", $"{who}.{plainMove}.{view}.{number}",
            $"{who}.{move}.{FrontView}.{number}", $"{who}.{plainMove}.{FrontView}.{number}",
        ];
        return keys.FirstOrDefault(data.HasPicture);
    }

    /// <summary>The floor is seen at an angle, so its depth counts double.</summary>
    private static string ViewOf(Vector2 heading) =>
        Views[Mathf.PosMod(Mathf.RoundToInt(new Vector2(heading.X, heading.Y * 2).Angle() / (Mathf.Pi / 4)), Views.Length)];
}
