namespace MarketEra.Economy.Trading;

// Daily: every resident consumes AmountPerResident units every game day.
// Random: every resident independently needs AmountPerResident units with
// probability 1/IntervalDays each game day (e.g. one garment per 30 days).
public enum CityDemandMode { Daily, Random }

public sealed record CityConsumptionRule(string Item, CityDemandMode Mode, decimal AmountPerResident = 1,
    int IntervalDays = 1, int MinStockDays = 10, int MaxStockDays = 30);

// The virtual city collects tax from its statistical residents and buys their
// consumption goods on the commodity market. All amounts are in fen.
public sealed record CityDemandConfig(long TaxFenPerResidentDay = 1_000, int ResidentsPerPlayer = 10,
    int ActivePlayerWindowDays = 7, int ProcurementPremiumBps = 1_000, CityConsumptionRule[]? Consumption = null)
{
    public static CityDemandConfig Default { get; } = new(Consumption:
    [
        new("ration", CityDemandMode.Daily, AmountPerResident: 1),
        new("fine-ration", CityDemandMode.Random, IntervalDays: 15),
        new("clothes", CityDemandMode.Random, IntervalDays: 30),
        new("fine-clothes", CityDemandMode.Random, IntervalDays: 300),
    ]);

    public void Validate()
    {
        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        static void Invalid(string message) => throw new TradingException("invalid_city_rules", message);
        if (TaxFenPerResidentDay < 0 || ResidentsPerPlayer < 0 || ActivePlayerWindowDays <= 0)
            Invalid("City tax and population parameters must be nonnegative.");
        if (ProcurementPremiumBps is < 0 or > 10_000)
            Invalid("The city procurement premium must be between 0 and 10000 basis points.");
        if (Consumption is null) Invalid("City consumption rules are required.");
        var items = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in Consumption!)
        {
            if (rule is null || rule.Item is null || !items.Add(rule.Item))
                Invalid("City consumption rules must reference distinct items.");
            if (rule.MinStockDays < 1 || rule.MaxStockDays < rule.MinStockDays)
                Invalid("City stock days must satisfy 1 <= min <= max.");
            switch (rule.Mode)
            {
                case CityDemandMode.Daily when rule.AmountPerResident <= 0:
                    Invalid("Daily city consumption needs a positive amount per resident.");
                    break;
                case CityDemandMode.Random when rule.IntervalDays < 2 || rule.AmountPerResident <= 0:
                    Invalid("Random city consumption needs a positive amount and an interval of at least two days.");
                    break;
                case CityDemandMode.Daily:
                case CityDemandMode.Random:
                    break;
                default:
                    Invalid("Unknown city consumption mode.");
                    break;
            }
        }
    }
}

public sealed record CityItemDay(string Item, int Demand, int Consumed, int Shortfall, int StockAfter,
    long? BuyOrderId, int BuyQuantity, long BuyLimitPrice);
public sealed record CityDayRecord(long Day, int Residents, long TaxFen, CityItemDay[] Items);
public sealed record CitySnapshot(TradingPortfolio Portfolio, LivingBatch[] Batches,
    CityDayRecord[] Days, TradingFill[] Trades);
