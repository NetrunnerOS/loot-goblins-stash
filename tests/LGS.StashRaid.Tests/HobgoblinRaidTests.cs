using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.HeroAI;

namespace LGS.StashRaid.Tests;

/// <summary>The Hobgoblin in his own burrow, in the middle of the False Vault.</summary>
public sealed class HobgoblinRaidTests
{
    private const string SapCudgel = "107";
    private static readonly WorldPoint Vault = new(54, 18);

    [Fact]
    public void AKnockedOutRaider_ScaresTheSquad_LikeOneWhoTrips()
    {
        var (campaign, raid) = Scene(hero => hero with { Position = new WorldPoint(Vault.X + 2, Vault.Y) });

        Assert.True(raid.Moves.Strike());

        Assert.True(raid.Get(HeroClassId.CLERIC).KnockedOut);
        Assert.Equal(96, raid.Fight.Morale, 6);
        Assert.Equal(96, campaign.Raid!.Fight.Morale, 6);
        raid.Step(Samples.Tick, GoblinInput.Wait);
        Assert.Equal(96, raid.Fight.Morale, 6);
        Assert.True(new RaidPlay(Load(campaign), Samples.Catalog, Samples.Balance).Get(HeroClassId.CLERIC).KnockedOut);
    }

    [Fact]
    public void AParry_ScaresNobody_ButTheKnockOutAfterItDoes()
    {
        var (campaign, raid) = Scene(hero => hero with
        {
            Position = new WorldPoint(Vault.X + 1.5, Vault.Y), FacingDegrees = 180, Meter = 100,
            Alert = HeroState.GOBLIN_HUNT, LastKnown = Vault, RaiseSeconds = 0.3,
        });

        Assert.True(raid.Moves.Strike());
        raid.WaitUntil(() => false, 0.5);
        Assert.True(raid.Get(HeroClassId.CLERIC).OffBalance);
        Assert.Equal((100.0, 165), (raid.Fight.Morale, campaign.Raid!.Defender.Hp));

        Assert.True(raid.Moves.Strike());
        Assert.Equal(96, raid.Fight.Morale, 6);
    }

    [Fact]
    public void ABag_GoesBackToTheHoard()
    {
        var (campaign, raid) = Scene(
            hero => hero with { Position = new WorldPoint(Vault.X + 2, Vault.Y) },
            fight => fight with { Loaded = [HeroClassId.CLERIC] },
            HeroState.EXTRACT);
        Assert.False(raid.Tricks.Steal());
        raid.Moves.Strike();
        Assert.Equal(98, raid.Fight.Morale, 6);

        Assert.True(raid.Tricks.Steal());
        raid.WaitUntil(() => false, 1);

        Assert.Empty(raid.Fight.Loaded);
        Assert.Empty(campaign.Raid!.Fight.Loaded);
        Assert.Null(raid.Tricks.Stolen);
        Assert.Null(raid.Tricks.StealTarget);
        Assert.Equal(RaidOutcome.TOTAL_REPEL, raid.Finish().Outcome);
    }

    [Fact]
    public void Bait_CanBeTakenBack()
    {
        var (campaign, raid) = Scene(hero => hero with
        {
            Position = new WorldPoint(Vault.X + 2, Vault.Y), Carried = [new ItemInstance("club", SapCudgel)],
        });
        raid.Moves.Strike();
        raid.Tricks.Steal();
        raid.WaitUntil(() => false, 1);

        Assert.Equal(SackArea.WEAPON_HAND, Assert.Single(campaign.Raid!.Defender.Sack.Items).Area);
    }

    [Fact]
    public void ARaiderWhoLiesInTheHoard_FillsNoBag()
    {
        var (_, raid) = Scene(
            hero => hero with
            {
                Position = new WorldPoint(84, 18), KnockedOutSeconds = 26, WasKnockedOut = true, Alert = HeroState.INVESTIGATE,
                LastKnown = new WorldPoint(84, 18), OnRoute = null,
            },
            activity: HeroState.LOOT,
            inHoard: true);
        Assert.True(raid.WaitUntil(() => raid.Fight.Loaded.Count > 0, 25));

        Assert.DoesNotContain(HeroClassId.CLERIC, raid.Fight.Loaded);
        Assert.Contains(HeroClassId.VANGUARD, raid.Fight.Loaded);
    }

    /// <summary>The Hobgoblin in the False Vault, the Cleric wherever the test puts them, and the others far away.</summary>
    private static (Campaign Campaign, RaidPlay Raid) Scene(
        Func<HeroSnapshot, HeroSnapshot> cleric,
        Func<RaidFight, RaidFight>? fight = null,
        HeroState activity = HeroState.DELVE,
        bool inHoard = false)
    {
        var campaign = Samples.Due();
        var raid = Samples.Raid(campaign, new RaidSetup(GoblinVariantId.HOBGOBLIN));
        var squad = raid.Raiders.Snapshot();
        if (inHoard)
        {
            campaign.Raid!.Defender.OpenPassage();
        }

        var spot = inHoard ? new WorldPoint(80, 18) : squad.Heroes[0].Position;
        campaign.Raid!.Keep(
            fight?.Invoke(raid.Fight) ?? raid.Fight,
            new FloorState(
                [
                    squad with
                    {
                        Activity = activity,
                        NextRoom = inHoard ? RaiderSquad.TrueHoard : squad.NextRoom,
                        ProgressM = inHoard ? 1000 : squad.ProgressM,
                        Heroes = [.. squad.Heroes.Select(hero => hero.Class == HeroClassId.CLERIC ? cleric(hero) : hero with { Position = spot, OnRoute = inHoard ? 82 : 0 })],
                    },
                ],
                new HuntedGoblin(Vault, new Stamina(100, 5, false))));
        campaign = Load(campaign);
        return (campaign, new RaidPlay(campaign, Samples.Catalog, Samples.Balance));
    }

    private static Campaign Load(Campaign campaign) => new(campaign.ToState(), Samples.Catalog, Samples.Balance);
}
