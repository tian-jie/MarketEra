using System.Globalization;

namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private static readonly Guid CityBuyerId = new("00000000-0000-0000-0000-000000000001");
    private const int LegacyClothesInterval = 100;
    private const int MinDailyClothingDemand = 8;
    private const int MaxDailyClothingDemand = 24;
    private static readonly (string Item, int Interval)[] CityNeeds = [("ration", 24), ("clothes", 240)];

    public static int CityDailyClothingDemand(long hour) => CityDailyClothingDemand(hour, CityPopulation);

    public static int CityDailyClothingDemand(long hour, int population)
    {
        if (population <= 0) return 0;
        // Same hour seed as the living simulation, but a private stream so bot actions cannot shift it.
        var random = new Random(unchecked(1001 + (int)(hour ^ (hour >> 32))));
        var baseline = random.Next(MinDailyClothingDemand, MaxDailyClothingDemand + 1);
        if (population == CityPopulation) return baseline;
        return (int)decimal.Round(baseline * population / (decimal)CityPopulation, 0, MidpointRounding.AwayFromZero);
    }
    private const int CityPopulation = 160;
    private int _activePlayers;
    private const int CityReserveDays = 30;
    private const int CityEmergencyDays = 10;
    private const int CityNeutralDays = (CityEmergencyDays + CityReserveDays) / 2;
    private CityConsumptionSnapshot? _city;
    private CityWarehouseOpening? _cityOpening;

    private static bool IsCityBuyer(Account account) => account.PlayerId == CityBuyerId;

    public void NoteActivePlayers(DateTimeOffset now, IReadOnlyList<DateTimeOffset?> authenticatedAt)
    {
        var earliest = now.AddHours(-168);
        _activePlayers = authenticatedAt.Count(stamp => stamp is { } at && at >= earliest && at <= now);
    }

    public void SetPopulationParameters(int botTarget, int residentRatioTenThousandths)
    {
        _botTarget = botTarget;
        _residentRatioTenThousandths = residentRatioTenThousandths;
        AlignBotsToTarget();
    }

    public TradingCityOverview? CityOverview()
    {
        if (_city is not { } city || !_players.TryGetValue(CityBuyerId, out var buyer)) return null;
        var warehouse = CityNeeds.Select(need =>
        {
            var dailyDemand = checked(city.Population * 24 / need.Interval);
            var pending = need.Item == "ration" ? city.RationsNeeded : city.ClothesNeeded;
            return new CityWarehouseStock(need.Item, AvailableUnits(buyer, need.Item), dailyDemand, pending,
                checked(dailyDemand * CityReserveDays));
        }).ToArray();
        var active = _bots.Count(bot => !bot.Living!.Dormant);
        return new(Hour, city.Population, warehouse, _botTarget,
            (_residentRatioTenThousandths / 10_000m).ToString("0.####", CultureInfo.InvariantCulture),
            active, _bots.Length - active);
    }

    public static TradingWorld CreateCityWorld()
    {
        var world = new TradingWorld(LivingRules.Default, cityLaunch: true);
        var buyer = new Account(0) { PlayerId = CityBuyerId };
        world.InitializeLiving(buyer);
        world._players.Add(CityBuyerId, buyer);
        world._city = new(CityPopulation, 0, 0, 0, 0, ClothesCycleAnchorHour: 1);
        return world;
    }

    private CityWarehouseOpening? ReadCityWarehouseTotals()
    {
        if (_city is not { } city) return null;
        var buyer = _players[CityBuyerId];
        return new(AvailableUnits(buyer, "ration"), AvailableUnits(buyer, "clothes"),
            city.RationsConsumed, city.ClothesConsumed);
    }

    public CityWarehouseFlows? CompletedCityWarehouseFlows()
    {
        if (Hour == 0 || Hour % 24 != 0 || _cityOpening is not { } opening ||
            ReadCityWarehouseTotals() is not { } closing) return null;

        var rationsIssued = closing.RationsConsumed - opening.RationsConsumed;
        var clothesIssued = closing.ClothesConsumed - opening.ClothesConsumed;
        // Include purchases issued immediately, even when they never increase closing stock.
        return new(closing.Rations - opening.Rations + rationsIssued, rationsIssued,
            closing.Clothes - opening.Clothes + clothesIssued, clothesIssued);
    }

    private void UpgradeCityClothingRules()
    {
        if (_city is not { ClothesCycleAnchorHour: null } city) return;

        var anchor = Hour == 0 ? 1 : Hour - (Hour - 1) % LegacyClothesInterval;
        _city = city with { ClothesCycleAnchorHour = anchor };
        SetLivingRules(_livingRules with
        {
            Catalog = _livingRules.Catalog.Select(item => item.Id is "clothes" or "fine-clothes"
                ? item with { DurabilityHours = LivingRules.DefaultClothingDurabilityHours } : item).ToArray()
        }, allowLegacyBatchOutput: true);

        var buyer = _players[CityBuyerId];
        var market = GetMarket("clothes");
        if (buyer.Orders.Values.SingleOrDefault(order => order.Market == market) is { } previousBid)
            Cancel(previousBid);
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
            if ((Hour - 1) % (food ? interval : 24) == 0)
            {
                if (food) LockCityPopulation();
                if (order is not null) Cancel(order);
                order = null;
                _city = food ? _city with { RationsNeeded = _city.Population } :
                    _city with { ClothesNeeded = CityDailyClothingDemand(Hour, _city.Population) };
                SatisfyCityDemand(buyer, item, AvailableUnits(buyer, item));
            }
            if (Phase is not ("auction" or "continuous")) continue;
            var stock = AvailableUnits(buyer, item);
            var dailyDemand = _city.Population * 24m / interval;
            var needed = CityBidQuantity(food, stock);
            var price = CityBidPrice(market, stock / dailyDemand);
            if (order is not null && order.LimitPrice == price && order.Remaining <= needed) continue;
            if (order is not null) Cancel(order);
            if (price is not { } limit) continue;
            var quantity = (int)Math.Min(needed, long.MaxValue / limit);
            while (quantity > 0 && Rejection(buyer, market, true, quantity, limit) is not null) quantity--;
            if (quantity > 0) Submit(buyer, market, true, quantity, limit);
        }
    }

    private void LockCityPopulation()
    {
        if (_city is null) return;
        var residents = decimal.Round((_activePlayers + _botTarget) * (_residentRatioTenThousandths / 10_000m),
            0, MidpointRounding.AwayFromZero);
        _city = _city with { Population = (int)residents };
    }

    private int CityBidQuantity(bool food, int stock)
    {
        var interval = food ? CityNeeds[0].Interval : CityNeeds[1].Interval;
        var dailyDemand = (int)(_city!.Population * 24m / interval);
        var target = (int)decimal.Ceiling(CityReserveDays * (decimal)dailyDemand);
        var unmet = food ? _city.RationsNeeded : _city.ClothesNeeded;
        return unmet + Math.Min(Math.Max(0, target - stock), dailyDemand);
    }

    private long? CityBidPrice(Market market, decimal stockDays)
    {
        if (stockDays >= CityReserveDays) return null;

        var close = market.PreviousClose;
        var value = _livingItems[market.Category].InitialPrice;
        var ratio = (decimal)close / value;
        var pressure = decimal.Clamp((CityNeutralDays - stockDays) / (CityReserveDays - CityNeutralDays), -1m, 1m);
        var resistance = pressure >= 0
            ? decimal.Clamp((ratio - 1m) / (3m - 1m), 0m, 1m)
            : decimal.Clamp((1m - ratio) / (1m - 0.3m), 0m, 1m);
        var distance = pressure >= 0 ? market.UpperLimit - close : close - market.LowerLimit;
        var bid = close + distance * pressure * (1m - resistance);
        return (long)decimal.Round(bid, 0, MidpointRounding.AwayFromZero);
    }

    private void ConsumeCityPurchase(Account buyer, string item, int quantity)
    {
        if (_city is null || !IsCityBuyer(buyer)) return;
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
