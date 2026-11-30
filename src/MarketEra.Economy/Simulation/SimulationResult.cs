namespace MarketEra.Economy.Simulation;

public sealed class SimulationResult
{
    public required long Seed { get; init; }
    public required IReadOnlyList<DaySnapshot> Days { get; init; }
    public long MintExcludingDay1 { get; init; }
    public long BurnExcludingDay1 { get; init; }
    public bool RatioWithinBand { get; init; }
    public long FinalConservationDifference { get; init; }
}