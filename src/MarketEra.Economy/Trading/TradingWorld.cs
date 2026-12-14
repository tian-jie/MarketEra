namespace MarketEra.Economy.Trading;

// The host owns synchronization, scheduling, and snapshot persistence.
public sealed partial class TradingWorld
{
    private const int AuctionHour = 6;
    private const int ContinuousHour = 7;
    private const int CloseHour = 22;
    private const int BotCount = 10_000;
    private const int BotStartingQuantity = 1_000;
    private const long PlayerStartingCash = 10_000L * 100;
    private const long BotStartingCash = 9_999_999L * 100;

    private static readonly (string Category, long InitialPrice)[] Products =
        [("grain", 10_000), ("cloth", 15_000), ("iron", 20_000)];

    private Market[] _markets;
    private readonly Dictionary<Guid, Account> _players = new();
    private readonly Account[] _bots;
    private long _lastOrderId;

    public TradingWorld()
    {
        _markets = Products.Select(product => new Market(new TradingMarketSnapshot(
            product.Category, product.InitialPrice, 0, 0, 0, [new(0, product.InitialPrice)]), Hour)).ToArray();
        _bots = Enumerable.Range(0, BotCount).Select(NewBot).ToArray();
    }

    public TradingWorld(TradingSnapshot snapshot, bool replenishBots = false)
    {
        Hour = snapshot.Hour;
        _lastOrderId = snapshot.LastOrderId;
        var markets = snapshot.Markets.ToDictionary(market => market.Category, StringComparer.Ordinal);
        _markets = snapshot.Living is null
            ? Products.Select(product => new Market(markets[product.Category], Hour)).ToArray()
            : snapshot.Markets.Select(market => new Market(market, Hour)).ToArray();
        foreach (var player in snapshot.Players)
            _players.Add(player.Id, new Account(player.Portfolio) { PlayerId = player.Id, Trades = (player.Trades ?? []).Select(CopyFill).ToList() });
        var botCount = replenishBots && snapshot.Living is null ? Math.Max(BotCount, snapshot.Bots.Length) : snapshot.Bots.Length;
        _bots = Enumerable.Range(0, botCount).Select(index => index >= snapshot.Bots.Length
            ? NewBot(index)
            : new Account(snapshot.Bots[index]) { BotIndex = index }).ToArray();
        if (snapshot.Living is { } living)
        {
            RestoreLiving(living);
            _markets = [.. _markets, .. _livingItems.Values.Where(item => !markets.ContainsKey(item.Id)).Select(NewLivingMarket)];
        }
        foreach (var saved in snapshot.Orders ?? [])
        {
            var order = saved.Order;
            var account = saved.PlayerId is { } playerId ? _players[playerId] : _bots[saved.BotIndex!.Value];
            var live = new BookOrder(order.Id, GetMarket(order.Category), account, order.Side == "buy",
                order.Quantity, order.LimitPrice, order.Hour)
            {
                Remaining = order.Remaining,
                FilledNotional = saved.FilledNotional
            };
            Reserve(live);
            account.Orders.Add(order.Id, live);
            live.Market.Book(live.Buy).Add(live);
            _lastOrderId = Math.Max(_lastOrderId, order.Id);
        }
        if (_livingRules is not null) ExpireLuxuries();
    }

    private static Account NewBot(int index)
    {
        var bot = new Account(BotStartingCash) { BotIndex = index };
        SetBotStartingInventory(bot);
        return bot;
    }

    private static void SetBotStartingInventory(Account bot)
    {
        foreach (var product in Products)
            if (bot.Holdings.GetValueOrDefault(product.Category).Quantity != BotStartingQuantity)
                bot.Holdings[product.Category] = (BotStartingQuantity, null);
    }

    public long Hour { get; private set; }
    public string Phase => (Hour % 24) switch
    {
        AuctionHour => "auction", >= ContinuousHour and < CloseHour => "continuous", _ => "closed"
    };
    public int BotPopulation => _bots.Length;

