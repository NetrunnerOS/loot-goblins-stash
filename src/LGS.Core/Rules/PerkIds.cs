using LGS.Core.Model;

namespace LGS.Core.Rules;

/// <summary>Perks that the rules ask for by name, because their data does not say what they do.</summary>
public static class PerkIds
{
    public const int VelvetFingers = 2;
    public const int SnuffDart = 5;
    public const int PackRatGeometry = 8;
    public const int ShoulderCharge = 10;
    public const int GreedMomentum = 12;
    public const int VolatileRecycling = 15;
    public const int BribeStew = 16;
    public const int VentGremlin = 20;
    public const int DumbwaiterOverdrive = 22;
    public const int VulturesNose = 23;
    public const int BarnabysChum = 24;
    public const int PlayPossum = 25;
    public const int TaxDodger = 26;
    public const int CurseCallous = 27;
    public const int BloodInTheWater = 28;

    /// <summary>These do nothing yet, because what they act on is not in the game. Take a perk off when it works.</summary>
    private static readonly int[] Later = [4, 6, 14, 17, 18, 21];

    public static bool IsForSale(PerkDef perk) => perk.Unlock.Kind == PerkUnlockKind.XP && !Later.Contains(perk.Id);
}
