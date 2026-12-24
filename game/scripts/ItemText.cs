using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>
/// The words about items. What an item does is one entry in <see cref="Use"/>: a few words for its label in the sack, and
/// the details for the tip that shows the first time it is in there. The numbers come from the game's own data.
/// </summary>
public sealed class ItemText(GameData data)
{
    /// <summary>What an item does. Null when it is only worth money. Without details, the tip shows the few words.</summary>
    public (string Does, string? Details)? Use(string id) => id switch
    {
        SupplyIds.HealingDraught => ($"Drink: +{N("use.draught.health")} health", $"Heals {N("use.draught.health")} health in {N("use.draught.seconds")} s."),
        SupplyIds.RatJerky => ($"Eat: +{N("use.jerky.health")} health", $"Heals {N("use.jerky.health")} health at once."),
        SupplyIds.StaminaTonic => ($"Drink: +{N("use.tonic.stamina")} stamina", $"Gives {N("use.tonic.stamina")} stamina over {N("use.tonic.seconds")} s."),
        SupplyIds.ElixirOfHaste => ($"Drink: {Faster("use.haste.speedMult")} faster", $"You are {Faster("use.haste.speedMult")} faster for {N("use.haste.seconds")} s."),
        SupplyIds.CaveShroom => ("Eat: quick hands", $"Pick up, open and mend {N("use.shroom.workSpeedMult")} times as fast for {N("use.shroom.seconds")} s."),
        SupplyIds.LiquidShadow => ("Drink: unseen", $"Heroes can't see you for {N("use.shadow.seconds")} s, except in the Mage's bright light. They still hear you."),
        SupplyIds.AntivenomMoss => ("Eat: cures poison", null),
        SupplyIds.SmokeBomb => ("Throw: hides you", $"Nobody sees you through the cloud for {N("use.smoke.seconds")} s. Heroes still hear you."),
        SupplyIds.FlashEgg => ("Throw: blinds heroes", $"Blinds heroes in front of you, up to {N("use.flash.rangeM")} m away, for {N("use.flash.blindSeconds")} s. It is loud."),
        SupplyIds.DecoyCracker => ("Throw: lures heroes", "Heroes who hear it go and look, unless they are chasing you."),
        SupplyIds.StenchGourd => ("Throw: empties a camp", $"Resting heroes leave their camp for {N("use.stench.seconds")} s. You can't catch your breath in the stink either."),
        SupplyIds.BatGrease => ("Throw: heroes slip", $"Running heroes slip in the puddle and fall, except the Vanguard. It stays for {N("use.grease.seconds")} s."),
        SupplyIds.TarBladder => ("Throw: heroes get stuck", $"The puddle holds each hero for {N("use.tar.holdSeconds")} s. It stays for {N("use.tar.seconds")} s."),
        SupplyIds.PianoWire => ("Lay: trips a hero", "Trips the first hero who crosses it. The Vanguard steps over."),
        SupplyIds.HolyWater => ("Throw at skeletons, or calm a curse", $"Stuns skeletons for {N("use.holy.stunSeconds")} s. Or drag it onto a cursed item, and the curse sleeps for {N("use.holy.curseSleepSeconds")} s."),
        SupplyIds.MuffleWax => ("Wrap: silences an item", "The item makes no more noise until you are home."),
        SupplyIds.SilkWrap => ("Wrap: silent and safe", "The item makes no more noise until you are home, and it can't fall out of a torn sack."),
        SupplyIds.LockAcid => ("Throw: the Ooze sleeps", "Puts the Ooze to sleep until you leave the floor. It also melts a bolted door."),
        SupplyIds.PryBar => ("Opens bolted doors", $"Opens bolted doors, and breaks after {N("hidden.pryBar.uses")} of them."),
        "100" => ("Mends the sack", "Press *M* and stand still to mend the sack with it."),
        "101" => ("Strips armour faster", "Armour comes off bodies twice as fast while you carry it."),
        SupplyIds.ChalkStub => ("Marks your spot", $"An arrow points back to your newest mark. A floor holds {N("use.chalk.marks")} marks."),
        SupplyIds.EffigyHex => ("Hexes heroes", "It reaches the nearest heroes, however far away. You choose what it does to them."),
        SupplyIds.TongueJerky => ("Barnaby loves it", "Give it to Barnaby, and he puts out new things to buy."),
        SupplyIds.TrophyHelm => ("Orcs love it", $"Orcs who get it go and fight the heroes for {N("monsters.attack.seconds")} s. Stand near them and press *B*."),
        TreasureIds.KettleHelm => ("Orcs like it", "Orcs who get it hold up heroes in their room. Stand near them and press *B*."),
        TreasureIds.GoldTeeth => ("Throw: two heroes stop", $"The nearest {N("use.teeth.heroes")} heroes stop to pick them up for {N("use.teeth.seconds")} s, even while they chase you."),
        TreasureIds.Runehammer => ("Slam: heroes fall", $"Heroes within {N("use.slam.radiusM")} m fall, except the Vanguard. It is very loud, and works every {N("use.slam.everySeconds")} s. It also breaks cracked walls faster."),
        TreasureIds.RoyalWrit => ("Drop: frames a hero", $"Drop it within {N("use.writ.radiusM")} m of a hero, and the Tax-Custodian comes to fight them. But he also wants it back from you."),
        TreasureIds.RibWand => ("Skeletons obey", "Skeletons leave you alone. Once on each floor you can send a group at the heroes: stand near them and press *B*."),
        TreasureIds.SilveredRapier => ("Skeletons attack on sight", "Skeletons hate it, and come at you as soon as they see you. A bribe still calms them."),
        TreasureIds.SnappedCrossbow => ("Trapsmiths pay well", $"Trapsmiths buy it for {N("monsters.trapsmith.crossbowMult")} times its worth, without tax. The gold is yours at once."),
        TreasureIds.StarCompass => ("Shows the way home", "An arrow points to the dumbwaiter, even before you have found it."),
        TreasureIds.WispLantern => ("Glows", $"You see {N("carry.lantern.viewMult")} times as far into tunnels and corridors, but heroes notice you sooner in the dark. Cloth beside it hides the glow."),
        TreasureIds.ClockworkChakram => ("Hums", $"Heroes hear you {N("carry.chakram.humM")} m further away, even when you stand still. Cloth beside it, wax or silk stops that."),
        TreasureIds.PairedStilettos => ("Silent beside cloth", "They make no noise with cloth beside them in the sack."),
        TreasureIds.JadeSerpent => ($"At home: +{P("valuation.serpentIncome")} gold", $"On your shelf at home, you earn {P("valuation.serpentIncome")} more from sales and coins. It shatters if it falls out of a torn sack."),
        TreasureIds.DogTags => ("At home: more XP", $"Each one on your shelf at home gives {P("xp.dogTags.share")} more XP, up to {P("xp.dogTags.most")}."),
        TreasureIds.DebtLedger => ("Sell it: less tax", $"Once sold, you pay {P("valuation.tax.debtLedgerReduction")} less tax on your next trip, and on what you sell after it."),
        _ => null,
    };

