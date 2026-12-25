using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.StashRaid;

namespace LGS.Game;

/// <summary>One thing the E key can do from where the goblin stands.</summary>
/// <param name="Key">Tells options apart while the list is made anew every step.</param>
/// <param name="Loot">The item it picks up, or null.</param>
/// <param name="Action">Null for what has a panel: Barnaby's shop, and the basket for the dumbwaiter.</param>
public sealed record Option(string Key, string Text, ItemInstance? Loot, PlayerAction? Action);

/// <summary>Works out what the goblin can do from where it stands.</summary>
public abstract class Reach(GameData data, HeadlessStage stage)
{
    /// <summary>What the E key offers, the most likely first.</summary>
    public abstract IReadOnlyList<Option> Options();

    /// <summary>Onto a stack with room if there is one, otherwise into the first free place. Null when the sack is full.</summary>
    public PlayerAction? PickUp(ItemInstance loot)
    {
        var sack = stage.Trip!.Sack;
        if (sack.FindStack(loot) is { } stack)
        {
            return new PickUpOnto(loot.InstanceId, stack.Instance.InstanceId);
        }

        return sack.FindPlace(loot) is { } place
            ? new PickUp(loot.InstanceId, place.Area, place.Origin.X, place.Origin.Y, place.Rotation)
            : null;
    }

    /// <summary>Heroes to rob, and then loot, the nearest first.</summary>
    protected List<Option> Taking()
    {
        var goblin = stage.Play.Goblin;
        var options = goblin.LootInReach
            .OrderBy(loot => goblin.Position.DistanceTo(WorldPoint.MiddleOf(loot.Tile)))
            .Select(loot => new Option(loot.Item.InstanceId, TakeText(loot), loot.Item, null))
            .ToList();

        // First, because the moment passes and the loot on the floor stays.
        if (stage.Play.Tricks.StealTarget is { } hero)
        {
            options.Insert(0, new Option("steal", $"{(hero.KnockedOut ? "rob" : "steal from")} the {hero.Def.DisplayName}", null, new Steal()));
        }

        return options;
    }

    private string TakeText(LootOnFloor loot)
    {
        var seconds = stage.Play.Goblin.SecondsToTake(loot);
        return seconds > data.Tuning.Value("loot.pickUpSeconds")
            ? $"strip {data.Name(loot.Item)} ({seconds:0.#} s)"
            : $"pick up {data.Name(loot.Item)}";
    }
}

/// <summary>Loot, passages, Barnaby and the ways out of a floor.</summary>
public sealed class RunReach(GameData data, HeadlessRun run) : Reach(data, run)
{
    /// <summary>The option that sends loot home without the goblin.</summary>
    public const string Basket = "basket";

    public override IReadOnlyList<Option> Options()
    {
        var goblin = run.Play.Goblin;
        var options = Taking();
        options.AddRange(goblin.WaysToOpen().Select(way => new Option(way.ToString(), way switch
        {
            OpeningMethod.SMASH => "smash the wall (loud)",
            OpeningMethod.PRY_BAR => "force the door with the Pry-Bar",
            OpeningMethod.ACID => "melt the door with acid",
            _ => "force the door",
        }, null, new OpenPassage(way))));

        if (run.Play.Shop is not null)
        {
            options.Add(new Option("barnaby", "trade with Barnaby", null, null));
        }

        if (goblin.CanLeave(FloorExit.DOWN))
        {
            options.Add(new Option("down", $"go down to Floor {run.Trip!.Floor + 1}", null, new Leave(FloorExit.DOWN)));
        }

        if (goblin.CanLeave(FloorExit.HOME))
        {
            options.Add(new Option("home", "go home", null, new Leave(FloorExit.HOME)));
        }
        else if (run.Floor.HasWayHome && !goblin.DumbwaiterCalled && goblin.InReach(run.Floor.Population.WayHome.Tile))
        {
            options.Add(new Option("call", "call the dumbwaiter", null, new CallDumbwaiter()));
        }

        if (goblin.CanSendBasket)
        {
            options.Add(new Option(Basket, "send loot home without you", null, null));
        }

        return options;
    }
}

/// <summary>Ropes, empty trap places, and loot on the floor of the burrow.</summary>
public sealed class RaidReach(GameData data, HeadlessRaid raid) : Reach(data, raid)
{
    private static readonly RaidTrapKind[] Kinds = Enum.GetValues<RaidTrapKind>();

    private readonly TrapText _text = new(data);

    public override IReadOnlyList<Option> Options()
    {
        if (raid.IsOver || raid.Play.GoblinIsOut)
        {
            return [];
        }

        var play = raid.Play;
        if (play.AtRope is not { } place)
        {
            return Taking();
        }

        if (play.Fight.Traps[place.Index] is { } trap)
        {
            var caught = play.InTrap(place).Count;
            return RaidRules.HasRope(trap.Kind)
                ? [new Option("pull", $"pull the rope: {TrapText.Name(trap.Kind)} ({caught} of them on it)", null, new PullRope())]
                : [];
        }

        return
        [
            .. from kind in Kinds
               from withGold in Ways(place, kind)
               select new Option(
                   $"set {kind} {withGold}",
                   $"set {TrapText.Name(kind)}: {_text.Cost(kind, withGold ? raid.Campaign.TrapGold : null)}",
                   null,
                   new SetTrap(kind, withGold)),
        ];
    }

    /// <summary>With the trap's part if there is one, and otherwise with gold. A Fool's Jackpot can be worth paying for.</summary>
    private IEnumerable<bool> Ways(TrapPlace place, RaidTrapKind kind)
    {
        var part = raid.Play.CanSet(place, kind) == TrapResult.OK;
        var gold = raid.Play.CanSet(place, kind, withGold: true) == TrapResult.OK;
        return kind == RaidTrapKind.FOOLS_JACKPOT
            ? new[] { true, false }.Where(way => way ? gold : part)
            : part ? [false] : gold ? [true] : [];
    }
}
