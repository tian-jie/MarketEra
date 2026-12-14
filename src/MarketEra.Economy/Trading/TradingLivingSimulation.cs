namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int BotRawInventoryLimit = 999;

    private void AdvanceLiving(Random random)
    {
        AdvanceHousingHour();
        foreach (var account in LivingAccounts())
        {
            var life = account.Living!;
            CompleteLivingJob(account);
            if (life.EquippedClothingId is { } id && !Wear(life, life.Assets[id], 1)) SetClothing(account, null);
        }
        foreach (var bot in _bots) ActLivingBot(bot, random);
        foreach (var account in LivingAccounts()) AdvanceMeal(account);
    }

    // Optional housing subsystem can attach its own hourly state and supply the daily tier and mood curve.
    partial void AdvanceHousingHour();
    partial void AssessHousing(Account account, ref int tier, ref int mood);

    private static long NextContinuousHour(long hour)
    {
        var time = hour % 24;
        return time switch
        {
            < ContinuousHour => checked(hour + ContinuousHour - time),
            >= CloseHour => checked(hour + 24 - time + ContinuousHour),
            _ => hour
        };
    }

    private void AdvanceMeal(Account account)
    {
        var life = account.Living!;
        if (life.Status.PendingMealHour is not null && (Phase == "continuous" || AvailableUnits(account, "ration") > 0))
        {
            AssessLivingDay(account);
            return;
        }
        if (life.Status.NextMealHour > Hour) return;
        var next = checked(Hour + _livingRules!.MealEveryHours);
        // Keep only the current interval's meal. A closed market may defer it to the next opening,
        // but never queue it for an opening at or after the following meal.
        if (AvailableUnits(account, "ration") == 0 && Phase != "continuous" && NextContinuousHour(Hour) < next)
        {
            life.Status = life.Status with { NextMealHour = next, PendingMealHour = Hour };
            return;
        }
        life.Status = life.Status with { NextMealHour = next };
        AssessLivingDay(account);
    }

    private void AssessLivingDay(Account account)
    {
        var life = account.Living!;
        var bought = AvailableUnits(account, "ration") == 0 && TryBuyMeal(account);
        var fed = AvailableUnits(account, "ration") > 0;
        // A just-purchased unit was appended by Fill; older units may all be reserved for sale.
        life.LastMealBatches = fed ? BatchInputs(UseUnits(account, "ration", 1, latest: bought)) : [];
        var status = life.Status;
        var foodTier = fed ? Math.Max(1, life.BonusFoodTier) : life.BonusFoodTier;
        life.BonusFoodTier = 0;
        var mood = Math.Clamp(status.Mood + (fed ? 4 : -12) + (status.ClothingTier > 0 ? 2 : -5), 0, 100);
        var housingTier = 0;
        AssessHousing(account, ref housingTier, ref mood);
        status = DeriveStatus(status with
        {
            Mood = Math.Clamp(mood, 0, 100), FoodTier = foodTier, HousingTier = housingTier,
            PendingMealHour = null, LastMealHour = Hour, LastMealSatisfied = fed
        });
        var performance = fed && status.ClothingTier > 0 && status.Mood >= 40 ? 1 : 0;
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

    private bool TryBuyMeal(Account buyer)
    {
        if (Phase != "continuous") return false;
        var market = GetMarket("ration");
        // The automatic order is immediate-or-cancel and may not trade against its owner's own asks.
        // Preserve the working asks and use normal price/time priority among other sellers.
        var ask = market.Asks.FirstOrDefault(order => order.Owner != buyer);
        if (ask is null || (Int128)ask.LimitPrice + Commission(ask.LimitPrice) > _livingRules!.MealBudget ||
            Rejection(buyer, market, true, 1, ask.LimitPrice) is not null) return false;
        var bid = new BookOrder(checked(++_lastOrderId), market, buyer, true, 1, ask.LimitPrice, Hour);
        Reserve(bid);
        Fill(bid, ask, ask.LimitPrice, FillKind.AggressiveBuy);
        return true;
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

    private void ActLivingBot(Account bot, Random random)
    {
        foreach (var order in bot.Orders.Values.ToArray()) Cancel(order);
        var life = bot.Living!;
        var wealthy = bot.AvailableCash >= 15_000;
        if (life.EquippedClothingId is null || (wealthy && life.Status.ClothingTier < 2 && AvailableUnits(bot, "fine-clothes") > 0))
        {
            var clothing = wealthy && AvailableUnits(bot, "fine-clothes") > 0 ? "fine-clothes" : "clothes";
            if (AvailableUnits(bot, clothing) > 0) EquipClothing(bot, clothing, null);
        }
        if (wealthy && life.BonusFoodTier == 0 && AvailableUnits(bot, "fine-ration") > 0 && random.Next(8) == 0)
            EatBonus(bot, _livingItems["fine-ration"]);
        if (wealthy && life.Status.Esteem == 0 && life.Status.ClothingTier > 0)
        {
            var luxury = bot.Holdings.Keys.FirstOrDefault(item => _livingItems[item].Kind == LivingItemKind.Luxury &&
                AvailableUnits(bot, item) > 0);
            if (luxury is not null) UseLuxury(bot, luxury);
        }

        if (life.Job is null)
        {
            LivingRecipe? chosen = null;
            var best = double.NegativeInfinity;
            foreach (var recipe in _livingRecipes.Values)
            {
                if (_livingItems[recipe.Item].Kind == LivingItemKind.Housing) continue;
                var held = AvailableUnits(bot, recipe.Item);
                var raw = _livingItems[recipe.Item].Kind == LivingItemKind.Raw;
                if (held >= (raw ? BotRawInventoryLimit : recipe.Item == "ration" ? 8 : 3) ||
                    JobRejection(bot, recipe, 1) is not null) continue;
                var score = random.NextDouble() + (raw ? wealthy ? 0 : 0.8 : wealthy ? 0.75 : 0) - held * 0.025;
                if (recipe.Item == "ration" && held <= 1) score += 0.55;
                else if (recipe.Item == "farm-tool" && FindTool(life, "farm-tool", 1) is null && held == 0) score += 0.45;
                else if (recipe.Item == "clothes" && life.EquippedClothingId is null) score += 0.35;
                if (score > best) (best, chosen) = (score, recipe);
            }
            if (chosen is not null) StartLivingJob(bot, chosen, 1);
        }

        if (Phase == "closed") return;
        if (wealthy && random.Next(3) == 0)
        {
            var wanted = random.Next(10) switch
            {
                0 => life.EquippedClothingId is null ? "clothes" : null,
                1 => life.Status.ClothingTier < 2 ? "fine-clothes" : null,
                2 => "fine-ration",
                3 => FindTool(life, "farm-tool", 1) is null ? "farm-tool" : null,
                4 => "ration",
                _ => _markets[random.Next(_markets.Length)].Category
            };
            if (wanted is not null && _livingItems[wanted].Kind != LivingItemKind.Housing &&
                AvailableUnits(bot, wanted) < (_livingItems[wanted].Kind == LivingItemKind.Raw ? 5 : 1))
            {
                var market = GetMarket(wanted);
                var price = market.Asks.Min?.LimitPrice ?? market.Price;
                var quantity = _livingItems[wanted].Kind == LivingItemKind.Raw ? 2 : 1;
                if (Rejection(bot, market, true, quantity, price) is null) Submit(bot, market, true, quantity, price);
                return;
            }
        }
        var start = random.Next(_markets.Length);
        for (var i = 0; i < _markets.Length; i++)
        {
            var market = _markets[(start + i) % _markets.Length];
            if (_livingItems[market.Category].Kind == LivingItemKind.Housing) continue;
            var retained = market.Category == "ration" ? 1 : wealthy && _livingItems[market.Category].Kind == LivingItemKind.Raw ? 4 : 0;
            var quantity = Math.Min(4, AvailableUnits(bot, market.Category) - retained);
            if (quantity <= 0) continue;
            var price = (long)Int128.Clamp((Int128)market.Price + random.NextInt64(-market.Price / 50, market.Price / 50 + 1),
                market.LowerLimit, market.UpperLimit);
            if (Rejection(bot, market, false, quantity, price) is null)
            {
                Submit(bot, market, false, quantity, price);
                return;
            }
        }
    }
}
