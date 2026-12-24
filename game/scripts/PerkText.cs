using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>
/// What a perk does, in words for the player: one short line for the list, and the details for its hint and its tip. The
/// numbers come from the game's own data.
/// </summary>
public sealed class PerkText(CatalogBundle catalog, Tuning tuning)
{
    /// <summary>One line for the list.</summary>
    public string Short(PerkDef perk) => perk.Id switch
    {
        1 => $"Sneaks {More(Effect<MoveSpeedMultiplierEffect>(perk).Value)} faster and strips bodies in {Less(Effect<StripTimeMultiplierEffect>(perk).Value)} less time",
        PerkIds.VelvetFingers => "E: steal from a resting or fighting hero",
        3 => "Sit still in the dark and be noticed much slower",
        PerkIds.SnuffDart => $"F: put out the Mage's light for {Of("perk.dart.lightOutSeconds")} s",
        7 => $"{Goblin(perk).SafeLoadKg:0.#} kg safe load and a {Size(Goblin(perk).SackGrid)} sack",
        PerkIds.PackRatGeometry => $"Metal next to cloth weighs {Less(tuning.Value("perk.packRat.weightMult"))} less",
        9 => "A tougher sack that tears later",
        PerkIds.ShoulderCharge => "Sprint into a hero with a full load to knock them down",
        11 => $"A secret pocket of {Size(Pocket(perk))}",
        PerkIds.GreedMomentum => "Faster with every 100 gold in the sack",
        13 => $"{catalog.GoblinVariants[GoblinVariantId.ALCHEMIST].ReagentSlots} silent slots for potions",
        PerkIds.VolatileRecycling => "C: crush something shattered into dust that slows heroes",
        PerkIds.BribeStew => "Ribs and a Cave-Shroom make orcs guard twice as long",
        19 => "Forces bolted doors bare-handed and catches its breath faster",
        PerkIds.VentGremlin => $"{More(tuning.Value("perk.vent.speedMult"))} faster in vents, with a peek into the room behind",
        PerkIds.DumbwaiterOverdrive => "The dumbwaiter comes fast and quietly",
        PerkIds.VulturesNose => "Smell bodies and their loot through walls",
        PerkIds.BarnabysChum => "Barnaby sells more and pays more",
        PerkIds.PlayPossum => "X: play dead, and heroes walk past",
        PerkIds.TaxDodger => $"{tuning.Value("valuation.tax.rateWithTaxDodger"):0%} tax instead of {tuning.Value("valuation.tax.baseRate"):0%}",
        PerkIds.CurseCallous => "Curses act and hurt half as much",
        PerkIds.BloodInTheWater => "When a hero falls, sprint without a sound",
        29 => $"{Goblin(perk).HpMax} health. Space: knock out a hero, or parry",
        _ => Of(perk),
    };

