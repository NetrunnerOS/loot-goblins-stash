namespace LGS.Goblins;

public enum BribeKind { ITEM, GOLD, HEALTH, WAND, FREE }

/// <summary>How the goblin gets a monster to do something. Only Murk takes health, only skeletons obey the Rib-Wand, and only Old Friends ask for nothing.</summary>
public sealed record BribePayment
{
    public static readonly BribePayment Gold = new() { Kind = BribeKind.GOLD };
    public static readonly BribePayment Health = new() { Kind = BribeKind.HEALTH };
    public static readonly BribePayment Wand = new() { Kind = BribeKind.WAND };
    public static readonly BribePayment Free = new() { Kind = BribeKind.FREE };

    private BribePayment()
    {
    }

    public BribeKind Kind { get; private init; }

    public string? ItemId { get; private init; }

    /// <summary>One carried item, or one unit of a stack.</summary>
    public static BribePayment With(string instanceId) => new() { Kind = BribeKind.ITEM, ItemId = instanceId };
}
