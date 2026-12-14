namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    // The city settles once per game day, right after the continuous session opens,
    // so procurement can take existing asks at once and post the remainder as bids.
    private const int CitySettlementHour = 7;
    private const int CityDayRecordLimit = 365;

    private void AdvanceLiving(Random random)
    {
        AdvanceHousingHour();
        foreach (var account in LivingAccounts())
        {
            var life = account.Living!;
            CompleteLivingJob(account);
            if (life.EquippedClothingId is { } id && !Wear(life, life.Assets[id], 1)) SetClothing(account, null);
        }
        if (Hour % 24 == 0)
            foreach (var account in LivingAccounts()) AssessLivingDay(account);
    }

    // Optional housing subsystem can attach its own hourly state and supply the daily tier and mood curve.
    partial void AdvanceHousingHour();
    partial void AssessHousing(Account account, ref int tier, ref int mood);

    private void AssessLivingDay(Account account)
    {
        var life = account.Living!;
        var status = life.Status;
        var foodTier = life.BonusFoodTier;
        life.BonusFoodTier = 0;
        var mood = Math.Clamp(status.Mood + (status.ClothingTier > 0 ? 2 : -5), 0, 100);
        var housingTier = 0;
        AssessHousing(account, ref housingTier, ref mood);
        status = DeriveStatus(status with
        {
            Mood = Math.Clamp(mood, 0, 100), FoodTier = foodTier, HousingTier = housingTier,
        });
        var performance = status.ClothingTier > 0 && status.Mood >= 40 ? 1 : 0;
        if (performance == 1 && status.Mood >= 65 && status.Appearance >= 3) performance = 2;
        if (performance > 0) performance = Math.Min(3, performance + status.Esteem);
        var rules = _livingRules!;
        if (performance > status.SocialStatus)
        {
            var days = status.PromotionDays + 1;
            status = days >= rules.StatusPromotionDays
                ? status with { SocialStatus = status.SocialStatus + 1, PromotionDays = 0, GraceDaysRemaining = 0 }
                : status with { PromotionDays = days, GraceDaysRemaining = 0 };
        }
        else if (performance < status.SocialStatus)
        {
            var grace = status.GraceDaysRemaining == 0 ? rules.StatusGraceDays : status.GraceDaysRemaining - 1;
            status = status with { PromotionDays = 0, GraceDaysRemaining = grace,
                SocialStatus = grace == 0 ? status.SocialStatus - 1 : status.SocialStatus };
        }
        else status = status with { PromotionDays = 0, GraceDaysRemaining = 0 };
        life.Status = status;
    }

    private void EatBonus(Account account, LivingItem food)
    {
        if (AvailableUnits(account, food.Id) == 0) throw LivingError("insufficient_inventory", "No available food of this kind.");
        UseUnits(account, food.Id, 1);
        var life = account.Living!;
        life.BonusFoodTier = Math.Max(life.BonusFoodTier, food.Tier);
        life.Status = DeriveStatus(life.Status with { FoodTier = Math.Max(life.Status.FoodTier, food.Tier),
            Mood = Math.Min(100, life.Status.Mood + 8) });
    }

    private void UseLuxury(Account account, string item)
    {
        var life = account.Living!;
        if (life.Status.Esteem > 0) throw LivingError("luxury_active", "A luxury benefit is already active.");
        if (AvailableUnits(account, item) == 0) throw LivingError("insufficient_inventory", "No available luxury item of this kind.");
        var (held, basis) = account.Holdings[item];
        var batch = UseUnits(account, item, 1)[0];
        var design = batch.DurabilityHours > 0 ? batch.DurabilityHours : LivingRules.DefaultLuxuryDurabilityHours;
        var expires = checked(batch.ProducedHour + design);
        var source = BatchInput(batch);
        var originalCost = basis is { } cost ? cost - ProportionalCost(cost, held - 1, held) : (decimal?)null;
        var asset = new LivingAsset(checked(++_lastAssetId), item, batch.Id, checked((int)(expires - Hour)), design,
            Source: source, OriginalBatch: batch, OriginalCost: originalCost);
        life.Assets.Add(asset.Id, asset);
        life.LastLuxuryUse = new(Hour, expires, source, asset.Id);
        life.Status = life.Status with { Esteem = 1 };
    }

    private void StopLuxury(Account account)
    {
        var life = account.Living!;
        if (life.Status.Esteem == 0 || life.LastLuxuryUse?.AssetId is not { } id ||
            !life.Assets.TryGetValue(id, out var asset) || asset.OriginalBatch is not { } batch)
            throw LivingError("luxury_inactive", "No active luxury item can be stopped.");
        var (held, basis) = account.Holdings.GetValueOrDefault(asset.Item);
        if (held == int.MaxValue) throw LivingError("limit_exceeded", "No space remains for the luxury item.");
        account.Holdings[asset.Item] = (held + 1,
            held == 0 ? asset.OriginalCost : basis is { } cost && asset.OriginalCost is { } original ? cost + original : null);
        AddBatch(account, batch);
        life.Assets.Remove(id);
        life.LastLuxuryUse = null;
        life.Status = life.Status with { Esteem = 0 };
    }

    private void ExpireLuxuries()
    {
        foreach (var account in LivingAccounts())
        {
            var life = account.Living!;
            if (life.LastLuxuryUse is { } active)
            {
                if (active.ExpiresHour <= Hour)
                {
                    if (active.AssetId is { } id) life.Assets.Remove(id);
                    life.LastLuxuryUse = null;
                    life.Status = life.Status with { Esteem = 0 };
                }
                else if (active.AssetId is { } id && life.Assets.TryGetValue(id, out var asset))
                    life.Assets[id] = asset with { RemainingHours = checked((int)(active.ExpiresHour - Hour)) };
            }
            foreach (var (item, batches) in life.Batches.ToArray())
            {
                if (_livingItems[item].Kind != LivingItemKind.Luxury) continue;
                var expired = batches.Where(batch => (Int128)batch.ProducedHour +
                    (batch.DurabilityHours > 0 ? batch.DurabilityHours : LivingRules.DefaultLuxuryDurabilityHours) <= Hour).ToArray();
                if (expired.Length == 0) continue;
                foreach (var order in account.Orders.Values.Where(order => !order.Buy && order.Market.Category == item).ToArray())
                    Cancel(order);
                var (held, basis) = account.Holdings[item];
                var remaining = held - expired.Sum(batch => batch.Quantity);
                if (remaining == 0) account.Holdings.Remove(item);
                else account.Holdings[item] = (remaining, basis is { } cost ? ProportionalCost(cost, remaining, held) : null);
                foreach (var batch in expired) batches.Remove(batch);
                if (batches.Count == 0) life.Batches.Remove(item);
            }
        }
    }

    private static LivingStatus DeriveStatus(LivingStatus status)
    {
        var appearance = status.FoodTier + status.ClothingTier + status.HousingTier;
        var need = status.Mood >= 65 && appearance >= 3 ? 3 : status.Mood >= 35 && appearance >= 2 ? 2 : 1;
        return status with { Appearance = appearance, NeedLevel = need };
    }

    // ---- Virtual city demand ----

    private void AdvanceCity(Random random)
    {
        if (_livingRules?.City is not { } config) return;
        if (Hour % 24 != CitySettlementHour) return;
        var day = Hour / 24;
        var residents = checked(ActivePlayerCount() * config.ResidentsPerPlayer);
        var tax = checked((long)residents * config.TaxFenPerResidentDay);
        _city.Cash = checked(_city.Cash + tax);
        var items = new List<CityItemDay>();
        foreach (var rule in config.Consumption!)
        {
            var demand = CityDemand(rule, residents, random);
            var held = AvailableUnits(_city, rule.Item);
            var consumed = Math.Min(demand, held);
            if (consumed > 0) UseUnits(_city, rule.Item, consumed);
            var (buyOrderId, buyQuantity, buyLimitPrice) = ProcureCity(rule, residents, config);
            items.Add(new(rule.Item, demand, consumed, demand - consumed,
                _city.Holdings.GetValueOrDefault(rule.Item).Quantity, buyOrderId, buyQuantity, buyLimitPrice));
        }
        _cityDays = [.. _cityDays, new CityDayRecord(day, residents, tax, items.ToArray())];
        if (_cityDays.Length > CityDayRecordLimit) _cityDays = _cityDays[^CityDayRecordLimit..];
    }

    private int ActivePlayerCount()
    {
        var window = _livingRules?.City?.ActivePlayerWindowDays ?? 7;
        return _players.Values.Count(player => Hour - player.LastActiveHour <= checked((long)window * 24));
    }

    private static int CityDemand(CityConsumptionRule rule, int residents, Random random)
    {
        if (residents <= 0) return 0;
        return rule.Mode switch
        {
            CityDemandMode.Daily => (int)decimal.Round(residents * rule.AmountPerResident, 0, MidpointRounding.AwayFromZero),
            CityDemandMode.Random => Enumerable.Range(0, residents).Count(_ => random.Next(rule.IntervalDays) == 0) *
                (int)decimal.Round(rule.AmountPerResident, 0, MidpointRounding.AwayFromZero),
            _ => 0
        };
    }

    private static double CityDailyExpectation(CityConsumptionRule rule, int residents) => rule.Mode switch
    {
        CityDemandMode.Daily => residents * (double)rule.AmountPerResident,
        CityDemandMode.Random => residents * (double)rule.AmountPerResident / rule.IntervalDays,
        _ => 0
    };

    // Procurement scales with urgency: near the stock floor the city buys the full
    // gap at a premium, near the ceiling both quantity and price fade toward zero.
    private (long? OrderId, int Quantity, long LimitPrice) ProcureCity(CityConsumptionRule rule, int residents,
        CityDemandConfig config)
    {
        var expected = CityDailyExpectation(rule, residents);
        if (expected <= 0) return (null, 0, 0);
        var market = GetMarket(rule.Item);
        var stock = _city.Holdings.GetValueOrDefault(rule.Item).Quantity;
        var cover = stock / expected;
        if (cover >= rule.MaxStockDays) return (null, 0, 0);
        var urgency = Math.Clamp((rule.MaxStockDays - cover) / (rule.MaxStockDays - rule.MinStockDays), 0, 1);
        var gap = rule.MaxStockDays * expected - stock;
        var quantity = Math.Max(1, (int)Math.Round(gap * urgency));
        var premium = config.ProcurementPremiumBps / 10_000.0;
        var price = (long)Math.Round(market.Price * (1 + urgency * premium));
        price = Math.Clamp(price, market.LowerLimit, market.UpperLimit);
        if (price < 1) price = 1;
        var affordable = (int)Math.Max(0, Math.Min(quantity, (_city.AvailableCash - 50) / price));
        while (affordable > 0 && Rejection(_city, market, true, affordable, price) is not null)
            affordable = affordable * 9 / 10;
        if (affordable <= 0) return (null, 0, price);
        var order = Submit(_city, market, true, affordable, price);
        return (order.Id, affordable, price);
    }
}
