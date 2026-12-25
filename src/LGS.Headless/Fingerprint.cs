using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LGS.Core.Data;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.StashRaid;

namespace LGS.Headless;

/// <summary>
/// A short hash of everything in a running game: the whole save, the goblin and the heroes. Anything
/// added to the save is covered without a change here.
/// </summary>
internal static class Fingerprint
{
    public static string Of(string before, Campaign campaign, IGoblinPlay play, int ticks)
    {
        var goblin = play.Goblin;
        var state = JsonSerializer.SerializeToNode(
            new
            {
                Ticks = ticks,
                Campaign = campaign.ToState(),
                play.Seconds,
                goblin.Position,
                goblin.Stamina,
                goblin.Stance,
                goblin.Task,
                goblin.TaskProgress,
                goblin.PassageSpotted,
                goblin.PlayingDead,
                goblin.PossumSeconds,
                goblin.DartSeconds,
                goblin.VoiceSeconds,
                goblin.UseSeconds,
                goblin.SlamSeconds,
                goblin.ChargeSeconds,
                goblin.FrenzySeconds,
                play.Moves.Parrying,
                play.Moves.ParrySeconds,
                play.Moves.KnockOutSeconds,
                play.Tricks.Dust,
                play.Supplies.Hazards,
                play.Supplies.Marks,
                goblin.DumbwaiterCalled,
                goblin.DumbwaiterHere,
                Monsters = play.Monsters.Select(monster => new
                {
                    monster.Mood, monster.Position, monster.Bribed, monster.Seconds, monster.LongGuard, monster.Stunned, monster.Prey,
                }),
                Squads = play.Squads.Select(squad => squad.Snapshot()),
                (play as RaidPlay)?.Fight,
            },
            LgsJson.Options);
        var text = new StringBuilder(before);
        Write(state, text);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    private static void Write(JsonNode? node, StringBuilder text)
    {
        switch (node)
        {
            case JsonObject map:
                foreach (var (name, value) in map)
                {
                    text.Append(name).Append('{');
                    Write(value, text);
                    text.Append('}');
                }

                break;
            case JsonArray list:
                foreach (var value in list)
                {
                    text.Append('[');
                    Write(value, text);
                    text.Append(']');
                }

                break;
            case JsonValue value when value.GetValueKind() == JsonValueKind.Number:
                // Rounded, because the last digits of a sine can differ between machines. Adding 0 turns -0 into 0.
                var number = Math.Round(double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture), 3) + 0.0;
                text.Append(number.ToString("F3", CultureInfo.InvariantCulture));
                break;
            default:
                text.Append(node?.ToJsonString());
                break;
        }
    }
}
