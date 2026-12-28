using System.Globalization;

namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private static readonly Guid CityBuyerId = new("00000000-0000-0000-0000-000000000001");
    private const int LegacyClothesInterval = 100;
    private const int MinDailyClothingDemand = 8;
    private const int MaxDailyClothingDemand = 24;
    private static readonly string[] FloatingDemandItems =
        ["fine-ration", "fine-clothes", "jewelry", "decoration", "fine-furnishing"];
    private static readonly string[] CityDemandItems =
        ["ration", "fine-ration", "clothes", "fine-clothes", "jewelry", "decoration", "fine-furnishing"];
    private static readonly Dictionary<string, decimal> DemandRatePer100 = new(StringComparer.Ordinal)
    {
        ["ration"] = 100m,
        ["fine-ration"] = 10m,
        ["clothes"] = 10m,
        ["fine-clothes"] = 1m,
        ["jewelry"] = 1m,
        ["decoration"] = 0.1m,
        ["fine-furnishing"] = 0.1m,
    };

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

    public static decimal CityLongRunDailyDemand(int population, string item) =>
        population * DemandRatePer100[item] / 100m;

    public static int CityFloatingMilliMean(int population, string item)
    {
        var mean = population * DemandRatePer100[item];
        return (int)decimal.Round(mean * 10, 0, MidpointRounding.AwayFromZero);
    }

    public static int CityFloatingMilliIncrement(long hour, string item, int population)
    {
        var mean = CityFloatingMilliMean(population, item);
        var seed = FloatingSeed(item) + unchecked((int)(hour ^ (hour >> 32)));
        var random = new Random(seed);
        return random.Next(mean / 2, mean * 3 / 2 + 1);
    }

    public static int CityFloatingDemandIssue(int remainderMilli, int increment, out int nextRemainderMilli)
    {
        var total = remainderMilli + increment;
        var issued = total / 1000;
        nextRemainderMilli = total % 1000;
        return issued;
    }

    private const int CityPopulation = 160;
    private int _activePlayers;
    private const int CityReserveDays = 30;
    private const int CityEmergencyDays = 10;
    private const int CityNeutralDays = (CityEmergencyDays + CityReserveDays) / 2;
    private CityConsumptionSnapshot? _city;
    private CityWarehouseOpening? _cityOpening;

    private static bool IsCityBuyer(Account account) => account.PlayerId == CityBuyerId;

    private static int FloatingSeed(string item) => item switch
    {
        "fine-ration" => 3101,
        "fine-clothes" => 3102,
        "jewelry" => 3103,
        "decoration" => 3104,
        "fine-furnishing" => 3105,
        _ => throw new InvalidOperationException($"Unknown floating demand item '{item}'."),
    };

    private static CityFloatingDemandState[] EmptyFloatingGoods() =>
        FloatingDemandItems.Select(item => new CityFloatingDemandState(item, 0, 0, 0)).ToArray();

    public void NoteActivePlayers(DateTimeOffset now, IReadOnlyList<DateTimeOffset?> authenticatedAt)
    {
        var earliest = now.AddHours(-168);
        _activePlayers = authenticatedAt.Count(stamp => stamp is { } at && at >= earliest && at <= now);
    }

    public void SetPopulationParameters(int botTarget, int residentRatioTenThousandths)
    {
        var changed = _botTarget != botTarget || _residentRatioTenThousandths != residentRatioTenThousandths;
        if (changed && _city is { Population: > 0 and var locked })
        {
            var projected = ProjectLockedResidents(botTarget, residentRatioTenThousandths);
            if (projected > 0 && projected != locked) RescaleCityWarehouseStock(locked, projected);
        }
        _botTarget = botTarget;
        _residentRatioTenThousandths = residentRatioTenThousandths;
        AlignBotsToTarget();
    }

    public TradingCityOverview? CityOverview()
    {
        if (_city is not { } city || !_players.TryGetValue(CityBuyerId, out var buyer)) return null;
        var warehouse = CityDemandItems.Select(item =>
        {
            var dailyDemand = CityLongRunDailyDemand(city.Population, item);
            var pending = PendingDemand(city, item);
            var oneDay = CityOneDayDemand(dailyDemand);
            var target = CityReserveTarget(dailyDemand);
            return new CityWarehouseStock(item, AvailableUnits(buyer, item), dailyDemand, pending, target);
        }).ToArray();
        var active = _bots.Count(bot => !bot.Living!.Dormant);
        return new(Hour, city.Population, warehouse, _botTarget,
            (_residentRatioTenThousandths / 10_000m).ToString("0.####", CultureInfo.InvariantCulture),
            active, _bots.Length - active, CityBuyerId.ToString("D"));
    }

    public static TradingWorld CreateCityWorld()
    {
        var world = new TradingWorld(LivingRules.Default, cityLaunch: true);
        var buyer = new Account(0) { PlayerId = CityBuyerId };
        world.InitializeLiving(buyer);
        world._players.Add(CityBuyerId, buyer);
        world._city = new(CityPopulation, 0, 0, 0, 0, ClothesCycleAnchorHour: 1,
            FloatingDemandAnchorHour: 0, FloatingGoods: EmptyFloatingGoods());
        return world;
    }

    private CityWarehouseOpening? ReadCityWarehouseTotals()
    {
        if (_city is not { } city) return null;
        var buyer = _players[CityBuyerId];
        return new(AvailableUnits(buyer, "ration"), AvailableUnits(buyer, "clothes"),
            city.RationsConsumed, city.ClothesConsumed,
            AvailableUnits(buyer, "fine-ration"), AvailableUnits(buyer, "fine-clothes"),
            AvailableUnits(buyer, "jewelry"), AvailableUnits(buyer, "decoration"),
            AvailableUnits(buyer, "fine-furnishing"),
            FloatingConsumed(city, "fine-ration"), FloatingConsumed(city, "fine-clothes"),
            FloatingConsumed(city, "jewelry"), FloatingConsumed(city, "decoration"),
            FloatingConsumed(city, "fine-furnishing"));
    }

    public CityWarehouseFlows? CompletedCityWarehouseFlows()
    {
        if (Hour == 0 || Hour % 24 != 0 || _cityOpening is not { } opening ||
            ReadCityWarehouseTotals() is not { } closing) return null;

        static (long received, long issued) Flow(int closingStock, int openingStock, long closingConsumed, long openingConsumed)
        {
            var issued = closingConsumed - openingConsumed;
            return (closingStock - openingStock + issued, issued);
        }

        var (rationsReceived, rationsIssued) = Flow(closing.Rations, opening.Rations, closing.RationsConsumed, opening.RationsConsumed);
        var (clothesReceived, clothesIssued) = Flow(closing.Clothes, opening.Clothes, closing.ClothesConsumed, opening.ClothesConsumed);
        var (fineRationReceived, fineRationIssued) = Flow(closing.FineRation, opening.FineRation,
            closing.FineRationConsumed, opening.FineRationConsumed);
        var (fineClothesReceived, fineClothesIssued) = Flow(closing.FineClothes, opening.FineClothes,
            closing.FineClothesConsumed, opening.FineClothesConsumed);
        var (jewelryReceived, jewelryIssued) = Flow(closing.Jewelry, opening.Jewelry, closing.JewelryConsumed, opening.JewelryConsumed);
        var (decorationReceived, decorationIssued) = Flow(closing.Decoration, opening.Decoration,
            closing.DecorationConsumed, opening.DecorationConsumed);
        var (fineFurnishingReceived, fineFurnishingIssued) = Flow(closing.FineFurnishing, opening.FineFurnishing,
            closing.FineFurnishingConsumed, opening.FineFurnishingConsumed);
        return new(rationsReceived, rationsIssued, clothesReceived, clothesIssued,
            fineRationReceived, fineRationIssued, fineClothesReceived, fineClothesIssued,
            jewelryReceived, jewelryIssued, decorationReceived, decorationIssued,
            fineFurnishingReceived, fineFurnishingIssued);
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

    private void UpgradeCityFloatingDemands()
    {
        if (_city is { FloatingGoods: not null }) return;
        if (_city is null) return;
        _city = _city with { FloatingGoods = EmptyFloatingGoods(), FloatingDemandAnchorHour = Hour };
    }

    private void AdvanceCity()
    {
        if (_city is null) return;
        var buyer = _players[CityBuyerId];
        var rationHour = (Hour - 1) % 24 == 0;
        if (rationHour)
        {
            LockCityPopulation();
            foreach (var item in CityDemandItems)
            {
                var market = GetMarket(item);
                if (buyer.Orders.Values.SingleOrDefault(order => order.Market == market) is { } stale)
                    Cancel(stale);
                _city = RefreshDemand(buyer, item);
                SatisfyCityDemand(buyer, item, AvailableUnits(buyer, item));
            }
        }
        if (Phase is not ("auction" or "continuous")) return;
        foreach (var item in CityDemandItems)
        {
            var market = GetMarket(item);
            var order = buyer.Orders.Values.SingleOrDefault(order => order.Market == market);
            var stock = AvailableUnits(buyer, item);
            var dailyDemand = CityLongRunDailyDemand(_city.Population, item);
            var needed = CityBidQuantity(item, stock);
            if (dailyDemand <= 0m) continue;
            var price = CityBidPrice(market, stock / dailyDemand);
            if (order is not null && order.LimitPrice == price && order.Remaining <= needed) continue;
            if (order is not null) Cancel(order);
            if (price is not { } limit) continue;
            var quantity = (int)Math.Min(needed, long.MaxValue / limit);
            while (quantity > 0 && Rejection(buyer, market, true, quantity, limit) is not null) quantity--;
            if (quantity > 0) Submit(buyer, market, true, quantity, limit);
        }
    }

    private CityConsumptionSnapshot RefreshDemand(Account buyer, string item)
    {
        var city = _city!;
        if (city.Population <= 0)
        {
            return item switch
            {
                "ration" => city with { RationsNeeded = 0 },
                "clothes" => city with { ClothesNeeded = 0 },
                _ when city.FloatingGoods is { } zeroGoods => city with
                {
                    FloatingGoods = zeroGoods.Select(entry => entry.Item == item ? entry with { Needed = 0 } : entry).ToArray(),
                },
                _ => city,
            };
        }

        if (item == "ration") return city with { RationsNeeded = city.Population };
        if (item == "clothes") return city with { ClothesNeeded = CityDailyClothingDemand(Hour, city.Population) };
        if (_city!.FloatingGoods is not { } goods ||
            _city.FloatingDemandAnchorHour is { } anchor && Hour <= anchor)
            return city;

        var state = goods.Single(entry => entry.Item == item);
        var increment = CityFloatingMilliIncrement(Hour, item, city.Population);
        var needed = CityFloatingDemandIssue(state.RemainderMilli, increment, out var remainder);
        var next = goods.Select(entry => entry.Item == item
            ? entry with { Needed = needed, RemainderMilli = remainder }
            : entry).ToArray();
        return city with { FloatingGoods = next };
    }

    private void LockCityPopulation()
    {
        if (_city is null) return;
        _city = _city with { Population = ProjectLockedResidents(_botTarget, _residentRatioTenThousandths) };
    }

    private int ProjectLockedResidents(int botTarget, int residentRatioTenThousandths)
    {
        var residents = decimal.Round((_activePlayers + botTarget) * (residentRatioTenThousandths / 10_000m),
            0, MidpointRounding.AwayFromZero);
        return (int)residents;
    }

    private void RescaleCityWarehouseStock(int oldPopulation, int newPopulation)
    {
        if (!_players.TryGetValue(CityBuyerId, out var buyer)) return;
        foreach (var item in CityDemandItems)
        {
            var held = AvailableUnits(buyer, item);
            if (held == 0) continue;
            var scaled = (int)decimal.Round(held * newPopulation / (decimal)oldPopulation, 0, MidpointRounding.AwayFromZero);
            if (scaled != held) ReplaceCityBuyerStock(buyer, item, scaled);
        }
    }

    public readonly record struct CityStockChange(string Item, int BeforeQuantity, int AfterQuantity);

    public CityStockChange[] SetCityStock(Guid cityId, IReadOnlyList<(string Item, int Quantity)> lines)
    {
        if (lines is null || lines.Count == 0) throw new TradingException("invalid_input", "invalid_input");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (item, quantity) in lines)
        {
            if (item is null || !seen.Add(item)) throw new TradingException("invalid_input", "invalid_input");
            if (!IsCityDemandItem(item) || quantity < 0) throw new TradingException("invalid_input", "invalid_input");
        }
        if (cityId != CityBuyerId || CityOverview() is null) throw new TradingException("invalid_input", "invalid_input");

        var buyer = _players[CityBuyerId];
        var plan = new (string Item, int Before, int Quantity, int Holding, int Current)[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var (item, quantity) = lines[i];
            var reserved = buyer.ReservedSells.GetValueOrDefault(item);
            int holding;
            try { holding = checked(quantity + reserved); }
            catch (OverflowException) { throw new TradingException("invalid_input", "invalid_input"); }
            plan[i] = (item, AvailableUnits(buyer, item), quantity, holding, buyer.Holdings.GetValueOrDefault(item).Quantity);
        }
        foreach (var step in plan)
        {
            if (step.Holding == step.Current) continue;
            ReplaceCityBuyerStock(buyer, step.Item, step.Holding, "admin-stock");
        }
        return plan.Select(step => new CityStockChange(step.Item, step.Before, step.Quantity)).ToArray();
    }

    private static bool IsCityDemandItem(string item)
    {
        foreach (var candidate in CityDemandItems)
            if (string.Equals(candidate, item, StringComparison.Ordinal)) return true;
        return false;
    }

    private void ReplaceCityBuyerStock(Account buyer, string item, int quantity, string origin = "population-rescale")
    {
        var life = buyer.Living!;
        if (quantity <= 0)
        {
            buyer.Holdings.Remove(item);
            life.Batches.Remove(item);
            return;
        }
        buyer.Holdings[item] = (quantity, null);
        life.Batches[item] = new LinkedList<LivingBatch>();
        life.Batches[item].AddLast(new LivingBatch(checked(++_lastBatchId), item, quantity, Hour, null, null,
            origin, [], 0));
    }

    private int CityBidQuantity(string item, int stock)
    {
        var dailyDemand = CityLongRunDailyDemand(_city!.Population, item);
        var target = CityReserveTarget(dailyDemand);
        var unmet = PendingDemand(_city, item);
        var oneDay = CityOneDayDemand(dailyDemand);
        return unmet + Math.Min(Math.Max(0, target - stock), oneDay);
    }

    private static int CityOneDayDemand(decimal dailyDemand)
    {
        var truncated = (int)dailyDemand;
        return dailyDemand > 0m && truncated == 0 ? 1 : truncated;
    }

    private static int CityReserveTarget(decimal dailyDemand)
    {
        var target = (int)decimal.Round(CityReserveDays * dailyDemand, 0, MidpointRounding.AwayFromZero);
        return dailyDemand > 0m && target == 0 ? 1 : target;
    }

    private static int PendingDemand(CityConsumptionSnapshot city, string item) => item switch
    {
        "ration" => city.RationsNeeded,
        "clothes" => city.ClothesNeeded,
        _ => city.FloatingGoods?.Single(entry => entry.Item == item).Needed ?? 0,
    };

    private static long FloatingConsumed(CityConsumptionSnapshot city, string item) =>
        city.FloatingGoods?.Single(entry => entry.Item == item).Consumed ?? 0;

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
        var needed = PendingDemand(city, item);
        var consumed = Math.Min(needed, available);
        if (consumed == 0) return;
        UseUnits(buyer, item, consumed);
        _city = item switch
        {
            "ration" => city with { RationsNeeded = needed - consumed, RationsConsumed = city.RationsConsumed + consumed },
            "clothes" => city with { ClothesNeeded = needed - consumed, ClothesConsumed = city.ClothesConsumed + consumed },
            _ => city with
            {
                FloatingGoods = city.FloatingGoods!.Select(entry => entry.Item == item
                    ? entry with { Needed = needed - consumed, Consumed = entry.Consumed + consumed }
                    : entry).ToArray(),
            },
        };
    }
}