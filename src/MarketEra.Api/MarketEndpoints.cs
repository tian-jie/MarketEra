using System.Text.Json;
using MarketEra.Economy;
using MarketEra.Economy.Market;
using MarketEra.Economy.Simulation;

namespace MarketEra.Api;

internal static class MarketEndpoints
{
    public static string BuildMarketJson(string region, EconomySimulation sim, JsonSerializerOptions jsonOptions)
    {
        var p = sim.EconomyParameters;
        var payload = new
        {
            region,
            categories = sim.Categories.Select(cat =>
            {
                var quote = sim.GetNpcQuote(cat);
                return new
                {
                    category = cat,
                    baseFen = quote.BaseFen,
                    bidFen = quote.BidFen,
                    askFen = quote.AskFen,
                    bandLowFen = MoneyMath.HardBandLow(quote.BaseFen, p.BandLowBps),
                    bandHighFen = MoneyMath.HardBandHigh(quote.BaseFen, p.BandHighBps),
                };
            }).ToList(),
            orders = sim.GetRestingOrdersForRegion(region).Select(MapOrder).ToList(),
        };
        return JsonSerializer.Serialize(payload, jsonOptions);
    }

    private static object MapOrder(Order o) => new
    {
        id = o.Id,
        accountId = o.AccountId,
        side = o.Side.ToString().ToLowerInvariant(),
        category = o.Category,
        region = o.Region,
        limitPriceFen = o.LimitPriceFen,
        remainingQuantity = o.RemainingQuantity,
    };
}