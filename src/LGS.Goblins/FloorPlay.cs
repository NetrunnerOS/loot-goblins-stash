using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.HeroAI;
using LGS.ProcGen;

namespace LGS.Goblins;

/// <summary>
/// PROPOSED: one floor being played. It passes the goblin's noise and looks to the heroes, takes their hits
/// from its health, marks the run as spotted, and saves the chase. Step it, stab and call the
/// dumbwaiter here, and do everything else through <see cref="Goblin"/>. Make a new one for each floor.
/// </summary>
public sealed class FloorPlay
{
    private const double KeepEverySeconds = 5;

    private readonly Campaign _campaign;
    private readonly Run _run;
    private readonly TaxStatus _tax;
    private readonly List<HeroSquad> _squads;
    private double _sinceKept;

    /// <param name="floor">The floor the campaign's run is on, rebuilt from the run's seed and starting Heat.</param>
    /// <param name="tax">For the secret pocket's loot, if the goblin is caught here.</param>
    public FloorPlay(Campaign campaign, RunFloor floor, CatalogBundle catalog, Tuning tuning, TaxStatus tax)
    {
        Goblin = new GoblinOnFloor(campaign, floor, catalog, tuning);
        _campaign = campaign;
        _run = campaign.Run!;
        _tax = tax;

        if (_run.FloorNow is { } saved)
        {
            _squads = [.. saved.Squads.Select(squad => new HeroSquad(floor.Dungeon, catalog.Heroes, squad, tuning))];
        }
        else
        {
            // The heroes went in first, and are already in the second main room.
            var level = new HeroRules(tuning).Level(
                catalog.ThemeOf(_run.Floor)!.HeroLevelOn(_run.Floor), _run.StartHeat);
            _squads = [new HeroSquad(floor.Dungeon, catalog.Heroes, level, tuning, startRoom: 1)];
        }
    }

    public GoblinOnFloor Goblin { get; }

    public IReadOnlyList<HeroSquad> Squads => _squads.AsReadOnly();

    /// <summary>What came home when the goblin was caught, or null while it is free.</summary>
    public RunResult? Caught { get; private set; }

    /// <summary>Moves time forward. Use small, equal steps, such as 0.1 s.</summary>
    /// <returns>The hits the goblin took. Check <see cref="Caught"/> after each step.</returns>
    public IReadOnlyList<HeroHit> Step(double seconds, GoblinInput input)
    {
        if (Caught is not null)
        {
            throw new InvalidOperationException("The goblin has been caught.");
        }

        var hunted = IsHunted;
        if (Goblin.Step(seconds, input) is { } crash)
        {
            Hear(crash);
        }

        var presence = Goblin.Presence;
        var hits = _squads.SelectMany(squad => squad.Step(seconds, presence)).ToArray();
        AfterHeroes(hunted, seconds, hits);
        return hits;
    }

    /// <summary>Stabs the nearest hero in reach, which counts as being spotted.</summary>
    /// <returns>The hero it struck, or null.</returns>
    public Hero? Stab()
    {
        var struck = Goblin.Stab(_squads);
        if (struck is not null)
        {
            Spotted();
            Keep();
        }

        return struck;
    }

    /// <returns>False when it is out of reach or already called.</returns>
    public bool CallDumbwaiter()
    {
        var bell = Goblin.CallDumbwaiter();
        if (bell is not null)
        {
            Hear(bell);
        }

        return bell is not null;
    }

    private bool IsHunted => _squads.Exists(squad => squad.IsHunting);

    private void AfterHeroes(bool wasHunted, double seconds, HeroHit[] hits)
    {
        _sinceKept += seconds;
        if (IsHunted)
        {
            Spotted();
        }

        if (IsHunted != wasHunted || hits.Length > 0 || _sinceKept >= KeepEverySeconds)
        {
            Keep();
        }

        if (hits.Length > 0)
        {
            Caught = _campaign.Hurt(hits.Sum(hit => hit.Damage), _tax);
        }
    }

    private void Spotted()
    {
        if (!_run.Spotted)
        {
            _run.MarkSpotted();
        }
    }

    private void Keep()
    {
        _sinceKept = 0;
        _run.KeepFloor(new FloorState(
            [.. _squads.Select(squad => squad.Snapshot())],
            IsHunted ? new HuntedGoblin(Goblin.Position, Goblin.Stamina) : null));
    }

    private void Hear(FloorNoise noise)
    {
        foreach (var squad in _squads)
        {
            squad.Hear(noise.At, noise.RadiusM);
        }
    }
}
