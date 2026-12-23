using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>The words about raid traps. The numbers come from the game's own data.</summary>
public sealed class TrapText(GameData data)
{
    public static string Name(RaidTrapKind kind) => kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG => "Crispy Bootleg",
        RaidTrapKind.OOZE_GRATE => "Ooze Grate",
        RaidTrapKind.RUST_AND_RUIN => "Rust & Ruin",
        RaidTrapKind.FOOLS_JACKPOT => "Fool's Jackpot",
        RaidTrapKind.MIMIC_ROULETTE => "Mimic Roulette",
        _ => "Rook Nest",
    };

    /// <summary>A single word, for where there is little room.</summary>
    public static string Word(RaidTrapKind kind) => kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG => "Bootleg",
        RaidTrapKind.OOZE_GRATE => "Ooze",
        RaidTrapKind.RUST_AND_RUIN => "Rust",
        RaidTrapKind.FOOLS_JACKPOT => "Jackpot",
        RaidTrapKind.MIMIC_ROULETTE => "Mimic",
        _ => "Rooks",
    };

    /// <param name="place">An index in <see cref="RaidRules.Places"/>.</param>
    public static string Place(int place) => place switch
    {
        0 => "Chute",
        1 => "Decoy vault",
        2 => "Decoy vault, at the hidden door",
        _ => "Chute, at the entrance",
    };

    /// <summary>What it does, in a sentence or two.</summary>
    public string Does(RaidTrapKind kind) => kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG => $"Burning grease. {N("raid.bootleg.damage")} damage, and they fall, except the Vanguard.",
        RaidTrapKind.OOZE_GRATE => $"Eats their armour. {N("raid.ooze.damage")} damage, and later traps hurt them {data.Tuning.Value("raid.ooze.laterDamageMult") - 1:0%} more.",
        RaidTrapKind.RUST_AND_RUIN => "Rusts weapons and tools. They hit half as hard, and take twice as long to break into your hoard.",
        RaidTrapKind.FOOLS_JACKPOT => $"A stone over your best bait. {N("raid.jackpot.damage")} damage to whoever lifts it. It needs no rope. Paid in gold, it doesn't smash the bait.",
        RaidTrapKind.MIMIC_ROULETTE => $"Barnaby hides among the decoy chests, and swallows whoever opens his. That works {data.Tuning.Value("raid.mimic.chance"):0%} of the time, once per raid. It needs no rope.",
        _ => $"Angry rooks. They blind everyone for {N("raid.rooks.blindSeconds")} s and put out the light.",
    };

    /// <summary>What it is paid with.</summary>
    /// <param name="gold">The price in gold, or null to pay with the trap's part.</param>
    public string Cost(RaidTrapKind kind, int? gold) => gold is { } price ? $"{price} gold" : kind switch
    {
        RaidTrapKind.CRISPY_BOOTLEG => ItemText.ShortName(SupplyIds.BatGrease),
        RaidTrapKind.OOZE_GRATE => "Ooze-Jar",
        RaidTrapKind.RUST_AND_RUIN => ItemText.ShortName(SupplyIds.LockAcid),
        RaidTrapKind.FOOLS_JACKPOT => "smashes the bait",
        RaidTrapKind.MIMIC_ROULETTE => "a cursed item",
        _ => data.Catalog.Items[TreasureIds.GoldTeeth].Name,
    };

    private string N(string key) => $"{data.Tuning.Value(key):0.#}";
}
