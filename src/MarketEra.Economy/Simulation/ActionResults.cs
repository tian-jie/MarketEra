namespace MarketEra.Economy.Simulation;

public sealed class ActionSubmitResult
{
    public required bool Accepted { get; init; }
    public string? Reason { get; init; }
    public long CashFen { get; init; }
    public RejectCounters? RejectDelta { get; init; }
}

public sealed class AdvanceResult
{
    public required int CurrentTick { get; init; }
    public long ConservationDifference { get; init; }
}

public readonly struct NpcQuote
{
    public required long BaseFen { get; init; }
    public required long BidFen { get; init; }
    public required long AskFen { get; init; }
}