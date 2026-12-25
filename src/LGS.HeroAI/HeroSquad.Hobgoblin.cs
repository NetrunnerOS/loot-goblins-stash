using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.HeroAI;

/// <content>PROPOSED: what the Hobgoblin's two moves do to heroes. Who may do them, and when, is up to the goblin.</content>
public partial class HeroSquad
{
    /// <summary>
    /// True for a hero in reach who is not hunting the goblin, or whose blow it has just parried. It works once for each
    /// hero, and never on someone who runs from the floor.
    /// </summary>
    /// <param name="fellsVanguard">Works on heroes who never lose their footing too.</param>
    public bool CanKnockOut(Hero hero, WorldPoint from, bool fellsVanguard) =>
        hero.Awake && !hero.WasKnockedOut && (fellsVanguard || hero.Def.CanBeKnockedOver) &&
        (hero.Alert != HeroState.GOBLIN_HUNT || hero.OffBalance) && Activity != HeroState.PANIC &&
        IsInReach(hero, from, _tuning.Value("knockOut.reachM"));

    /// <summary>
    /// A hero drops where they stand and lies there for a while. The others walk on without them, but whoever hears the
    /// thump comes to look.
    /// </summary>
    public void KnockOut(Hero hero, WorldPoint from, double seconds)
    {
        hero.KnockedOutSeconds = seconds;
        hero.WasKnockedOut = true;
        hero.RaiseSeconds = null;
        (hero.StaggeredSeconds, hero.OffBalanceSeconds, hero.BaitedSeconds, hero.RageSeconds) = (0, 0, 0, 0);
        hero.Meter = 0;
        hero.LastKnown = hero.Position;
        hero.PathGoal = null;
        hero.Path.Clear();
        StartSearch(hero);
        Hear(from, _tuning.Value("knockOut.noiseM"));
        Fell?.Invoke(hero);
    }

    /// <summary>A hero who comes to looks around where they lie. One whose squad panics gets up and runs.</summary>
    private void LieStill(Hero hero, double seconds)
    {
        hero.KnockedOutSeconds = Math.Max(0, Math.Round(hero.KnockedOutSeconds - seconds, 6));
        if (!hero.KnockedOut && Activity != HeroState.PANIC)
        {
            hero.Meter = Math.Max(hero.Meter, _tuning.Value("knockOut.wakeMeter"));
            hero.LastKnown = hero.Position;
            StartSearch(hero);
        }
    }

    /// <summary>
    /// Against a goblin that can parry, a hero raises the weapon first. The blow misses a goblin that is out of reach
    /// when it comes down.
    /// </summary>
    /// <param name="raised">What was left of raising it before this step, or null when it was down.</param>
    /// <returns>True when the blow strikes the goblin.</returns>
    private bool Swing(Hero hero, GoblinPresence goblin, bool noticed, double? raised, double seconds)
    {
        var canHit = hero.Alert == HeroState.GOBLIN_HUNT && IsInReach(hero, goblin.Position, hero.Def.HitReachM);
        if (raised is not { } left)
        {
            hero.RaiseSeconds = canHit && noticed && hero.NextHitSeconds <= SlackM ? _tuning.Value("parry.raiseSeconds") : null;
            return false;
        }

        left -= seconds;
        if (left > SlackM)
        {
            hero.RaiseSeconds = left;
            return false;
        }

        if (!canHit)
        {
            return false;
        }

        hero.NextHitSeconds = _tuning.Value("hero.hit.seconds") - _tuning.Value("parry.raiseSeconds");
        if (!goblin.Parries!(hero))
        {
            return true;
        }

        // A cut can have been the end of them.
        if (hero.Active && hero.Def.CanBeKnockedOver)
        {
            hero.StaggeredSeconds = hero.OffBalanceSeconds = _tuning.Value("parry.offBalanceSeconds");
        }

        return false;
    }
}
