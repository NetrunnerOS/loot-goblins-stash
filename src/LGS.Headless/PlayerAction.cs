using System.Text.Json.Serialization;
using LGS.Core.Rules;
using LGS.Goblins;

namespace LGS.Headless;

/// <summary>One thing a player does in a run. A list of these replays the run exactly.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "do")]
[JsonDerivedType(typeof(Go), "go")]
[JsonDerivedType(typeof(PickUp), "pickUp")]
[JsonDerivedType(typeof(PickUpOnto), "pickUpOnto")]
[JsonDerivedType(typeof(Drop), "drop")]
[JsonDerivedType(typeof(OpenPassage), "open")]
[JsonDerivedType(typeof(MendSack), "mend")]
[JsonDerivedType(typeof(Stab), "stab")]
[JsonDerivedType(typeof(CallDumbwaiter), "call")]
[JsonDerivedType(typeof(Leave), "leave")]
public abstract record PlayerAction;

/// <summary>Holds the same direction and stance for some ticks. 0, 0 waits. The only action that takes time.</summary>
public sealed record Go(double X, double Y, Stance Stance, int Ticks) : PlayerAction
{
    public static Go Wait(int ticks) => new(0, 0, Stance.STILL, ticks);
}

public sealed record PickUp(string Item, SackArea Area, int X, int Y, int Rotation) : PlayerAction;

public sealed record PickUpOnto(string Item, string Into) : PlayerAction;

public sealed record Drop(string Item) : PlayerAction;

public sealed record OpenPassage(OpeningMethod Method) : PlayerAction;

public sealed record MendSack : PlayerAction;

public sealed record Stab : PlayerAction;

public sealed record CallDumbwaiter : PlayerAction;

public sealed record Leave(FloorExit Exit) : PlayerAction;
