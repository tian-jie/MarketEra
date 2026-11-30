namespace MarketEra.Economy.Simulation;

public sealed class DaySnapshot
{
    public required int Day { get; init; }
    public Dictionary<FaucetFlow, long> MintByFlow { get; init; } = new();
    public Dictionary<SinkFlow, long> SinkByFlow { get; init; } = new();
    public long PlayerCashTotal { get; init; }
    public long CirculatingCash { get; init; }
    public long ConservationDifference { get; init; }
    /// <summary>Volume-weighted trade price / NPC base, in bps (10_000 = 1.0).</summary>
    public Dictionary<string, long> PriceIndexBpsByCategory { get; init; } = new();
    public long PlayerPlayerQuantity { get; init; }
    public long PlayerNpcQuantity { get; init; }
    /// <summary>Distressed account share in bps (10_000 = 100%).</summary>
    public int DistressRateBps { get; init; }
    public RejectCounters Rejects { get; init; } = new();
}