    /// <summary>What an item does in the Hobgoblin's hand: a few words, and the details. Null when he can't fight with it.</summary>
    public (string Does, string Details)? InHand(string id) => id switch
    {
        GearIds.RogueDagger => Cuts("gear.rogueDagger.cutDamage"),
        GearIds.Shortsword => Cuts("gear.shortsword.cutDamage"),
        TreasureIds.PairedStilettos => Cuts("gear.stilettos.cutDamage"),
        TreasureIds.SilveredRapier => Cuts("gear.rapier.cutDamage"),
        GearIds.SunMace => ("In hand: longer knock-outs", $"In your hand, it knocks heroes out for {N("gear.sunMace.knockOutSeconds")} s instead of {N("knockOut.seconds")}."),
        GearIds.SapCudgel => ("In hand: fells a Vanguard", $"In your hand, it knocks out even the Vanguard, and anyone for {N("gear.sapCudgel.knockOutSeconds")} s instead of {N("knockOut.seconds")}."),
        GearIds.OakBuckler => ("In hand: easier parries, stops bolts", $"In your hand, you can parry earlier: up to {N("gear.oakBuckler.parrySeconds")} s before the blow. It stops the Mage's bolts too."),
        GearIds.MithrilBuckler => ("In hand: easy parries, returns bolts", $"In your hand, you can parry much earlier: up to {N("gear.mithrilBuckler.parrySeconds")} s before the blow. The Mage's bolts fly back and do {N("gear.mithrilBuckler.boltDamage")} damage."),
        _ => null,
    };

