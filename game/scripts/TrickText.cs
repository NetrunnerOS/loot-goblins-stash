using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>
/// What a trick is called and does, in words for the player: one short line for its card, and the details for its hint.
/// The numbers come from the game's own data.
/// </summary>
public sealed class TrickText(CatalogBundle catalog, Tuning tuning)
{
    private readonly PerkText _perks = new(catalog, tuning);

    /// <param name="small">For the edge of the screen.</param>
    public static string PictureOf(TrickId trick, bool small = false) =>
        $"ui.{(small ? "trick-small" : "trick")}.{trick.ToString().ToLowerInvariant().Replace('_', '-')}";

    public static string FamilyOf(TrickId trick)
    {
        var def = TrickRules.Of(trick);
        var family = def.Family switch
        {
            TrickFamily.SHADOW => "Shadow",
            TrickFamily.RACKET => "Racket",
            TrickFamily.GREED => "Greed",
            _ => "Filth",
        };
        return def.IsMaster ? $"Master of {family}" : family;
    }

    public string Name(TrickId trick) => TrickRules.Of(trick).PerkId is { } perk ? catalog.Perks[perk].Name : trick switch
    {
        TrickId.PAPER_SKIN => "Paper Skin",
        TrickId.STOLEN_MAP => "Stolen Map",
        TrickId.NOBODY_HOME => "Nobody Home",
        TrickId.QUICK_FEET => "Quick Feet",
        TrickId.JUNK_THROWER => "Junk Thrower",
        TrickId.ONE_GOBLIN_RIOT => "One-Goblin Riot",
        TrickId.STRONG_BACK => "Strong Back",
        TrickId.GOLD_NOSE => "Gold Nose",
        TrickId.BOTTOMLESS => "Bottomless",
        TrickId.SWAMP_STINK => "Swamp Stink",
        TrickId.SLIPPERY => "Slippery",
        TrickId.KING_OF_THE_DUMP => "King of the Dump",
        TrickId.LIVING_SHADOW => "Living Shadow",
        TrickId.LOUD_MOUTH => "Loud Mouth",
        TrickId.SECOND_BASKET => "Second Basket",
        TrickId.CURSE_LOVER => "Curse Lover",
        TrickId.OLD_FRIENDS => "Old Friends",
        _ => trick.ToString(),
    };

    /// <summary>The news that these tricks can turn up from now on.</summary>
    public string Earned(params IReadOnlyList<TrickId> tricks) => tricks.Count == 1
        ? $"New trick: {Name(tricks[0])}! It can turn up at the stairs now."
        : $"New tricks: {string.Join(", ", tricks.Select(Name))}! They can turn up at the stairs now.";

    /// <summary>One line for the card.</summary>
    public string Short(TrickId trick) => TrickRules.Of(trick).PerkId is { } perk ? _perks.Short(catalog.Perks[perk]) : trick switch
    {
        TrickId.PAPER_SKIN => $"Loot worth {More("trick.paperSkin.worthMult")} more. You have {Share("trick.paperSkin.healthMult")} of your health.",
        TrickId.STOLEN_MAP => "You know the whole floor.",
        TrickId.NOBODY_HOME => "The first time they hunt you, they all forget you.",
        TrickId.QUICK_FEET => $"{More("trick.quickFeet.speedMult")} faster. Heard {More("trick.quickFeet.noiseMult")} further.",
        TrickId.JUNK_THROWER => "T: throw your loot. It knocks heroes down.",
        TrickId.ONE_GOBLIN_RIOT => "When a hero falls, all around fall too.",
        TrickId.STRONG_BACK => $"Carry {More("trick.strongBack.safeLoadMult")} more. Sprinting tires you twice as fast.",
        TrickId.GOLD_NOSE => "An arrow to the best loot left.",
        TrickId.BOTTOMLESS => "Overpack all you like. Half the noise.",
        TrickId.SWAMP_STINK => "Monsters leave you alone. Heroes smell you up close.",
        TrickId.SLIPPERY => "Once, slip away instead of being caught.",
        TrickId.KING_OF_THE_DUMP => "Every monster goes after the heroes.",
        TrickId.LIVING_SHADOW => "Stand still outside bright light, and they can't see you.",
        TrickId.LOUD_MOUTH => "V: your voice comes from the mouse. Heroes go to look.",
        TrickId.SECOND_BASKET => $"Once per floor, send {Of("trick.basket.cells")} squares of loot home without you.",
        TrickId.CURSE_LOVER => "Curses don't hurt. Each cursed thing makes you faster.",
        TrickId.OLD_FRIENDS => "Your first deal with each monster is free.",
        _ => "",
    };

