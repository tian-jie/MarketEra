namespace MarketEra.Economy.Simulation;

public sealed class TradeVolumeMetrics
{
    public long PlayerPlayerQuantity { get; set; }
    public long PlayerNpcQuantity { get; set; }

    public readonly Dictionary<string, long> CategoryTradeNotional = new();
    public readonly Dictionary<string, long> CategoryTradeQuantity = new();

    public void ResetDaily()
    {
        PlayerPlayerQuantity = 0;
        PlayerNpcQuantity = 0;
        CategoryTradeNotional.Clear();
        CategoryTradeQuantity.Clear();
    }

    public void RecordTrade(string category, long priceFen, int qty)
    {
        var notional = priceFen * qty;
        CategoryTradeNotional[category] = CategoryTradeNotional.GetValueOrDefault(category) + notional;
        CategoryTradeQuantity[category] = CategoryTradeQuantity.GetValueOrDefault(category) + qty;
    }
}