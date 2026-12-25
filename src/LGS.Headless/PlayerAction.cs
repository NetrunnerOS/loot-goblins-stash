using System.Text.Json.Serialization;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;

namespace LGS.Headless;

/// <summary>One thing a player does in a run or a raid. A list of these replays it exactly.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "do")]
[JsonDerivedType(typeof(Go), "go")]
[JsonDerivedType(typeof(PickUp), "pickUp")]
[JsonDerivedType(typeof(PickUpOnto), "pickUpOnto")]
[JsonDerivedType(typeof(Drop), "drop")]
[JsonDerivedType(typeof(Rearrange), "rearrange")]
[JsonDerivedType(typeof(Flip), "flip")]
[JsonDerivedType(typeof(Merge), "merge")]
[JsonDerivedType(typeof(OpenPassage), "open")]
[JsonDerivedType(typeof(MendSack), "mend")]
[JsonDerivedType(typeof(Consume), "consume")]
[JsonDerivedType(typeof(Use), "use")]
[JsonDerivedType(typeof(UseOn), "useOn")]
[JsonDerivedType(typeof(Stab), "stab")]
[JsonDerivedType(typeof(Strike), "strike")]
[JsonDerivedType(typeof(Steal), "steal")]
[JsonDerivedType(typeof(SnuffLight), "snuff")]
[JsonDerivedType(typeof(PlayDead), "playDead")]
[JsonDerivedType(typeof(Crush), "crush")]
[JsonDerivedType(typeof(CallDumbwaiter), "call")]
[JsonDerivedType(typeof(CastHex), "hex")]
[JsonDerivedType(typeof(Bribe), "bribe")]
[JsonDerivedType(typeof(SellTo), "sellTo")]
[JsonDerivedType(typeof(SellCursed), "sell")]
[JsonDerivedType(typeof(Buy), "buy")]
[JsonDerivedType(typeof(MendAtBarnaby), "mendAtBarnaby")]
[JsonDerivedType(typeof(Appraise), "appraise")]
[JsonDerivedType(typeof(GiveJerky), "giveJerky")]
[JsonDerivedType(typeof(Leave), "leave")]
[JsonDerivedType(typeof(PickTrick), "pickTrick")]
[JsonDerivedType(typeof(TakeWay), "takeWay")]
[JsonDerivedType(typeof(ThrowJunk), "throwJunk")]
[JsonDerivedType(typeof(ThrowVoice), "throwVoice")]
[JsonDerivedType(typeof(SendBasket), "sendBasket")]
[JsonDerivedType(typeof(PullRope), "pull")]
[JsonDerivedType(typeof(SetTrap), "setTrap")]
public abstract record PlayerAction;

/// <summary>Holds the same direction and stance for some ticks. 0, 0 waits. The only action that takes time.</summary>
public sealed record Go(double X, double Y, Stance Stance, int Ticks) : PlayerAction
{
    public static Go Wait(int ticks) => new(0, 0, Stance.STILL, ticks);
}

public sealed record PickUp(string Item, SackArea Area, int X, int Y, int Rotation) : PlayerAction;

public sealed record PickUpOnto(string Item, string Into) : PlayerAction;

public sealed record Drop(string Item) : PlayerAction;

/// <summary>Moves or turns an item inside the sack.</summary>
public sealed record Rearrange(string Item, SackArea Area, int X, int Y, int Rotation) : PlayerAction;

/// <summary>Turns an item in the sack upside down where it lies.</summary>
public sealed record Flip(string Item) : PlayerAction;

/// <summary>Joins two stacks inside the sack.</summary>
public sealed record Merge(string From, string Into) : PlayerAction;

public sealed record OpenPassage(OpeningMethod Method) : PlayerAction;

public sealed record MendSack : PlayerAction;

/// <summary>Eats or drinks something from the sack.</summary>
public sealed record Consume(string Item) : PlayerAction;

/// <summary>Throws something from the sack at a spot, lays it at the goblin's feet, or uses it where the goblin stands.</summary>
public sealed record Use(string Item, double X, double Y) : PlayerAction;

/// <summary>Uses a wrap or Holy Water on another item in the sack.</summary>
public sealed record UseOn(string Item, string Target) : PlayerAction;

/// <summary>Breaks an Effigy Hex over the nearest squad.</summary>
public sealed record CastHex(string Item, HexKind Kind) : PlayerAction;

public sealed record Stab : PlayerAction;

/// <summary>The Hobgoblin knocks someone out or parries, whatever <see cref="HobgoblinMoves.Check"/> says.</summary>
public sealed record Strike : PlayerAction;

/// <summary>Picks the pocket of the nearest busy hero, or robs one who is knocked out.</summary>
public sealed record Steal : PlayerAction;

/// <summary>Puts out the nearest hero's light with a pebble.</summary>
public sealed record SnuffLight : PlayerAction;

public sealed record PlayDead : PlayerAction;

/// <summary>Crushes something shattered into dust.</summary>
public sealed record Crush(string Item) : PlayerAction;

public sealed record CallDumbwaiter : PlayerAction;

/// <param name="Monster">Its place in <see cref="FloorPlay.Monsters"/>.</param>
/// <param name="Item">What it is paid with, or null when that is no item.</param>
/// <param name="ForItems">What the deal is for, or null when it needs no items.</param>
public sealed record Bribe(
    int Monster, MonsterDeal Deal, BribeKind Pay, string? Item = null, IReadOnlyList<string>? ForItems = null) : PlayerAction;

/// <summary>Sells something to a monster that wants it, which is not its deal for the floor.</summary>
/// <param name="Monster">Its place in <see cref="FloorPlay.Monsters"/>.</param>
public sealed record SellTo(int Monster, string Item) : PlayerAction;

public sealed record SellCursed(string Item) : PlayerAction;

public sealed record Buy(int Slot, SackArea Area, int X, int Y, int Rotation) : PlayerAction;

public sealed record MendAtBarnaby : PlayerAction;

public sealed record Appraise(string Item) : PlayerAction;

/// <summary>Gives Barnaby his jerky, for new things to buy.</summary>
public sealed record GiveJerky(string Item) : PlayerAction;

public sealed record Leave(FloorExit Exit) : PlayerAction;

/// <summary>Picks one of <see cref="Campaign.TrickOffer"/>, while <see cref="HeadlessRun.Choosing"/>.</summary>
public sealed record PickTrick(TrickId Trick) : PlayerAction;

/// <summary>Goes one of the ways in <see cref="Campaign.WayOffer"/>, while <see cref="HeadlessRun.Choosing"/>.</summary>
public sealed record TakeWay(SquadId Squad, MoodId Mood) : PlayerAction;

/// <summary>Throws anything from the sack at a spot, with the trick for it.</summary>
public sealed record ThrowJunk(string Item, double X, double Y) : PlayerAction;

/// <summary>Makes the goblin's voice come from a spot, with the trick for it.</summary>
public sealed record ThrowVoice(double X, double Y) : PlayerAction;

/// <summary>Sends loot home by the dumbwaiter without the goblin, with the trick for it.</summary>
public sealed record SendBasket(IReadOnlyList<string> Items) : PlayerAction;

/// <summary>Sets off the trap whose rope is in reach. Only in a raid.</summary>
public sealed record PullRope : PlayerAction;

/// <summary>Starts to set a trap at the rope in reach. Only in a raid.</summary>
/// <param name="WithGold">Pays gold instead of the trap's part.</param>
public sealed record SetTrap(RaidTrapKind Kind, bool WithGold) : PlayerAction;
