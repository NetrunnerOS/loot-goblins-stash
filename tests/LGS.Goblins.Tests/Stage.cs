using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins.Tests;

/// <summary>
/// Scenes on the small floor. Room 0 is at x 0 to 20 m, room 1 at 60 to 80 m, a corridor joins them at y 8 to 12 m,
/// and the squad starts in the middle of room 1. The goblin starts at (9, 9).
/// </summary>
internal static class Stage
{
    /// <summary>Where the monsters of <see cref="Floor"/> stand.</summary>
    public static readonly WorldPoint Post = new(17, 17);

    /// <summary>In the corridor between the rooms.</summary>
    public static readonly WorldPoint Corridor = new(40, 10);

    /// <summary>
    /// The goblin stands in the corridor at (40, 10), and hunting heroes come at it from x 44, 45, 46 and 47.
    /// </summary>
    public static FloorPlay Hunted(params string[] carried) => Load(Samples.Floor(), Corridor, Hunters(4), carried).Play;

    /// <summary>The heroes stand in line in the second room, hurt, the first of them in the middle.</summary>
    public static FloorPlay AtTheEnd(RunFloor floor, WorldPoint goblin, HeroState activity, params string[] carried) =>
        Load(floor, goblin, Line(activity), carried).Play;

    /// <summary>They come at a goblin in the corridor, the first from this far away, each other one a metre behind.</summary>
    public static SquadSnapshot Hunters(double metres) => new(1, 60, [.. Enum.GetValues<HeroClassId>().Select((id, i) =>
        new HeroSnapshot(id, 50, new WorldPoint(Corridor.X + metres + i, Corridor.Y), 180, 100)
        {
            Alert = HeroState.GOBLIN_HUNT, LastKnown = Corridor,
        })])
    {
        NextRoom = 1,
    };

    /// <summary>They stand at x 70, 68, 66 and 64, and look away from the corridor.</summary>
    public static SquadSnapshot Line(HeroState activity = HeroState.DELVE) => new(1, 60, [.. Enum.GetValues<HeroClassId>().Select((id, i) =>
        new HeroSnapshot(id, 10, new WorldPoint(70 - (2 * i), 10), 0, 0) { OnRoute = 60 - (2 * i) })])
    {
        Activity = activity, NextRoom = 1,
    };

    public static (Campaign Campaign, FloorPlay Play) Load(RunFloor floor, WorldPoint goblin, SquadSnapshot squad, params string[] carried) =>
        Load(floor, new FloorState([squad], new HuntedGoblin(goblin, new Stamina(100, 5, false))), carried);

    public static (Campaign Campaign, FloorPlay Play) Load(RunFloor floor, FloorState state, params string[] carried)
    {
        var (campaign, _) = Start(floor, carried);
        campaign.Run!.KeepFloor(state);
        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }

    /// <summary>The same scene after saving and loading.</summary>
    public static (Campaign Campaign, FloorPlay Play) Reload(Campaign campaign, RunFloor floor)
    {
        var loaded = new Campaign(campaign.ToState(), Samples.Catalog, Samples.Balance);
        return (loaded, new FloorPlay(loaded, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }

    public static void Flee(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, new GoblinInput(-1, 0, Stance.WALK));
        }
    }

    public static void Wait(FloorPlay play, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds / Samples.Tick); i++)
        {
            play.Step(Samples.Tick, GoblinInput.Wait);
        }
    }

    public static void Go(FloorPlay play, double x, double y, Stance stance = Stance.WALK)
    {
        for (var i = 0; i < 1000; i++)
        {
            var from = play.Goblin.Position;
            if (from.DistanceTo(new WorldPoint(x, y)) < 0.3)
            {
                return;
            }

            play.Step(Samples.Tick / 2, new GoblinInput(x - from.X, y - from.Y, stance));
        }

        Assert.Fail($"Cannot get to ({x}, {y}).");
    }

    /// <summary>One group of monsters at (17, 17) for each name.</summary>
    public static RunFloor Floor(params DenizenId[] ids) => Floor(0, new GridPoint(8, 8), ids);

    public static RunFloor Floor(int room, GridPoint tile, params DenizenId[] ids)
    {
        var floor = Samples.Floor();
        return floor with
        {
            Population = floor.Population with { Denizens = [.. ids.Select(id => new PlacedDenizen(id, room, tile))] },
        };
    }

    public static (Campaign Campaign, FloorPlay Play) Start(params string[] carried) => Start(Samples.Floor(), carried);

    public static (Campaign Campaign, FloorPlay Play) Start(RunFloor floor, params string[] carried)
    {
        var campaign = new Campaign(Samples.Catalog, Samples.Balance);
        var run = campaign.StartRun(GoblinVariantId.SNEAK, 1, floor.Dungeon.Seed);
        for (var i = 0; i < carried.Length; i++)
        {
            var item = new ItemInstance($"c{i}", carried[i]);
            var place = run.Sack.FindPlace(item)!;
            Assert.Equal(SackResult.OK, run.Take(item, place.Area, place.Origin, place.Rotation));
        }

        return (campaign, new FloorPlay(campaign, floor, Samples.Catalog, Samples.Balance, new TaxStatus()));
    }
}
