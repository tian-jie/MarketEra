namespace MarketEra.Economy.Accounts;

public sealed class PlayerCashLedgerLine
{
    public required int Tick { get; init; }
    public required CashLedgerKind Kind { get; init; }
    /// <summary>Signed amount in fen; inflow positive.</summary>
    public required long AmountFen { get; init; }
}