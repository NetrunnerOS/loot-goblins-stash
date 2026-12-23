using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>One thing the E key can do from where the goblin stands.</summary>
/// <param name="Key">Tells options apart while the list is made anew every step.</param>
/// <param name="Loot">The item it picks up, or null.</param>
/// <param name="Action">Null for Barnaby, whose shop is a panel.</param>
public sealed record Option(string Key, string Text, ItemInstance? Loot, PlayerAction? Action);

/// <summary>Works out what the goblin can do here, nearest loot first.</summary>
public sealed class Reach(GameData data, HeadlessRun run)
{
    public IReadOnlyList<Option> Options()
    {
        var goblin = run.Play.Goblin;
        var options = goblin.LootInReach
            .OrderBy(loot => goblin.Position.DistanceTo(WorldPoint.MiddleOf(loot.Tile)))
            .Select(loot => new Option(loot.Item.InstanceId, TakeText(loot), loot.Item, null))
            .ToList();

        // First, because the moment passes and the loot on the floor stays.
        if (run.Play.Tricks.StealTarget is { } hero)
        {
            options.Insert(0, new Option("steal", $"steal from the {hero.Def.DisplayName}", null, new Steal()));
        }

        options.AddRange(goblin.WaysToOpen().Select(way => new Option(way.ToString(), way switch
        {
            OpeningMethod.SMASH => "smash the cracked wall (loud)",
            OpeningMethod.PRY_BAR => "force the bolted door with the Pry-Bar",
            OpeningMethod.ACID => "melt the bolted door (uses up the acid)",
            _ => "force the bolted door",
        }, null, new OpenPassage(way))));

        if (run.Play.Shop is not null)
        {
            options.Add(new Option("barnaby", "trade with Barnaby", null, null));
        }

        if (goblin.CanLeave(FloorExit.DOWN))
        {
            options.Add(new Option("down", $"go down to Floor {run.Campaign.Run!.Floor + 1}", null, new Leave(FloorExit.DOWN)));
        }

        if (goblin.CanLeave(FloorExit.HOME))
        {
            options.Add(new Option("home", "ride the dumbwaiter home", null, new Leave(FloorExit.HOME)));
        }
        else if (!goblin.DumbwaiterCalled && goblin.InReach(run.Floor.Population.WayHome.Tile))
        {
            options.Add(new Option("call", "call the dumbwaiter (rings a bell)", null, new CallDumbwaiter()));
        }

        return options;
    }

    private string TakeText(LootOnFloor loot)
    {
        var seconds = run.Play.Goblin.SecondsToTake(loot);
        return seconds > data.Tuning.Value("loot.pickUpSeconds")
            ? $"pull {data.Name(loot.Item)} off the body ({seconds:0.#} s)"
            : $"pick up {data.Name(loot.Item)}";
    }

    /// <summary>Onto a stack with room if there is one, otherwise into the first free place. Null when the sack is full.</summary>
    public PlayerAction? PickUp(ItemInstance loot)
    {
        var sack = run.Campaign.Run!.Sack;
        if (sack.FindStack(loot) is { } stack)
        {
            return new PickUpOnto(loot.InstanceId, stack.Instance.InstanceId);
        }

        return sack.FindPlace(loot) is { } place
            ? new PickUp(loot.InstanceId, place.Area, place.Origin.X, place.Origin.Y, place.Rotation)
            : null;
    }
}
