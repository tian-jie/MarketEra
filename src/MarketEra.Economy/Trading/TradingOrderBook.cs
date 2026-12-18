namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private static bool Crosses(bool buy, long price, long otherPrice) => buy ? price >= otherPrice : price <= otherPrice;

    private (string Code, string Message)? Rejection(Account account, Market market, bool buy, int quantity, long price)
    {
        var category = market.Category;
        if (_livingItems[category].Kind == LivingItemKind.Housing)
            return ("housing_instance_required", "Housing is traded by individual property listing.");
        var held = account.Holdings.GetValueOrDefault(category).Quantity;
        if (buy)
        {
            var notional = (Int128)price * quantity;
            var cost = notional + Commission(notional);
            if (IsCityBuyer(account) && cost > long.MaxValue)
                return ("limit_exceeded", "The order exceeds the settlement amount limit.");
            if (!IsCityBuyer(account) && cost > account.AvailableCash)
                return ("insufficient_cash", "Not enough available cash for the order and commission.");
            if ((long)held + account.ReservedBuys.GetValueOrDefault(category) + PendingOutput(account, category) + quantity > int.MaxValue)
                return ("limit_exceeded", "The order exceeds the holding limit.");
        }
        else
        {
            if (quantity > held - account.ReservedSells.GetValueOrDefault(category))
                return ("insufficient_inventory", "Not enough available inventory for the order.");
            if (FirstSellFeeShortfall(price, 0) > account.AvailableCash)
                return ("insufficient_cash", "Not enough available cash to cover commission if proceeds fall short.");
            if ((Int128)market.UpperLimit * quantity + account.ReservedProceeds + account.Cash > long.MaxValue)
                return ("limit_exceeded", "The order could exceed the cash balance limit.");
        }

        // With no crossed limits from one owner, auction demand and supply can be paired in strict priority.
        if (Phase != "continuous" && account.Orders.Values.Any(order =>
                order.Market == market && order.Buy != buy && Crosses(buy, price, order.LimitPrice)))
            return ("self_trade", "This order crosses another order of yours before the market opens.");
        return null;
    }

    private BookOrder Submit(Account owner, Market market, bool buy, int quantity, long price)
    {
        var order = new BookOrder(checked(++_lastOrderId), market, owner, buy, quantity, price, Hour);
        Reserve(order);
        owner.Orders.Add(order.Id, order);
        if (Phase == "continuous")
        {
            var otherBook = market.Book(!buy);
            while (order.Remaining != 0 && otherBook.Min is { } resting && Crosses(buy, price, resting.LimitPrice))
            {
                if (resting.Owner == owner)
                {
                    Cancel(order);
                    return order;
                }
                Fill(buy ? order : resting, buy ? resting : order, resting.LimitPrice,
                    buy ? FillKind.AggressiveBuy : FillKind.AggressiveSell);
            }
        }
        if (order.Remaining != 0) market.Book(buy).Add(order);
        return order;
    }

    private TradingOrder View(BookOrder order) => new(order.Id, order.Market.Category, order.Buy ? "buy" : "sell",
        order.Quantity, order.LimitPrice, order.Remaining, order.Cancelled ? "cancelled" : order.Remaining == 0 ? "filled"
        : order.Remaining < order.Quantity ? "partial" : Phase == "closed" ? "queued" : "open", order.Hour);

    private static void Remove(BookOrder order)
    {
        order.Market.Book(order.Buy).Remove(order);
        order.Owner.Orders.Remove(order.Id);
    }

    private static void Cancel(BookOrder order)
    {
        Reserve(order, release: true);
        Remove(order);
        order.Cancelled = true;
    }

    private enum FillKind { AggressiveBuy, AggressiveSell, Auction }

    private void Fill(BookOrder bid, BookOrder ask, long price, FillKind kind)
    {
        var quantity = Math.Min(bid.Remaining, ask.Remaining);
        var total = checked(price * quantity);
        var batches = TakeBatches(ask.Owner, ask.Market.Category, quantity);
        foreach (var batch in batches) AddBatch(bid.Owner, batch);
        var origins = BatchInputs(batches);
        ApplyFill(bid, quantity, price, total, origins);
        ApplyFill(ask, quantity, price, total, origins);
        ConsumeCityPurchase(bid.Owner, bid.Market.Category, quantity);
        bid.Market.Print(Hour, price, total, kind, quantity);
    }

    private void ApplyFill(BookOrder order, int quantity, long price, long total, LivingBatchInput[]? origins)
    {
        var account = order.Owner;
        var category = order.Market.Category;
        var (held, basis) = account.Holdings.GetValueOrDefault(category);
        Reserve(order, release: true);
        var fee = (long)(Commission((Int128)order.FilledNotional + total) - ChargedCommission(order.FilledNotional));
        order.FilledNotional = checked(order.FilledNotional + total);
        order.Remaining -= quantity;
        var remaining = order.Buy ? held + quantity : held - quantity;
        decimal? remainingCost = null;
        Int128? realizedPnl = null;
        if (order.Buy)
        {
            var debit = checked(total + fee);
            // The city uses any legacy cash first; the system funds only the shortfall on an actual fill.
            account.Cash -= IsCityBuyer(account) ? Math.Min(account.Cash, debit) : debit;
            if (account.Trades is not null) remainingCost = held == 0 ? debit : basis + debit;
        }
        else
        {
            var proceeds = total - fee;
            account.Cash += proceeds;
            if (account.Trades is not null && basis is { } knownCost)
            {
                remainingCost = ProportionalCost(knownCost, remaining, held);
                // Use the change in rounded book cost so realized P&L accounts for every fen at close.
                realizedPnl = proceeds - (RoundFen(knownCost) - RoundFen(remainingCost.Value));
            }
        }
        if (remaining == 0) account.Holdings.Remove(category);
        else account.Holdings[category] = (remaining, remainingCost);
        account.Trades?.Add(new(Hour, category, order.Buy ? "buy" : "sell", quantity, price, total, account.Cash, realizedPnl, fee, origins));
        if (order.Remaining == 0) Remove(order);
        else Reserve(order);
    }

    // 0.0005 is exactly 1/2000. All inputs are nonnegative, so adding half the divisor rounds ties up.
    private static Int128 Commission(Int128 notional) => Int128.Max(50, (notional + 1_000) / 2_000);
    private static Int128 ChargedCommission(long notional) => notional == 0 ? 0 : Commission(notional);
    private static long FirstSellFeeShortfall(long limit, long filledNotional) =>
        filledNotional == 0 ? Math.Max(0L, 50 - limit) : 0;

    private static void Reserve(BookOrder order, bool release = false)
    {
        var account = order.Owner;
        var category = order.Market.Category;
        var sign = release ? -1 : 1;
        if (order.Buy)
        {
            if (!IsCityBuyer(account))
            {
                var maximum = (Int128)order.LimitPrice * order.Remaining;
                var cash = maximum + Commission(order.FilledNotional + maximum) - ChargedCommission(order.FilledNotional);
                account.ReservedCash += sign * (long)cash;
            }
            account.ReservedBuys[category] = account.ReservedBuys.GetValueOrDefault(category) + sign * order.Remaining;
        }
        else
        {
            // At very low prices the first fill can cost more in commission than it yields in proceeds.
            account.ReservedCash += sign * FirstSellFeeShortfall(order.LimitPrice, order.FilledNotional);
            account.ReservedProceeds += sign * (order.Market.UpperLimit * order.Remaining);
            account.ReservedSells[category] = account.ReservedSells.GetValueOrDefault(category) + sign * order.Remaining;
        }
    }

    private void Uncross(Market market)
    {
        if (market.Bids.Min is not { } bid || market.Asks.Min is not { } ask || bid.LimitPrice < ask.LimitPrice)
            return;

        // Demand/supply are constant over ranges of integer prices. Test the tick nearest
        // the previous close in each range, not just the submitted prices or every tick.
        var events = new SortedDictionary<long, (long Demand, long Supply)> { [market.LowerLimit] = (0, 0) };
        long demand = 0, supply = 0;
        foreach (var buy in market.Bids)
        {
            demand += buy.Remaining;
            if (buy.LimitPrice == market.UpperLimit) continue;
            var start = buy.LimitPrice + 1;
            var (deltaDemand, deltaSupply) = events.GetValueOrDefault(start);
            events[start] = (deltaDemand - buy.Remaining, deltaSupply);
        }
        foreach (var sell in market.Asks)
        {
            var (deltaDemand, deltaSupply) = events.GetValueOrDefault(sell.LimitPrice);
            events[sell.LimitPrice] = (deltaDemand, deltaSupply + sell.Remaining);
        }

        var bestPrice = market.PreviousClose;
        var best = (Volume: 0L, Imbalance: long.MaxValue, Distance: long.MaxValue, Price: long.MaxValue);
        void Score(long from, long to)
        {
            var volume = Math.Min(demand, supply);
            if (volume == 0) return;
            var price = Math.Clamp(market.PreviousClose, from, to);
            var score = (-volume, Math.Abs(demand - supply), Math.Abs(price - market.PreviousClose), price);
            if (score.CompareTo(best) >= 0) return;
            best = score;
            bestPrice = price;
        }

        var lower = market.LowerLimit;
        foreach (var (start, (deltaDemand, deltaSupply)) in events)
        {
            if (start > lower) Score(lower, start - 1);
            demand += deltaDemand;
            supply += deltaSupply;
            lower = start;
        }
        Score(lower, market.UpperLimit);

        while (market.Bids.Min is { } eligibleBuy && eligibleBuy.LimitPrice >= bestPrice &&
               market.Asks.Min is { } eligibleSell && eligibleSell.LimitPrice <= bestPrice)
            Fill(eligibleBuy, eligibleSell, bestPrice, FillKind.Auction);
    }

    private sealed class BookOrder(long id, Market market, Account owner, bool buy, int quantity, long limitPrice, long hour)
    {
        public long Id { get; } = id;
        public Market Market { get; } = market;
        public Account Owner { get; } = owner;
        public bool Buy { get; } = buy;
        public int Quantity { get; } = quantity;
        public long LimitPrice { get; } = limitPrice;
        public long Hour { get; } = hour;
        public int Remaining { get; set; } = quantity;
        public long FilledNotional { get; set; }
        public bool Cancelled { get; set; }
    }

    private sealed class Market
    {
        private const int HistoryLimit = 720;
        private const int CandleDays = 30;
        private static readonly IComparer<BookOrder> BidPriority = Priority(true);
        private static readonly IComparer<BookOrder> AskPriority = Priority(false);

        public string Category { get; }
        public SortedSet<BookOrder> Bids { get; } = new(BidPriority);
        public SortedSet<BookOrder> Asks { get; } = new(AskPriority);
        public Queue<TradingHistoryPoint> History { get; }
        public long Price { get; private set; }
        public long PreviousClose { get; private set; }
        public long LowerLimit { get; private set; }
        public long UpperLimit { get; private set; }
        private long? Open { get; set; }
        private long? Close { get; set; }
        private long? _dayPreviousClose;
        private TradingTurnover? _turnover;
        private readonly long? _unknownIntradayHour;
        private readonly List<TradingIntradayPoint> _intraday;
        private readonly List<TradingCandle> _candles;

        public Market(TradingMarketSnapshot snapshot, long hour)
        {
            Category = snapshot.Category;
            History = new(snapshot.History.TakeLast(HistoryLimit));
            Price = PositivePrice(snapshot.MidFen + snapshot.MidFractionNanofen / 1_000_000_000m);
            PreviousClose = snapshot.PreviousClose ?? Price;
            Open = snapshot.Open;
            Close = snapshot.Close;
            // Legacy saves already roll the quote anchor at 22:00. The 06:00 sample predates all fills.
            var hourOfDay = hour % 24;
            var day = hour / 24;
            _dayPreviousClose = snapshot.DayPreviousClose ?? (hourOfDay >= CloseHour ? OpeningReference(day) : PreviousClose);
            _intraday = new(snapshot.Intraday ?? []);
            _candles = (snapshot.Candles ?? []).Select(candle => candle.PreviousClose is not null ? candle : candle with
            {
                PreviousClose = candle.Day == day ? _dayPreviousClose : OpeningReference(candle.Day)
            }).ToList();
            _turnover = snapshot.Turnover;
            // Before the auction uncrosses, Open can still refer to yesterday's session.
            var hasPriorFills = (hourOfDay >= ContinuousHour && Open is not null) ||
                _candles.Exists(candle => candle.Day == hour / 24);
            if (_turnover is null && !hasPriorFills) _turnover = default(TradingTurnover);
            // Older saves can lack even a price point for the hour in which they were saved.
            if (hasPriorFills) _unknownIntradayHour = hour;
            UpdateBand();
        }

        private static IComparer<BookOrder> Priority(bool buy) => Comparer<BookOrder>.Create((left, right) =>
        {
            var price = buy ? right.LimitPrice.CompareTo(left.LimitPrice) : left.LimitPrice.CompareTo(right.LimitPrice);
            return price == 0 ? left.Id.CompareTo(right.Id) : price;
        });

        public SortedSet<BookOrder> Book(bool buy) => buy ? Bids : Asks;

        public TradingQuote Quote() => new(Category, Price, Bids.Min?.LimitPrice, Asks.Min?.LimitPrice,
            PreviousClose, LowerLimit, UpperLimit, Open, Close, Depth(Bids), Depth(Asks));

        private static TradingDepthLevel[] Depth(SortedSet<BookOrder> book)
        {
            const int limit = 5;
            var levels = new List<TradingDepthLevel>(limit);
            foreach (var order in book)
            {
                if (levels.Count > 0 && levels[^1].Price == order.LimitPrice)
                {
                    var level = levels[^1];
                    levels[^1] = level with { Quantity = level.Quantity + order.Remaining };
                }
                else
                {
                    if (levels.Count == limit) break;
                    levels.Add(new(order.LimitPrice, order.Remaining));
                }
            }
            return levels.ToArray();
        }

        public TradingMarketSnapshot Capture() => new(Category, Price, 0, 0, 0, History.ToArray(), PreviousClose, Open, Close,
            _dayPreviousClose, _intraday.ToArray(), _candles.ToArray(), _turnover);

        public TradingChart Chart(long day) => new(Category, day, _dayPreviousClose ?? PreviousClose,
            _intraday.ToArray(), _candles.ToArray(), _turnover);

        private long? OpeningReference(long day) =>
            History.FirstOrDefault(point => point.Hour / 24 == day && point.Hour % 24 == AuctionHour)?.Price;

        public void StartDay(long day)
        {
            _dayPreviousClose = PreviousClose;
            _intraday.Clear();
            _turnover = default(TradingTurnover);
            _candles.RemoveAll(candle => candle.Day <= day - CandleDays);
        }

        public void StartSession() => (Open, Close) = (null, null);

        public void EndSession()
        {
            Close = Price;
            PreviousClose = Price;
            UpdateBand();
        }

        public void Print(long hour, long price, long total, FillKind kind, int quantity)
        {
            if (_turnover is { } turnover)
                _turnover = AddTurnover(turnover, total, kind);

            var day = hour / 24;
            if (_candles.Count > 0 && _candles[^1].Day == day)
            {
                var candle = _candles[^1];
                _candles[^1] = candle with
                {
                    High = Math.Max(candle.High, price), Low = Math.Min(candle.Low, price), Close = price,
                    Turnover = _turnover, Volume = candle.Volume + quantity
                };
            }
            else if (Open is null)
            {
                // A legacy day with fills already recorded in the quote cannot yield a complete candle.
                _candles.Add(new(day, price, price, price, price, _turnover, _dayPreviousClose, quantity));
            }

            Open ??= price;
            Price = price;
            RecordIntraday(hour, total, kind);
        }

        private static TradingTurnover AddTurnover(TradingTurnover turnover, long total, FillKind kind) => kind switch
        {
            FillKind.AggressiveBuy => turnover with { Buy = turnover.Buy + total },
            FillKind.AggressiveSell => turnover with { Sell = turnover.Sell + total },
            _ => turnover with { Auction = turnover.Auction + total },
        };

        private static long PositivePrice(decimal value) =>
            (long)decimal.Clamp(decimal.Round(value, 0, MidpointRounding.AwayFromZero), 1, long.MaxValue);

        private void UpdateBand()
        {
            LowerLimit = PositivePrice(PreviousClose * 0.90m);
            UpperLimit = PositivePrice(PreviousClose * 1.10m);
        }

        public void Record(long hour)
        {
            if (History.Count == HistoryLimit) History.Dequeue();
            History.Enqueue(new(hour, Price));
            if (hour % 24 is >= AuctionHour and <= CloseHour)
                RecordIntraday(hour);
        }

        private void RecordIntraday(long hour, long total = 0, FillKind? kind = null)
        {
            var hourOfDay = (int)(hour % 24);
            var sameHour = _intraday.Count > 0 && _intraday[^1].Hour == hourOfDay;
            TradingTurnover? turnover = sameHour ? _intraday[^1].Turnover
                : hour == _unknownIntradayHour ? null : default(TradingTurnover);
            if (turnover is { } known && kind is { } fillKind)
                turnover = AddTurnover(known, total, fillKind);

            var point = new TradingIntradayPoint(hourOfDay, Price, turnover);
            if (sameHour)
                _intraday[^1] = point;
            else
                _intraday.Add(point);
        }
    }
}
