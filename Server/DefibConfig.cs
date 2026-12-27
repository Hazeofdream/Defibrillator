namespace Defibrillator.Server;

/// <summary>Contents of config.json, also served to the client.</summary>
public record DefibConfig
{
    /// <summary>Seconds of rubbing the paddles before they can zap.</summary>
    public double ChargeSeconds { get; init; } = 3;

    /// <summary>How far away a downed teammate can be, in metres.</summary>
    public double ReviveRange { get; init; } = 2.5;

    /// <summary>Trader that sells it (Therapist). Empty to not sell it.</summary>
    public string TraderId { get; init; } = "54cb57776803fa99248b456e";

    public int TraderLoyaltyLevel { get; init; } = 2;

    public int PriceRoubles { get; init; } = 95000;
}