    /// <summary>All there is to know about it, with *stars* around keys.</summary>
    public string Of(PerkDef perk) => perk.Id switch
    {
        1 => $"Crouching is {More(Effect<MoveSpeedMultiplierEffect>(perk).Value)} faster, and stripping bodies takes " +
            $"{Less(Effect<StripTimeMultiplierEffect>(perk).Value)} less time.",
        PerkIds.VelvetFingers =>
            $"Next to a hero who is resting or fighting monsters, press *E*: in {Of("perk.velvet.seconds")} s you steal the most valuable " +
            $"thing they carry. Their suspicion has to be below {Of("perk.velvet.maxMeter")}. Works once per hero on each floor.",
        3 => $"While you crouch without moving, outside bright light, heroes notice you {Less(Effect<VisionDetectionMultiplierEffect>(perk).Value)} slower.",
        PerkIds.SnuffDart =>
            $"*F*: a silent pebble puts out the Mage's light from up to {Of("perk.dart.rangeM")} m away, for {Of("perk.dart.lightOutSeconds")} s. " +
            $"Ready again after {Of("perk.dart.cooldownSeconds")} s.",
        7 => $"Carries {Goblin(perk).SafeLoadKg:0.#} kg safely, in a sack of {Size(Goblin(perk).SackGrid)} squares.",
        PerkIds.PackRatGeometry =>
            $"Metal packed next to cloth weighs {Less(tuning.Value("perk.packRat.weightMult"))} less. " +
            "Metal is every weapon, armour or treasure that clinks. More cloth beside it does not help more.",
        9 => $"The sack starts each trip at {Effect<SetMaxSackDurabilityEffect>(perk).Value:0%} instead of 100%, " +
            $"and only tears above {Effect<ShiftTearThresholdEffect>(perk).ToL:0%} of the safe load instead of {tuning.Value("seamTear.baseThresholdL"):0%}.",
        PerkIds.ShoulderCharge =>
            $"With the safe load or more on your back, sprint for {Of("perk.charge.sprintSeconds")} s and run into a hero. They go down for " +
            $"{Of("perk.charge.downSeconds")} s and drop their most valuable loot, then they hunt you. Not the Vanguard. " +
            $"Ready again after {Of("perk.charge.cooldownSeconds")} s.",
        11 => $"The secret pocket grows to {Size(Pocket(perk))} squares. What is in it is safe even if you are caught.",
        PerkIds.GreedMomentum =>
            $"{tuning.Value("perk.greed.speedPer100GP"):0.#%} faster for every 100 gold of loot in the sack, after tax. At most {tuning.Value("perk.greed.speedMax"):0.#%}.",
        13 => $"{catalog.GoblinVariants[GoblinVariantId.ALCHEMIST].ReagentSlots} extra slots for potions and flasks. " +
            "They make no noise there, but they weigh the same and are lost if you are caught.",
        PerkIds.VolatileRecycling =>
            $"*C*: crush something shattered into dust, which takes {Of("perk.dust.crushSeconds")} s. The dust lies there for {Of("perk.dust.lastsSeconds")} s, " +
            $"and heroes who cross it are {Less(tuning.Value("perk.dust.speedMult"))} slower for {Of("perk.dust.slowSeconds")} s.",
        PerkIds.BribeStew => Stew(),
        19 => "Forces bolted doors without the Pry-Bar and gets its breath back faster.",
        PerkIds.VentGremlin =>
            $"{More(tuning.Value("perk.vent.speedMult"))} faster in vents. From the last {Of("perk.vent.peekTiles")} tiles before a grate you see the whole room behind it.",
        PerkIds.DumbwaiterOverdrive =>
            $"The dumbwaiter comes after {Of("perk.overdrive.callSeconds")} s instead of {Of("exit.callSeconds")}, and its bell is heard " +
            $"{tuning.Value("exit.bellM") * tuning.Value("perk.overdrive.bellMult"):0.#} m away instead of {Of("exit.bellM")}.",
        PerkIds.VulturesNose =>
            $"You smell bodies up to {Of("perk.nose.rangeM")} m away, through walls. The colour tells how good the loot beside them is.",
        PerkIds.BarnabysChum =>
            $"Barnaby has {Of("perk.chum.extraStock")} more thing for sale and gives {More(tuning.Value("perk.chum.creditMult"))} more credit for cursed items.",
        PerkIds.PlayPossum =>
            $"*X*: play dead for as long as you lie still, and heroes walk past you. It doesn't fool a hero who already hunts you, or a Rogue within " +
            $"{Of("perk.possum.rogueM")} m. Ready again after {Of("perk.possum.cooldownSeconds")} s.",
        PerkIds.TaxDodger =>
            $"You pay {tuning.Value("valuation.tax.rateWithTaxDodger"):0%} tax instead of {tuning.Value("valuation.tax.baseRate"):0%}. " +
            "For sales at home, the goblin that came home last has to have it equipped.",
        PerkIds.CurseCallous =>
            "Curses act half as often and take half the health, but never less than 1.",
        PerkIds.BloodInTheWater =>
            $"When a hero falls anywhere on the floor, you sprint without a sound and strip bodies {More(tuning.Value("perk.blood.stripSpeedMult"))} faster for " +
            $"{Of("perk.blood.seconds")} s.",
        29 => $"Carries {Goblin(perk).SafeLoadKg:0.#} kg safely and has {Goblin(perk).HpMax} health. *Space* knocks out a hero who isn't after you, " +
            "or parries one who is. Holds a weapon and a shield, but doesn't fit into vents.",
        _ => "Coming later.",
    };

    private string Stew()
    {
        var orcs = catalog.Denizens[DenizenId.ORC_BRUISER].Bribe;
        return $"Orcs you pay with ribs and a Cave-Shroom guard a room for {orcs.GuardSecondsBoosted:0} s instead of {orcs.GuardSeconds:0}. Both are used up.";
    }

    private string Of(string key) => $"{tuning.Value(key):0.#}";

    private static string More(double mult) => $"{mult - 1:0%}";

    private static string Less(double mult) => $"{1 - mult:0%}";

    private static string Size(GridFootprint grid) => $"{grid.Width} x {grid.Height}";

    private static GridFootprint Pocket(PerkDef perk)
    {
        var pocket = Effect<SecretPocketGridEffect>(perk);
        return new GridFootprint(pocket.Cols, pocket.Rows);
    }

    private GoblinVariantDef Goblin(PerkDef perk) => catalog.GoblinVariants.Values.First(goblin => goblin.InnatePerkId == perk.Id);

    private static T Effect<T>(PerkDef perk)
        where T : PerkEffect => perk.Effects.OfType<T>().First();
}
