namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int BotRawInventoryLimit = 999;

    private void AdvanceLiving(Random random)
    {
        AdvanceHousingHour();
        foreach (var account in LivingAccounts()) CompleteLivingJob(account);
        AdvanceCity();
        if (_city is not null)
            foreach (var bot in _bots) ObserveBotQuotes(bot);
        foreach (var bot in _bots) ActLivingBot(bot, random);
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

    private void CollectBotInputs(string item, HashSet<string> inputs)
    {
        if (!inputs.Add(item) || !_livingRecipes.TryGetValue(item, out var recipe)) return;
        foreach (var input in recipe.Inputs) CollectBotInputs(input.Item, inputs);
        if (recipe.Tool is { } tool) CollectBotInputs(tool, inputs);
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
        StartLivingJob(bot, batch, 1);
    }

    private void ObserveBotQuotes(Account bot)
    {
        var (percent, hours) = BotResponse(bot);
        var streaks = bot.Living!.BotQuoteStreaks;
        foreach (var market in _markets)
        {
            var value = (Int128)_livingItems[market.Category].InitialPrice;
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

    private void StartFundingBatch(Account bot, HashSet<string> inputs)
    {
        var recipe = _livingRecipes.Values.Where(recipe => _livingItems[recipe.Item].Kind == LivingItemKind.Raw &&
                FundingSurplus(bot, recipe.Item, inputs) < BotRawInventoryLimit &&
                JobRejection(bot, recipe, 1) is null)
            .MaxBy(recipe => (GetMarket(recipe.Item).Bids.Min is not null, !inputs.Contains(recipe.Item),
                (Int128)(GetMarket(recipe.Item).Bids.Min?.LimitPrice ?? _livingItems[recipe.Item].InitialPrice) *
                    recipe.Quantity / recipe.Hours));
        if (recipe is not null) StartLivingJob(bot, recipe, 1);
    }

    private long BotInputQuantity(string item, HashSet<string> inputs) =>
        inputs.Where(_livingRecipes.ContainsKey).SelectMany(id => _livingRecipes[id].Inputs)
            .Where(input => input.Item == item).Sum(input => (long)input.Quantity);

    private long FundingSurplus(Account bot, string item, HashSet<string> inputs) =>
        AvailableUnits(bot, item) - BotInputQuantity(item, inputs);

    private bool TryProcureBotInput(Account bot, HashSet<string> inputs, bool discountOnly)
    {
        foreach (var market in _markets)
        {
            var item = market.Category;
            if (!inputs.Contains(item)) continue;
            var ask = market.Asks.FirstOrDefault(order => order.Owner != bot);
            if (discountOnly && (ask is null || BotSignal(bot, item) >= 0)) continue;
            if (!discountOnly && ask is not null) continue;
            var required = BotInputQuantity(item, inputs);
            foreach (var recipe in _livingRecipes.Values.Where(recipe => inputs.Contains(recipe.Item) && recipe.Tool == item))
            {
                if (!HasRecipeTool(bot, recipe, item, 1))
                    required = Math.Max(required, (long)AvailableUnits(bot, item) + 1);
            }
            var quantity = (int)Math.Min(ask?.Remaining ?? 4, required - AvailableUnits(bot, item) - PendingOutput(bot, item));
            var price = ask?.LimitPrice ?? Math.Clamp(_livingItems[item].InitialPrice, market.LowerLimit, market.UpperLimit);
            if (quantity <= 0 || Rejection(bot, market, true, quantity, price) is not null) continue;
            Submit(bot, market, true, quantity, price);
            return true;
        }
        return false;
    }

    private bool TrySellBotInventory(Account bot, HashSet<string> inputs)
    {
        var funding = bot.Living!.BotFunding;
        foreach (var market in _markets.OrderByDescending(market => market.Bids.FirstOrDefault(order => order.Owner != bot) is not null)
            .ThenByDescending(market => BotSignal(bot, market.Category)))
        {
            var kind = _livingItems[market.Category].Kind;
            if (kind == LivingItemKind.Housing ||
                (funding ? kind != LivingItemKind.Raw : inputs.Contains(market.Category) || BotSignal(bot, market.Category) < 0))
                continue;
            var available = funding ? FundingSurplus(bot, market.Category, inputs) : AvailableUnits(bot, market.Category);
            if (available <= 0) continue;
            var externalBid = market.Bids.FirstOrDefault(order => order.Owner != bot);
            var reference = _livingItems[market.Category].InitialPrice;
            var price = externalBid is not null && (funding || externalBid.LimitPrice >= reference)
                ? externalBid.LimitPrice : Math.Clamp(reference, market.LowerLimit, market.UpperLimit);
            var quantity = (int)Math.Min(available, externalBid?.Remaining ?? 4);
            if (Rejection(bot, market, false, quantity, price) is not null) continue;
            Submit(bot, market, false, quantity, price);
            return true;
        }
        return false;
    }

    private void ActLivingBot(Account bot, Random random)
    {
        foreach (var order in bot.Orders.Values.ToArray()) Cancel(order);
        var life = bot.Living!;
        var wealthy = bot.AvailableCash >= 15_000;
        var inputs = new HashSet<string>(StringComparer.Ordinal);
        var target = life.BotProductionTarget;
        if (target is not null) CollectBotInputs(target, inputs);
        var procured = _city is not null && Phase == "continuous" && !life.BotFunding &&
            TryProcureBotInput(bot, inputs, discountOnly: true);

        if (life.Job is null && life.BotProductionTarget is { } goal)
        {
            if (NextBotBatch(bot, goal, out var needsCash) is { } next) StartBotBatch(bot, goal, next);
            else if (needsCash)
            {
                life.BotFunding = true;
                StartFundingBatch(bot, inputs);
            }
            else
            {
                life.BotProductionTarget = null;
                life.BotFunding = false;
            }
        }

        if (life.Job is null && !life.BotFunding)
        {
            string? chosenTarget = null;
            LivingRecipe? chosen = null;
            var fundChosenTarget = false;
            var best = double.NegativeInfinity;
            foreach (var recipe in _livingRecipes.Values)
            {
                if (_livingItems[recipe.Item].Kind == LivingItemKind.Housing) continue;
                var held = AvailableUnits(bot, recipe.Item);
                var raw = _livingItems[recipe.Item].Kind == LivingItemKind.Raw;
                if (held >= (raw ? BotRawInventoryLimit : recipe.Item == "ration" ? 8 : 3)) continue;
                var score = random.NextDouble() + (raw ? wealthy ? 0 : 0.8 : wealthy ? 0.75 : 0) - held * 0.025;
                if (_city is not null)
                {
                    var signal = BotSignal(bot, recipe.Item);
                    if (signal < 0) continue;
                    var bid = GetMarket(recipe.Item).Bids.Min;
                    if (bid is not null) score += held == 0 ? 1 : 0.25;
                    score += signal;
                }
                if (recipe.Item == "ration" && held <= 1) score += 0.55;
                else if (recipe.Item == "farm-tool" && FindTool(life, "farm-tool", 1) is null && held == 0) score += 0.45;
                if (score <= best) continue;
                var batch = NextBotBatch(bot, recipe.Item, out var needsCash);
                if (batch is null && (_city is null || !needsCash)) continue;
                (best, chosenTarget, chosen, fundChosenTarget) = (score, recipe.Item, batch, needsCash);
            }
            if (chosenTarget is not null && chosen is not null) StartBotBatch(bot, chosenTarget, chosen);
            else if (chosenTarget is not null && fundChosenTarget)
            {
                life.BotProductionTarget = chosenTarget;
                life.BotFunding = true;
                inputs.Clear();
                CollectBotInputs(chosenTarget, inputs);
                StartFundingBatch(bot, inputs);
            }
        }

        if (Phase == "closed") return;
        if (life.BotProductionTarget != target)
        {
            inputs.Clear();
            if (life.BotProductionTarget is { } pending) CollectBotInputs(pending, inputs);
        }
        if (_city is not null || life.BotFunding)
        {
            if (!procured && !TrySellBotInventory(bot, inputs) && !life.BotFunding)
                TryProcureBotInput(bot, inputs, discountOnly: false);
            return;
        }
        if (wealthy && random.Next(3) == 0)
        {
            var wanted = random.Next(10) switch
            {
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
            if (_livingItems[market.Category].Kind == LivingItemKind.Housing || inputs.Contains(market.Category)) continue;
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