    public TradingSnapshot Capture() => new(
        Hour,
        _markets.Select(market => market.Capture()).ToArray(),
        _players.Select(player => new TradingPlayerSnapshot(player.Key, player.Value.Capture(), player.Value.Trades!.Select(CopyFill).ToArray())).ToArray(),
        _bots.Select(bot => bot.Capture()).ToArray(),
        _markets.SelectMany(market => market.Bids.Concat(market.Asks)).OrderBy(order => order.Id)
            .Select(order => new TradingOrderSnapshot(View(order), order.Owner.PlayerId, order.Owner.BotIndex, order.FilledNotional)).ToArray(),
        _lastOrderId, Living: CaptureLiving());

    public IReadOnlyList<TradingQuote> Quotes() => _markets.Select(market => market.Quote()).ToArray();

    public IReadOnlyList<TradingHistoryPoint> History(string category) => GetMarket(category).History.ToArray();

    public TradingChart Chart(string category) => GetMarket(category).Chart(Hour / 24);

    public Guid AddPlayer()
    {
        var id = Guid.NewGuid();
        var account = new Account(PlayerStartingCash) { PlayerId = id, Trades = [] };
        if (_livingRules is not null) InitializeLiving(account);
        _players.Add(id, account);
        return id;
    }

    public TradingPortfolioDetail Portfolio(Guid playerId)
    {
        var account = GetPlayer(playerId);
        var positions = new List<TradingPosition>(_markets.Length);
        foreach (var market in _markets)
        {
            if (!account.Holdings.TryGetValue(market.Category, out var holding)) continue;
            var bestBid = market.Bids.Min?.LimitPrice;
            var valuationPrice = bestBid ?? market.Price;
            var marketValue = (Int128)valuationPrice * holding.Quantity;
            var cost = holding.CostBasis;
            Int128? totalCost = cost is { } basis ? RoundFen(basis) : null;
            decimal? percent = cost is > 0 ? (((decimal)marketValue - cost.Value) / cost.Value) * 100 : null;
            positions.Add(new(market.Category, holding.Quantity, totalCost, cost / holding.Quantity,
                valuationPrice, marketValue, marketValue - totalCost, percent,
                holding.Quantity - account.ReservedSells.GetValueOrDefault(market.Category), bestBid is null));
        }
        return new(account.Cash, positions.ToArray(), account.AvailableCash);
    }

    public TradingFillPage TradeHistory(Guid playerId, int offset, int limit)
    {
        var trades = GetPlayer(playerId).Trades!;
        if (offset < 0 || limit <= 0)
            throw new TradingException("invalid_input", "Use a nonnegative offset and a positive limit.");
        if (offset >= trades.Count) return new([], null);

        var count = Math.Min(limit, trades.Count - offset);
        var page = new TradingFill[count];
        for (var i = 0; i < count; i++)
            page[i] = CopyFill(trades[trades.Count - 1 - offset - i]);
        var next = offset + count;
        return new(page, next < trades.Count ? next : null);
    }

    public TradingOrder PlaceOrder(Guid playerId, string category, string side, int quantity, long limitPrice)
    {
        if (quantity <= 0 || limitPrice <= 0 || side is not ("buy" or "sell"))
            throw new TradingException("invalid_input", "Use side 'buy' or 'sell' and a positive quantity and limit price.");

        var market = GetMarket(category);
        var account = GetPlayer(playerId);
        var buy = side == "buy";
        if (limitPrice < market.LowerLimit || limitPrice > market.UpperLimit)
            throw new TradingException("price_out_of_band", "The limit price is outside the daily price band.");
        var rejection = Rejection(account, market, buy, quantity, limitPrice);
        if (rejection is { } error)
            throw new TradingException(error.Code, error.Message);
        return View(Submit(account, market, buy, quantity, limitPrice));
    }

    public IReadOnlyList<TradingOrder> Orders(Guid playerId) => GetPlayer(playerId).Orders.Values
        .OrderBy(order => order.Id).Select(View).ToArray();

