namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private sealed record BotOrderIntent(string Category, bool Buy, int Quantity, long Price);

    private void AdvanceLiving(Random random)
    {
        AdvanceHousingHour();
        foreach (var account in LivingAccounts()) CompleteLivingJob(account);
        AdvanceCity();
        if (_city is not null)
            foreach (var bot in _bots)
                if (!bot.Living!.Dormant) ObserveBotQuotes(bot);
        foreach (var bot in _bots)
            if (!bot.Living!.Dormant) ActLivingBot(bot, random);
    }

    partial void AdvanceHousingHour();

    private void ExpireLuxuries()
    {
        foreach (var account in LivingAccounts())
        {
            var life = account.Living!;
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

    private LivingRecipe? NextBotBatch(Account bot, string item, out bool needsCash)
    {
        needsCash = false;
        if (!_livingRecipes.TryGetValue(item, out var recipe) || _livingItems[item].Kind == LivingItemKind.Housing)
            return null;
        var rejection = JobRejection(bot, recipe, 1);
        if (rejection is null) return recipe;
        if (rejection == "insufficient_cash")
        {
            needsCash = true;
            return null;
        }
        if (rejection == "insufficient_inventory")
        {
            foreach (var input in recipe.Inputs)
                if (AvailableUnits(bot, input.Item) < input.Quantity)
                {
                    if (NextBotBatch(bot, input.Item, out var inputNeedsCash) is { } next) return next;
                    needsCash |= inputNeedsCash;
                }
        }
        if (rejection is "tool_required" or "insufficient_inventory" && recipe.Tool is { } tool &&
            !HasRecipeTool(bot, recipe, tool, 1) &&
            (recipe.ToolHours is not null || _livingItems[tool].DurabilityHours >= recipe.Hours))
        {
            var next = NextBotBatch(bot, tool, out var toolNeedsCash);
            needsCash |= toolNeedsCash;
            return next;
        }
        return null;
    }

    private void StartBotBatch(Account bot, string target, LivingRecipe batch)
    {
        bot.Living!.BotProductionTarget = batch.Item == target ? null : target;
        bot.Living.BotFunding = false;
        bot.Living.BotFundingIdleHours = 0;
        bot.Living.BotFundingStockMark = null;
        StartLivingJob(bot, batch, 1);
    }

    private long BotReferencePrice(Market market) => market.PreviousClose > 0
        ? market.PreviousClose
        : _livingItems[market.Category].InitialPrice;

    private void ObserveBotQuotes(Account bot)
    {
        var (percent, hours) = BotResponse(bot);
        var streaks = bot.Living!.BotQuoteStreaks;
        foreach (var market in _markets)
        {
            var value = (Int128)BotReferencePrice(market);
            var bid = market.Bids.FirstOrDefault(order => order.Owner != bot);
            var ask = market.Asks.FirstOrDefault(order => order.Owner != bot);
            var signal = bid is not null && (Int128)bid.LimitPrice * 100 >= value * (100 + percent)
                ? 1 : ask is not null && (Int128)ask.LimitPrice * 100 <= value * (100 - percent) ? -1 : 0;
            if (signal == 0) streaks.Remove(market.Category);
            else
            {
                var previous = streaks.GetValueOrDefault(market.Category);
                streaks[market.Category] = signal * Math.Min(hours, Math.Sign(previous) == signal ? Math.Abs(previous) + 1 : 1);
            }
        }
    }

    private static (int Percent, int Hours) BotResponse(Account bot) => bot.BotIndex % 2 == 0 ? (8, 2) : (15, 4);

    private int BotSignal(Account bot, string item)
    {
        var streak = bot.Living!.BotQuoteStreaks.GetValueOrDefault(item);
        return Math.Abs(streak) >= BotResponse(bot).Hours ? Math.Sign(streak) : 0;
    }

    private Dictionary<string, int> BotBatchNeeds(Account bot, string? target)
    {
        var needs = new Dictionary<string, int>(StringComparer.Ordinal);
        if (target is null || !_livingRecipes.TryGetValue(target, out var recipe)) return needs;
        ExpandBatchNeeds(bot, recipe, 1, needs);
        return needs;
    }

    private void ExpandBatchNeeds(Account bot, LivingRecipe recipe, int batches, Dictionary<string, int> needs)
    {
        foreach (var input in recipe.Inputs)
        {
            var required = input.Quantity * batches;
            var have = AvailableUnits(bot, input.Item) + PendingOutput(bot, input.Item);
            var shortfall = Math.Max(0, required - have);
            if (shortfall <= 0) continue;
            needs[input.Item] = needs.GetValueOrDefault(input.Item) + shortfall;
            if (_livingRecipes.TryGetValue(input.Item, out var child))
            {
                var childBatches = (int)Math.Ceiling((double)shortfall / child.Quantity);
                ExpandBatchNeeds(bot, child, childBatches, needs);
            }
        }
        if (recipe.Tool is { } tool && !HasRecipeTool(bot, recipe, tool, batches) &&
            _livingRecipes.TryGetValue(tool, out var toolRecipe))
            ExpandBatchNeeds(bot, toolRecipe, 1, needs);
    }

    private static int BotSellableSurplus(Account bot, string item, Dictionary<string, int> needs) =>
        Math.Max(0, AvailableUnits(bot, item) - needs.GetValueOrDefault(item));

    private int RecipeBatchOutput(string item) =>
        _livingRecipes.TryGetValue(item, out var recipe) ? recipe.Quantity : 1;

    private void StartFundingBatch(Account bot, string? target)
    {
        var needs = BotBatchNeeds(bot, target);
        var recipe = _livingRecipes.Values.Where(recipe => _livingItems[recipe.Item].Kind == LivingItemKind.Raw &&
                BotSellableSurplus(bot, recipe.Item, needs) < 24 * recipe.Quantity &&
                JobRejection(bot, recipe, 1) is null)
            .MaxBy(recipe => (GetMarket(recipe.Item).Bids.FirstOrDefault(order => order.Owner != bot) is not null,
                (Int128)BotReferencePrice(GetMarket(recipe.Item)) * recipe.Quantity / recipe.Hours));
        if (recipe is not null) StartLivingJob(bot, recipe, 1);
    }

    private BotOrderIntent? DesiredBotSell(Account bot)
    {
        var needs = BotBatchNeeds(bot, bot.Living!.BotProductionTarget);
        var candidates = new List<(string Item, int Surplus, Market Market, long BidPrice, int BidRemaining)>();
        foreach (var market in _markets)
        {
            var item = market.Category;
            if (_livingItems[item].Kind == LivingItemKind.Housing) continue;
            var surplus = BotSellableSurplus(bot, item, needs);
            if (surplus <= 0) continue;
            var externalBid = market.Bids.FirstOrDefault(order => order.Owner != bot);
            candidates.Add((item, surplus, market, externalBid?.LimitPrice ?? 0, externalBid?.Remaining ?? 0));
        }
        if (candidates.Count == 0) return null;

        var withBids = candidates.Where(candidate => candidate.BidPrice > 0)
            .Select(candidate =>
            {
                var batch = RecipeBatchOutput(candidate.Item);
                var cap = candidate.BidRemaining > 0 ? candidate.BidRemaining : batch;
                var quantity = (int)Math.Min(candidate.Surplus, Math.Min(batch, cap));
                return (candidate, quantity);
            })
            .Where(entry => entry.quantity > 0)
            .OrderByDescending(entry => (Int128)entry.candidate.BidPrice * entry.quantity)
            .ToArray();
        if (withBids.Length > 0)
        {
            var (pick, quantity) = withBids[0];
            return new(pick.Item, false, quantity, pick.BidPrice);
        }

        var largest = candidates.MaxBy(candidate => candidate.Surplus)!;
        var price = Math.Clamp(BotReferencePrice(largest.Market), largest.Market.LowerLimit, largest.Market.UpperLimit);
        var listed = (int)Math.Min(largest.Surplus, RecipeBatchOutput(largest.Item));
        return listed > 0 ? new(largest.Item, false, listed, price) : null;
    }

    private BotOrderIntent? DesiredBotBuy(Account bot)
    {
        var target = bot.Living!.BotProductionTarget;
        if (target is null) return null;
        var needs = BotBatchNeeds(bot, target);
        foreach (var (item, shortage) in needs.OrderByDescending(entry => entry.Value))
        {
            if (shortage <= 0) continue;
            var market = GetMarket(item);
            var reference = BotReferencePrice(market);
            var (percent, _) = BotResponse(bot);
            var willing = (long)Int128.Min((Int128)reference * (100 + percent) / 100, long.MaxValue);
            willing = Math.Clamp(willing, market.LowerLimit, market.UpperLimit);
            var ask = market.Asks.FirstOrDefault(order => order.Owner != bot);
            if (ask is not null)
            {
                if (ask.LimitPrice > willing) continue;
                var quantity = (int)Math.Min(shortage, ask.Remaining);
                return quantity > 0 ? new(item, true, quantity, ask.LimitPrice) : null;
            }
            var bidQuantity = (int)Math.Min(shortage, RecipeBatchOutput(item));
            var bidPrice = Math.Clamp(reference, market.LowerLimit, market.UpperLimit);
            return bidQuantity > 0 ? new(item, true, bidQuantity, bidPrice) : null;
        }
        return null;
    }

    private void ReconcileBotOrders(Account bot, BotOrderIntent? buy, BotOrderIntent? sell)
    {
        foreach (var order in bot.Orders.Values.ToArray())
        {
            var intent = order.Buy ? buy : sell;
            var keep = intent is not null && order.Market.Category == intent.Category && order.Buy == intent.Buy &&
                       order.LimitPrice == intent.Price && order.Remaining <= intent.Quantity;
            if (!keep) Cancel(order);
        }
        PlaceBotIntent(bot, sell);
        PlaceBotIntent(bot, buy);
    }

    private void PlaceBotIntent(Account bot, BotOrderIntent? intent)
    {
        if (intent is null) return;
        var market = GetMarket(intent.Category);
        if (bot.Orders.Values.Any(order => order.Market == market && order.Buy == intent.Buy &&
                order.LimitPrice == intent.Price && order.Remaining <= intent.Quantity))
            return;
        var quantity = intent.Quantity;
        while (quantity > 0 && Rejection(bot, market, intent.Buy, quantity, intent.Price) is not null) quantity--;
        if (quantity > 0) Submit(bot, market, intent.Buy, quantity, intent.Price);
    }

    private static int TotalHoldings(Account bot) => bot.Holdings.Values.Sum(holding => holding.Quantity);

    private int BotJobConsumptionThisHour(Account bot) => bot.Living?.Job is { StartedHour: var started } job && started == Hour
        ? job.Inputs.Sum(input => input.Quantity) : 0;

    private void AdvanceFundingIdle(Account bot)
    {
        var life = bot.Living!;
        if (!life.BotFunding) return;
        var total = TotalHoldings(bot);
        var consumption = BotJobConsumptionThisHour(bot);
        if (life.BotFundingStockMark is not { } mark)
        {
            life.BotFundingStockMark = total;
            return;
        }
        var baseline = mark + consumption;
        if (total < baseline) life.BotFundingIdleHours = 0;
        else
        {
            life.BotFundingIdleHours++;
            if (life.BotFundingIdleHours >= 6)
            {
                life.BotProductionTarget = null;
                life.BotFunding = false;
                life.BotFundingIdleHours = 0;
                life.BotFundingStockMark = null;
                return;
            }
        }
        life.BotFundingStockMark = total;
    }

    private void TrySelectBotTarget(Account bot, Random random)
    {
        var life = bot.Living!;
        if (life.Job is not null || life.BotFunding) return;
        if (_city is null) return;
        string? chosenTarget = null;
        LivingRecipe? chosen = null;
        var fundChosenTarget = false;
        var best = double.NegativeInfinity;
        foreach (var recipe in _livingRecipes.Values)
        {
            if (_livingItems[recipe.Item].Kind == LivingItemKind.Housing) continue;
            if (GetMarket(recipe.Item).Bids.FirstOrDefault(order => order.Owner != bot) is null) continue;
            var held = AvailableUnits(bot, recipe.Item);
            var raw = _livingItems[recipe.Item].Kind == LivingItemKind.Raw;
            if (held >= (raw ? 24 : 2) * recipe.Quantity) continue;
            var signal = BotSignal(bot, recipe.Item);
            if (signal < 0) continue;
            var score = random.NextDouble() * 0.01 + signal;
            if (score <= best) continue;
            var batch = NextBotBatch(bot, recipe.Item, out var needsCash);
            if (batch is null && !needsCash) continue;
            (best, chosenTarget, chosen, fundChosenTarget) = (score, recipe.Item, batch, needsCash);
        }
        if (chosenTarget is not null && chosen is not null) StartBotBatch(bot, chosenTarget, chosen);
        else if (chosenTarget is not null && fundChosenTarget)
        {
            life.BotProductionTarget = chosenTarget;
            life.BotFunding = true;
        }
    }

    private void ContinueFundedBotWork(Account bot)
    {
        var life = bot.Living!;
        if (life.Job is not null || life.BotProductionTarget is not { } goal) return;
        if (NextBotBatch(bot, goal, out var needsCash) is { } next)
        {
            if (life.BotFunding && bot.AvailableCash >= next.Fee)
            {
                StartBotBatch(bot, goal, next);
                return;
            }
            if (!life.BotFunding) StartBotBatch(bot, goal, next);
            return;
        }
        if (needsCash) life.BotFunding = true;
        else if (life.BotFunding)
        {
            life.BotProductionTarget = null;
            life.BotFunding = false;
            life.BotFundingIdleHours = 0;
            life.BotFundingStockMark = null;
        }
        else life.BotProductionTarget = null;

        if (life.Job is null && life.BotFunding)
            StartFundingBatch(bot, goal);
    }

    private void ActLivingBot(Account bot, Random random)
    {
        var life = bot.Living!;
        if (life.Job is null && life.BotProductionTarget is { } goal && !life.BotFunding)
        {
            if (NextBotBatch(bot, goal, out var needsCash) is { } next) StartBotBatch(bot, goal, next);
            else if (needsCash) life.BotFunding = true;
            else life.BotProductionTarget = null;
        }

        if (life.Job is null && !life.BotFunding && life.BotProductionTarget is null)
            TrySelectBotTarget(bot, random);

        if (Phase == "closed") return;

        if (_city is not null)
        {
            var sell = DesiredBotSell(bot);
            var buy = life.BotFunding ? null : DesiredBotBuy(bot);
            ReconcileBotOrders(bot, buy, sell);
            AdvanceFundingIdle(bot);
            ContinueFundedBotWork(bot);
        }

        if (life.Job is null && !life.BotFunding && life.BotProductionTarget is null)
            TrySelectBotTarget(bot, random);
    }
}