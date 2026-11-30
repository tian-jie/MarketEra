namespace MarketEra.Economy.Market;

public sealed class Order
{
    public required long Id { get; init; }
    public required string AccountId { get; init; }
    public required OrderSide Side { get; init; }
    public required string Category { get; init; }
    public string Region { get; init; } = "main";
    public required long LimitPriceFen { get; init; }
    public int RemainingQuantity { get; set; }
    public required int ArrivalSequence { get; init; }
    public required int PlacedTick { get; init; }
}