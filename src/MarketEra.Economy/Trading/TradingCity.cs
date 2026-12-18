namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private static readonly Guid CityBuyerId = new("00000000-0000-0000-0000-000000000001");
    private static readonly (string Item, int Interval)[] CityNeeds = [("ration", 24), ("clothes", 100)];
    private const int CityPopulation = 160;
    private const int CityReserveDays = 30;
    private const int CityEmergencyDays = 10;
    private const int CityBudgetHours = 30 * 24;
    private CityConsumptionSnapshot? _city;

    public static TradingWorld CreateCityWorld()
    {
        var world = new TradingWorld(LivingRules.Default, cityLaunch: true);
        var budget = CityNeeds.Sum(need =>
        {
            var price = world._livingItems[need.Item].InitialPrice;
            var cycles = (CityBudgetHours + need.Interval - 1) / need.Interval;
            return checked((price + (long)Commission(price)) * CityPopulation * cycles);
        });
        var buyer = new Account(budget) { PlayerId = CityBuyerId };
        world.InitializeLiving(buyer);
        world._players.Add(CityBuyerId, buyer);
        world._city = new(CityPopulation, 0, 0, 0, 0);
        return world;
    }

    private void AdvanceCity()
    {
        if (_city is null) return;
        var buyer = _players[CityBuyerId];
        foreach (var (item, interval) in CityNeeds)
        {
            var market = GetMarket(item);
            var order = buyer.Orders.Values.SingleOrDefault(order => order.Market == market);
            var food = item == "ration";
            if ((Hour - 1) % interval == 0)
            {
                if (order is not null) Cancel(order);
                order = null;
                _city = food ? _city with { RationsNeeded = _city.Population } :
                    _city with { ClothesNeeded = _city.Population };
                SatisfyCityDemand(buyer, item, AvailableUnits(buyer, item));
            }
            if (Phase != "continuous") continue;
            var stock = AvailableUnits(buyer, item);
            var dailyDemand = _city.Population * 24m / interval;
            var target = (int)decimal.Ceiling(CityReserveDays * dailyDemand);
            var needed = (food ? _city.RationsNeeded : _city.ClothesNeeded) + Math.Max(0, target - stock);
            var price = CityBidPrice(market, stock / dailyDemand);
            if (order is not null && order.LimitPrice == price && order.Remaining <= needed) continue;
            if (order is not null) Cancel(order);
            if (price is not { } limit) continue;
            var quantity = (int)Math.Min(needed, buyer.AvailableCash / limit);
            while (quantity > 0 && Rejection(buyer, market, true, quantity, limit) is not null) quantity--;
            if (quantity > 0) Submit(buyer, market, true, quantity, limit);
        }
    }

    private long? CityBidPrice(Market market, decimal stockDays)
    {
        if (stockDays >= CityReserveDays) return null;
        if (stockDays <= CityEmergencyDays) return market.UpperLimit;

        var value = _livingItems[market.Category].InitialPrice;
        var pressure = (CityReserveDays - stockDays) / (CityReserveDays - CityEmergencyDays);
        var price = value + Math.Max(0, market.UpperLimit - value) * pressure * pressure;
        var limit = (long)decimal.Min(market.UpperLimit, decimal.Round(price, 0, MidpointRounding.AwayFromZero));
        return limit >= market.LowerLimit ? limit : null;
    }

    private void ConsumeCityPurchase(Account buyer, string item, int quantity)
    {
        if (_city is null || buyer.PlayerId != CityBuyerId) return;
        SatisfyCityDemand(buyer, item, quantity);
    }

    private void SatisfyCityDemand(Account buyer, string item, int available)
    {
        var city = _city!;
        var needed = item switch
        {
            "ration" => city.RationsNeeded,
            "clothes" => city.ClothesNeeded,
            _ => throw new InvalidOperationException("The city may only buy rations and ordinary clothes."),
        };
        var consumed = Math.Min(needed, available);
        if (consumed == 0) return;
        UseUnits(buyer, item, consumed);
        _city = item == "ration"
            ? city with { RationsNeeded = needed - consumed, RationsConsumed = city.RationsConsumed + consumed }
            : city with { ClothesNeeded = needed - consumed, ClothesConsumed = city.ClothesConsumed + consumed };
    }
}