    /// <summary>All there is to know about it, with *stars* around keys.</summary>
    public string Of(TrickId trick) => TrickRules.Of(trick).PerkId is { } perk ? _perks.Of(catalog.Perks[perk]) : trick switch
    {
        TrickId.PAPER_SKIN =>
            $"All loot you bring home on this trip is worth {More("trick.paperSkin.worthMult")} more, paid in gold on top. You have {Share("trick.paperSkin.healthMult")} of your health.",
        TrickId.STOLEN_MAP => "You see the plan of every floor from the start: rooms, corridors, tunnels and the ways out. Not who is there, or what lies there.",
        TrickId.NOBODY_HOME =>
            $"The first time a hero hunts you on a floor, every hero forgets you and notices nothing for {Of("trick.nobodyHome.forgetSeconds")} s. " +
            "It doesn't count as being hunted. Once per floor.",
        TrickId.QUICK_FEET =>
            $"You move {More("trick.quickFeet.speedMult")} faster in every way, and everything you do is heard {More("trick.quickFeet.noiseMult")} further away.",
        TrickId.JUNK_THROWER =>
            $"*T*: throw the least valuable thing in your sack at the mouse. The first hero in its way is down for {Of("trick.junk.downSeconds")} s, except the Vanguard. " +
            "What you throw shatters. Point at something in the sack and press *T* to throw that first.",
        TrickId.ONE_GOBLIN_RIOT =>
            $"When a hero is knocked down or beaten, every hero within {Of("trick.riot.radiusM")} m falls too, the Vanguard included. " +
            $"They are down for {Of("trick.riot.downSeconds")} s, and all of them drop their most valuable loot.",
        TrickId.STRONG_BACK =>
            $"Your safe load is {More("trick.strongBack.safeLoadMult")} higher. Sprinting uses {Of("trick.strongBack.sprintDrainMult")} times the stamina.",
        TrickId.GOLD_NOSE => "An arrow always points to the most valuable thing left on the floor that you can get to.",
        TrickId.BOTTOMLESS =>
            $"A load over the safe one never slows you, tires you or tears the sack, and you make {Share("trick.bottomless.noiseMult")} the noise. " +
            "Coming home like that still earns the extra XP.",
        TrickId.SWAMP_STINK =>
            $"Monsters never attack you, and still make deals. Heroes always notice you within {Of("trick.stink.noticeM")} m if nothing is in between.",
        TrickId.SLIPPERY =>
            $"The first time you would be caught, you get away with {Of("trick.slippery.health")} health. Heroes around you are blinded for {Of("trick.slippery.blindSeconds")} s, " +
            $"and your {Of("trick.slippery.drops")} best things fall out of the sack. Once per trip.",
        TrickId.KING_OF_THE_DUMP =>
            "On every floor, all ordinary monsters set out to fight the heroes at once. None is left to trade with. Barnaby and the masters of a lair stay.",
        TrickId.LIVING_SHADOW =>
            "While you stand still outside bright light, heroes who aren't hunting you can't see you, however close they are. They still hear you.",
        TrickId.LOUD_MOUTH =>
            $"*V*: your voice comes from where you point, up to {Of("trick.loudMouth.rangeM")} m away. Heroes within {Of("trick.loudMouth.noiseM")} m of it go to look. " +
            $"Ready again after {Of("trick.loudMouth.everySeconds")} s.",
        TrickId.SECOND_BASKET =>
            $"Next to the dumbwaiter, *E* sends up to {Of("trick.basket.cells")} squares of loot home without you, once per floor. It stays yours, even if you are caught. " +
            "Heroes hear the bell.",
        TrickId.CURSE_LOVER =>
            $"Curses never cost you health. Each cursed thing in your sack makes you {tuning.Value("trick.curseLover.speedEach"):0%} faster, " +
            $"up to {tuning.Value("trick.curseLover.speedMax"):0%}.",
        TrickId.OLD_FRIENDS => "The first deal with each group of monsters costs nothing. That goes for the masters of a lair too, but not for Barnaby.",
        _ => "",
    };

    /// <summary>What earns it, in one line. Empty for a trick that is open from the start.</summary>
    public string Feat(TrickId trick) => trick switch
    {
        TrickId.LIVING_SHADOW => "Leave floors unhunted",
        TrickId.SNUFF_DART => "Get past the Candle Club",
        TrickId.LOUD_MOUTH => "Fool heroes with noise and bait",
        TrickId.VOLATILE_RECYCLING => "Shatter things",
        TrickId.SECOND_BASKET => "Bring home gold in one trip",
        TrickId.DUMBWAITER_OVERDRIVE => "Take the dumbwaiter while hunted",
        TrickId.CURSE_LOVER => "Bring cursed things home",
        TrickId.OLD_FRIENDS => "Make deals with monsters",
        _ => "",
    };

    /// <summary>All there is to know about earning it.</summary>
    public string HowToEarn(TrickId trick, int goal) => trick switch
    {
        TrickId.LIVING_SHADOW => $"To earn it, leave {goal} floors where no hero ever hunted you, by the stairs or the dumbwaiter.",
        TrickId.SNUFF_DART => "To earn it, leave a floor with the Candle Club on it on your feet.",
        TrickId.LOUD_MOUTH =>
            $"To earn it, fool {goal} heroes. Everyone counts who goes to look at a {Item(SupplyIds.DecoyCracker)}, the {Item(TreasureIds.GoldTeeth)}, " +
            $"or a body that twitches from a {Item(SupplyIds.EffigyHex)}.",
        TrickId.VOLATILE_RECYCLING => $"To earn it, have {goal} things shatter, in your sack or by throwing them.",
        TrickId.SECOND_BASKET => $"To earn it, bring home loot worth {goal:N0} gold after tax in one trip. This shows your best trip.",
        TrickId.DUMBWAITER_OVERDRIVE => $"To earn it, go home by dumbwaiter {goal} times while a hero is after you.",
        TrickId.CURSE_LOVER => $"To earn it, bring home {goal} cursed things that you found on your trips.",
        TrickId.OLD_FRIENDS => $"To earn it, make {goal} deals with monsters. Barnaby is no monster.",
        _ => "",
    };

    private string Item(string id) => catalog.Items[id].Name;

    private string Of(string key) => $"{tuning.Value(key):0.#}";

    private string More(string key) => $"{tuning.Value(key) - 1:0%}";

    private string Share(string key) => tuning.Value(key) is 0.5 ? "half" : $"{tuning.Value(key):0%}";
}