    /// <summary>One or two words for a supply on a number key.</summary>
    public static string ShortName(string id) => id switch
    {
        SupplyIds.HealingDraught => "Healing",
        SupplyIds.StaminaTonic => "Tonic",
        SupplyIds.BatGrease => "Grease",
        SupplyIds.SmokeBomb => "Smoke",
        SupplyIds.FlashEgg => "Flash",
        SupplyIds.StenchGourd => "Stench",
        SupplyIds.HolyWater => "Holy water",
        SupplyIds.LiquidShadow => "Shadow",
        SupplyIds.TarBladder => "Tar",
        SupplyIds.RatJerky => "Jerky",
        SupplyIds.CaveShroom => "Shroom",
        SupplyIds.DecoyCracker => "Decoy",
        SupplyIds.MuffleWax => "Wax",
        SupplyIds.AntivenomMoss => "Moss",
        SupplyIds.ElixirOfHaste => "Haste",
        SupplyIds.PianoWire => "Wire",
        SupplyIds.SilkWrap => "Silk",
        SupplyIds.LockAcid => "Acid",
        SupplyIds.ChalkStub => "Chalk",
        SupplyIds.EffigyHex => "Hex",
        TreasureIds.GoldTeeth => "Teeth",
        TreasureIds.Runehammer => "Slam",
        TreasureIds.RoyalWrit => "Writ",
        _ => "",
    };

    /// <summary>What the player may know about an item, on a few short lines.</summary>
    /// <param name="perks">Of the goblin who carries it.</param>
    /// <param name="hasHands">That goblin fights with weapons and shields.</param>
    public string Label(ItemInstance item, GoblinPerks perks, bool hasHands)
    {
        var def = data.Def(item);
        var lines = new List<string> { data.Name(item), $"{data.Worth(item)} gold, {CurseRules.WeightKg(def, item):0.##} kg" };
        if (Use(item.DefId) is { } use)
        {
            lines.Add(use.Does);
        }

        if (hasHands && InHand(item.DefId) is { } held)
        {
            lines.Add(held.Does);
        }

        if (item.DefId == SupplyIds.PryBar)
        {
            lines.Add($"{data.Tuning.Value("hidden.pryBar.uses") - item.Used:0} uses left");
        }

        if (def.Clink > 0)
        {
            lines.Add(item.Wrap is null ? $"Clinks ({def.Clink})" : "Wrapped");
        }

        if (def.SharpBorderPenalty is > 0)
        {
            lines.Add("Sharp");
        }

        if (data.IsCursed(item))
        {
            lines.AddRange(def.Curse!.Effects.Select(effect => $"Cursed: {Tell(effect, perks)}"));
            if (item.CurseState is { AsleepSeconds: > 0 } asleep)
            {
                lines.Add($"The curse sleeps, {Math.Ceiling(asleep.AsleepSeconds)} s");
            }
        }

        if (HidesBonus(item))
        {
            lines.Add("Hidden bonus");
        }

        return string.Join('\n', lines);
    }

    public static bool HidesBonus(ItemInstance item) => item is { AffixTier: not null, Identified: false };

    private (string, string) Cuts(string key) =>
        ($"In hand: parries cut for {N(key)}", $"In your hand, every parry also cuts the hero for {N(key)} damage.");

    private string N(string key) => $"{data.Tuning.Value(key):0.#}";

    private string P(string key) => $"{data.Tuning.Value(key):0%}";

    private string Faster(string key) => $"{data.Tuning.Value(key) - 1:0%}";

    private static string Tell(CurseEffect effect, GoblinPerks perks) => effect switch
    {
        WeightGrowthCurseEffect grow => $"gains {grow.KgPerMinute * perks.CursePace:0.##} kg a minute, up to {grow.MaxKg:0.#} kg",
        NoisePulseCurseEffect pulse => $"rattles every {pulse.EverySeconds / perks.CursePace:0} s",
        HpOnGridMoveCurseEffect bite => $"bites for {perks.CurseDamage(bite.Damage)} health when you move it",
        HpDrainCurseEffect drain => $"takes {perks.CurseDamage(drain.Damage)} health every {drain.EverySeconds / perks.CursePace:0} s",
        RequireUiFlipCurseEffect flip => $"flip it with R every {flip.EverySeconds / perks.CursePace:0} s, or lose {perks.CurseDamage(flip.FailDamage)} health",
        GridLockCurseEffect => "can't be moved or dropped",
        VentLockCurseEffect => "keeps you out of vents",
        AudioParanoiaCurseEffect => "shows false warnings",
        GoldDrainCurseEffect eat => $"eats {eat.GpPerMinute * perks.CursePace:0.#} gold a minute from a coin pouch beside it, and gains {eat.ResaleBonusPerMeal} in worth",
        RevealToFactionCurseEffect => "skeletons attack on sight",
        TorchSnubCurseEffect => "puts out hero torches near you",
        SpecialCurseEffect { Hook: "curse:heavy-conscience" } => "heavier than it looks",
        SpecialCurseEffect { Hook: "curse:one-shot-wail" } => "screams once when you take it",
        SpecialCurseEffect { Hook: "curse:noise-on-action" } => "wails when you sprint",
        _ => "something is wrong with it",
    };
}
