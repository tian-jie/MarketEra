namespace MarketEra.Economy.Simulation;

public sealed class RejectCounters
{
    public int Band { get; set; }
    public int PositionCap { get; set; }
    public int SelfTrade { get; set; }
    public int InsufficientCash { get; set; }
    public int InsufficientLoanBook { get; set; }
    public int DistressBlocked { get; set; }
    public int InvalidQuantity { get; set; }

    public void ResetDaily()
    {
        Band = 0;
        PositionCap = 0;
        SelfTrade = 0;
        InsufficientCash = 0;
        InsufficientLoanBook = 0;
        DistressBlocked = 0;
        InvalidQuantity = 0;
    }

    public RejectCounters Clone() => new()
    {
        Band = Band,
        PositionCap = PositionCap,
        SelfTrade = SelfTrade,
        InsufficientCash = InsufficientCash,
        InsufficientLoanBook = InsufficientLoanBook,
        DistressBlocked = DistressBlocked,
        InvalidQuantity = InvalidQuantity,
    };

    public static RejectCounters Delta(RejectCounters before, RejectCounters after)
    {
        return new RejectCounters
        {
            Band = after.Band - before.Band,
            PositionCap = after.PositionCap - before.PositionCap,
            SelfTrade = after.SelfTrade - before.SelfTrade,
            InsufficientCash = after.InsufficientCash - before.InsufficientCash,
            InsufficientLoanBook = after.InsufficientLoanBook - before.InsufficientLoanBook,
            DistressBlocked = after.DistressBlocked - before.DistressBlocked,
            InvalidQuantity = after.InvalidQuantity - before.InvalidQuantity,
        };
    }

    public string? PrimaryReasonCode()
    {
        if (Band > 0) return "band";
        if (PositionCap > 0) return "positionCap";
        if (InsufficientCash > 0) return "insufficientCash";
        if (InsufficientLoanBook > 0) return "insufficientLoanBook";
        if (DistressBlocked > 0) return "distress";
        if (SelfTrade > 0) return "selfTrade";
        if (InvalidQuantity > 0) return "invalid";
        return null;
    }
}