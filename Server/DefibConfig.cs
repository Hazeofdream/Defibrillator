namespace Defibrillator.Server;

/// <summary>Contents of config.json, also served to the client.</summary>
public record DefibConfig
{
    /// <summary>Seconds of rubbing the paddles before they can zap.</summary>
    public double ChargeSeconds { get; init; } = 3;

    /// <summary>How far away a downed teammate can be, in metres.</summary>
    public double ReviveRange { get; init; } = 3;

    /// <summary>How far away someone can be killed, in metres. The default is about the reach of a knife.</summary>
    public double KillRange { get; init; } = 4;

    /// <summary>Whether a zap needs an item and uses it up.</summary>
    public bool ConsumesItem { get; init; } = true;

    /// <summary>The item a zap uses up (Rechargeable battery). It cannot be one that stacks.</summary>
    public string ConsumedItemId { get; init; } = "590a358486f77429692b2790";

    /// <summary>Trader that sells it (Therapist). Empty to not sell it.</summary>
    public string TraderId { get; init; } = "54cb57776803fa99248b456e";

    public int TraderLoyaltyLevel { get; init; } = 2;

    public int PriceRoubles { get; init; } = 95000;
}
