namespace MarketEra.Economy.Accounts;

public sealed class InventoryLot
{
    public required string LotId { get; init; }
    public required string Category { get; init; }
    public int Quantity { get; set; }
    public long TotalCostFen { get; set; }
    public int NpcDirectSaleMintedUnits { get; set; }

    public long UnitCostFen => Quantity > 0 ? TotalCostFen / Quantity : 0;
}