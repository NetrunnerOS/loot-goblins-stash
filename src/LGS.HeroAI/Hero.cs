using LGS.Core.Model;

namespace LGS.HeroAI;

/// <summary>One member of a <see cref="HeroSquad"/>, which moves them and updates their suspicion.</summary>
public sealed class Hero
{
    internal Hero(HeroClassDef def, int maxHealth, double chaseMetresPerSecond, WorldPoint position)
    {
        Def = def;
        MaxHealth = maxHealth;
        Health = maxHealth;
        ChaseMetresPerSecond = chaseMetresPerSecond;
        Position = position;
    }

    public HeroClassDef Def { get; }

    public int MaxHealth { get; }

    public int Health { get; internal set; }

    /// <summary>A fallen hero stays where they fell and does nothing more.</summary>
    public bool Fallen => Health == 0;

    public double ChaseMetresPerSecond { get; }

    public WorldPoint Position { get; internal set; }

    /// <summary>In degrees: 0 is along X, 90 is along Y.</summary>
    public double FacingDegrees { get; internal set; }

    /// <summary>Suspicion, from 0 to 100.</summary>
    public double Meter { get; internal set; }

    /// <summary>Null while the hero does what the squad is doing.</summary>
    internal HeroState? Alert { get; set; }

    /// <summary>Where they last saw or heard the goblin, or were told it is. Null until then.</summary>
    public WorldPoint? LastKnown { get; internal set; }

    /// <summary>A blinded hero sees nothing, and one who carries the light loses it.</summary>
    public bool Blinded => BlindSeconds > 0;

    internal double BlindSeconds { get; set; }

    /// <summary>Their light has been put out. They light it again after a while.</summary>
    public bool LightOut => LightOutSeconds > 0;

    internal double LightOutSeconds { get; set; }

    /// <summary>Left the floor, by the end of the route or in a panic.</summary>
    public bool Gone { get; internal set; }

    /// <summary>Loot they have picked up.</summary>
    public IReadOnlyList<ItemInstance> Carried => Loot.AsReadOnly();

    internal List<ItemInstance> Loot { get; } = [];

    /// <summary>Still on the floor and on their feet.</summary>
    internal bool Active => !Fallen && !Gone;

    internal bool Awake => Active && !KnockedOut;

    /// <summary>The Hobgoblin has knocked them out. They notice nothing until they come to.</summary>
    public bool KnockedOut => KnockedOutSeconds > 0;

    /// <summary>Until they come to.</summary>
    public double KnockedOutSeconds { get; internal set; }

    /// <summary>They have been knocked out on this floor, which works once.</summary>
    public bool WasKnockedOut { get; internal set; }

    /// <summary>The Hobgoblin has warded off their blow. Until they have recovered he can knock them out, even in a hunt.</summary>
    public bool OffBalance => OffBalanceSeconds > 0;

    internal double OffBalanceSeconds { get; set; }

    /// <summary>Until their blow lands on a goblin that can parry it, or null while their weapon is down.</summary>
    public double? RaiseSeconds { get; internal set; }

    /// <summary>Struck off balance: they cannot move or hit until it passes.</summary>
    public bool Staggered => StaggeredSeconds > 0;

    internal double StaggeredSeconds { get; set; }

    /// <summary>Time until they can be staggered again.</summary>
    internal double SteadySeconds { get; set; }

    /// <summary>How long they still walk slower, after stepping in the goblin's dust.</summary>
    public double SlowSeconds { get; internal set; }

    /// <summary>Tar holds them where they are. They can still turn and hit.</summary>
    public bool Stuck => StuckSeconds > 0;

    internal double StuckSeconds { get; set; }

    /// <summary>Picking up gold teeth: they stay where they are and don't hit, but still look up now and then.</summary>
    public bool Baited => BaitedSeconds > 0;

    internal double BaitedSeconds { get; set; }

    /// <summary>A hex makes them hit whoever of their squad is nearest. They notice nothing else.</summary>
    public bool Raging => RageSeconds > 0;

    internal double RageSeconds { get; set; }

    /// <summary>They have just forgotten the goblin, and notice nothing until they have looked around.</summary>
    public bool Dazed => DazedSeconds > 0;

    internal double DazedSeconds { get; set; }

    /// <summary>The goblin has picked their pocket, which works once.</summary>
    public bool Robbed { get; internal set; }

    internal double NextHitSeconds { get; set; }

    internal double SearchedSeconds { get; set; }

    /// <summary>Metres along the route, or null when away from it.</summary>
    internal double? OnRoute { get; set; } = 0;

    /// <summary>Where <see cref="OnRoute"/> will be once <see cref="Path"/> is walked back to the route.</summary>
    internal double RejoinAt { get; set; }

    /// <summary>Taking another way to the goblin than the squadmate who chases it, and relying on their calls.</summary>
    public bool CuttingOff { get; internal set; }

    internal Queue<WorldPoint> Path { get; set; } = new();

    internal WorldPoint? PathGoal { get; set; }

    internal HeroSnapshot Snapshot() => new(Def.Id, Health, Position, FacingDegrees, Meter)
    {
        Alert = Alert,
        LastKnown = LastKnown,
        BlindSeconds = BlindSeconds,
        LightOutSeconds = LightOutSeconds,
        SearchedSeconds = SearchedSeconds,
        OnRoute = OnRoute,
        RejoinAt = RejoinAt,
        NextHitSeconds = NextHitSeconds,
        StaggeredSeconds = StaggeredSeconds,
        SteadySeconds = SteadySeconds,
        SlowSeconds = SlowSeconds,
        StuckSeconds = StuckSeconds,
        BaitedSeconds = BaitedSeconds,
        RageSeconds = RageSeconds,
        DazedSeconds = DazedSeconds,
        Robbed = Robbed,
        KnockedOutSeconds = KnockedOutSeconds,
        WasKnockedOut = WasKnockedOut,
        OffBalanceSeconds = OffBalanceSeconds,
        RaiseSeconds = RaiseSeconds,
        Gone = Gone,
        Carried = [.. Loot],
    };

    internal void Restore(HeroSnapshot saved)
    {
        Health = Math.Min(saved.Health, MaxHealth);
        Position = saved.Position;
        FacingDegrees = saved.FacingDegrees;
        Meter = saved.Meter;
        Alert = saved.LastKnown is null ? null : saved.Alert;
        LastKnown = saved.LastKnown;
        BlindSeconds = saved.BlindSeconds;
        LightOutSeconds = saved.LightOutSeconds;
        SearchedSeconds = saved.SearchedSeconds;
        OnRoute = saved.OnRoute;
        RejoinAt = saved.RejoinAt;
        NextHitSeconds = saved.NextHitSeconds;
        StaggeredSeconds = saved.StaggeredSeconds;
        SteadySeconds = saved.SteadySeconds;
        SlowSeconds = saved.SlowSeconds;
        StuckSeconds = saved.StuckSeconds;
        BaitedSeconds = saved.BaitedSeconds;
        RageSeconds = saved.RageSeconds;
        DazedSeconds = saved.DazedSeconds;
        Robbed = saved.Robbed;
        KnockedOutSeconds = saved.KnockedOutSeconds;
        WasKnockedOut = saved.WasKnockedOut;
        OffBalanceSeconds = saved.OffBalanceSeconds;
        RaiseSeconds = saved.RaiseSeconds;
        Gone = saved.Gone;
        Loot.AddRange(saved.Carried);
    }
}