    public TradingOrder CancelOrder(Guid playerId, long orderId)
    {
        if (!GetPlayer(playerId).Orders.TryGetValue(orderId, out var order))
            throw new TradingException("order_not_found", "No active order with that ID belongs to this player.");
        Cancel(order);
        return View(order);
    }

    public void AdvanceHour()
    {
        Hour = checked(Hour + 1);
        if (_livingRules is not null) ExpireLuxuries();
        switch (Hour % 24)
        {
            case 0:
                foreach (var market in _markets)
                    market.StartDay(Hour / 24);
                break;
            case AuctionHour:
                foreach (var market in _markets)
                    market.StartSession();
                break;
            case ContinuousHour:
                foreach (var market in _markets)
                    Uncross(market);
                break;
            case CloseHour:
                foreach (var market in _markets)
                {
                    while (market.Bids.Min is { } bid) Cancel(bid);
                    while (market.Asks.Min is { } ask) Cancel(ask);
                    market.EndSession();
                }
                break;
        }

        // Seeding each hour independently makes snapshot continuation independent of RNG state.
        var random = new Random(unchecked(1001 + (int)(Hour ^ (Hour >> 32))));
        if (_livingRules is not null) AdvanceLiving(random);
        else foreach (var bot in _bots) Act(bot, random);
        foreach (var market in _markets)
            market.Record(Hour);
    }

    private Market GetMarket(string category) => _markets.FirstOrDefault(market => market.Category == category)
        ?? throw new TradingException("invalid_input", "Unknown commodity category.");

    private Account GetPlayer(Guid id) => _players.TryGetValue(id, out var player)
        ? player
        : throw new TradingException("player_not_found", "Unknown trading player.");

    private void Act(Account bot, Random random)
    {
        // Each bot refreshes at most one working order per hour, after any session transition.
        if (bot.Orders.Count != 0) Cancel(bot.Orders.Values.First());
        var action = random.Next(3);
        if (action == 2) return;

        var buy = action == 0;
        var market = _markets[random.Next(_markets.Length)];
        var offset = market.Price / 100;
        var price = (long)Int128.Clamp((Int128)market.Price + random.NextInt64(-offset, offset + 1),
            market.LowerLimit, market.UpperLimit);
        var quantity = random.Next(1, 21);
        if (!buy) quantity = Math.Min(quantity, bot.Holdings.GetValueOrDefault(market.Category).Quantity);
        if (quantity > 0 && Rejection(bot, market, buy, quantity, price) is null)
            Submit(bot, market, buy, quantity, price);
    }

    private static Int128 RoundFen(decimal value) => (Int128)decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private static decimal ProportionalCost(decimal cost, int remaining, int held)
    {
        // Split off the whole per-unit cost before multiplying: cost * remaining can overflow decimal.
        var remainder = cost % held;
        return ((cost - remainder) / held) * remaining + (remainder * remaining) / held;
    }

    private sealed class Account
    {
        public Guid? PlayerId { get; init; }
        public int? BotIndex { get; init; }
        public long Cash { get; set; }
        public long ReservedCash { get; set; }
        public long ReservedProceeds { get; set; }
        public long AvailableCash => Cash - ReservedCash;
        public Dictionary<string, int> ReservedBuys { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, int> ReservedSells { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (int Quantity, decimal? CostBasis)> Holdings { get; } = new(StringComparer.Ordinal);
        public Dictionary<long, BookOrder> Orders { get; } = new();
        public List<TradingFill>? Trades { get; init; }

        public Account(long cash) => Cash = cash;

        public Account(TradingPortfolio portfolio)
        {
            Cash = portfolio.Cash;
            foreach (var holding in portfolio.Holdings)
                Holdings.Add(holding.Category, (holding.Quantity, holding.CostBasis));
        }

        public LivingAccount? Living { get; set; }

        public TradingPortfolio Capture() => new(Cash, (Living is null
            ? Products.Select(product => product.Category).Where(Holdings.ContainsKey)
            : Holdings.Keys.Order(StringComparer.Ordinal))
            .Select(item => new TradingHolding(item, Holdings[item].Quantity, Holdings[item].CostBasis)).ToArray());
    }
}
