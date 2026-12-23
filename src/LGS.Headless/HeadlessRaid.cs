using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.ProcGen;
using LGS.StashRaid;

namespace LGS.Headless;

/// <summary>Plays one whole raid with no screen.</summary>
public sealed class HeadlessRaid : HeadlessStage
{
    /// <summary>Plays on from the raid under way in a game, which may be a loaded one.</summary>
    public HeadlessRaid(CatalogBundle catalog, Tuning tuning, Campaign campaign)
        : base(campaign)
    {
        Play = new RaidPlay(campaign, catalog, tuning);
        Raid = campaign.Raid ?? throw new ArgumentException("This raid is over already.", nameof(campaign));
        Goblin = Raid.Defender.Goblin;
        Floor = Burrow.FloorFor(Raid.Seed);
    }

    public override GoblinVariantId Goblin { get; }

    public override RunFloor Floor { get; }

    /// <summary>The raid being played. Change it only through <see cref="HeadlessStage.Do"/>.</summary>
    public override RaidPlay Play { get; }

    public Raid Raid { get; }

    /// <summary>The goblin and its sack, also after the end.</summary>
    public override Run Trip => Raid.Defender;

    /// <summary>Null until the raid is over.</summary>
    public RaidResult? Result => Play.Result;

    public override bool IsOver => Result is not null;

    private protected override void Step(GoblinInput input) => Play.Step(TickSeconds, input);

    /// <summary>A goblin that is out can only watch.</summary>
    private protected override bool Act(PlayerAction action) => !Play.GoblinIsOut && action switch
    {
        PullRope => Play.PullRope(),
        SetTrap set => Play.SetTrap(set.Kind, set.WithGold) == TrapResult.OK,
        _ => base.Act(action),
    };
}
