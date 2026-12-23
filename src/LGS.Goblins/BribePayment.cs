namespace LGS.Goblins;

public enum BribeKind { ITEM, GOLD, HEALTH }

/// <summary>How the goblin pays a monster. Only Murk takes health.</summary>
public sealed record BribePayment
{
    public static readonly BribePayment Gold = new() { Kind = BribeKind.GOLD };
    public static readonly BribePayment Health = new() { Kind = BribeKind.HEALTH };

    private BribePayment()
    {
    }

    public BribeKind Kind { get; private init; }

    public string? ItemId { get; private init; }

    /// <summary>One carried item, or one unit of a stack.</summary>
    public static BribePayment With(string instanceId) => new() { Kind = BribeKind.ITEM, ItemId = instanceId };
}
