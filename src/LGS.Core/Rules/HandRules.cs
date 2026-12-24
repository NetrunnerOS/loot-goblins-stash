using LGS.Core.Data;
using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>What the Hobgoblin's two moves do with what he holds now.</summary>
/// <param name="KnockOutSeconds">How long a hero he knocks out stays down.</param>
/// <param name="FellsVanguard">He can knock out heroes who never lose their footing too.</param>
/// <param name="ParryWindowSeconds">How long before a blow lands he can ward it off.</param>
/// <param name="CutDamage">What a hero whose blow he parries loses.</param>
/// <param name="StopsBolts">He can ward off the Mage's bolts too.</param>
/// <param name="BoltDamage">What the Mage loses when a bolt flies back.</param>
public sealed record HandGear(
    double KnockOutSeconds, bool FellsVanguard, double ParryWindowSeconds, int CutDamage, bool StopsBolts, int BoltDamage);

/// <summary>PROPOSED: what each weapon and shield does in the Hobgoblin's hands. Empty hands can do both moves.</summary>
public sealed class HandRules(Tuning tuning)
{
    public HandGear Gear(Sack sack)
    {
        var weapon = Held(SackArea.WEAPON_HAND);
        var shield = Held(SackArea.SHIELD_HAND);
        return new HandGear(
            tuning.Value(weapon switch
            {
                GearIds.SunMace => "gear.sunMace.knockOutSeconds",
                GearIds.SapCudgel => "gear.sapCudgel.knockOutSeconds",
                _ => "knockOut.seconds",
            }),
            weapon == GearIds.SapCudgel,
            tuning.Value(shield switch
            {
                GearIds.OakBuckler => "gear.oakBuckler.parrySeconds",
                GearIds.MithrilBuckler => "gear.mithrilBuckler.parrySeconds",
                _ => "parry.windowSeconds",
            }),
            weapon switch
            {
                GearIds.RogueDagger => Damage("gear.rogueDagger.cutDamage"),
                GearIds.Shortsword => Damage("gear.shortsword.cutDamage"),
                TreasureIds.PairedStilettos => Damage("gear.stilettos.cutDamage"),
                TreasureIds.SilveredRapier => Damage("gear.rapier.cutDamage"),
                _ => 0,
            },
            shield is not null,
            shield == GearIds.MithrilBuckler ? Damage("gear.mithrilBuckler.boltDamage") : 0);

        string? Held(SackArea hand) => sack.ItemsIn(hand).FirstOrDefault()?.Def.Id;

        int Damage(string key) => (int)tuning.Value(key);
    }
}
