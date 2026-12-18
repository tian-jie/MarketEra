using System.Text.Json.Serialization;

namespace MarketEra.Economy.Trading;

public sealed record TradingQuote(string Category, long Price, long? Bid, long? Ask,
    long PreviousClose, long LowerLimit, long UpperLimit, long? Open, long? Close,
    TradingDepthLevel[] Bids, TradingDepthLevel[] Asks);
public sealed record TradingDepthLevel(long Price, long Quantity);
public sealed record TradingHistoryPoint(long Hour, long Price);
public sealed record TradingChart(string Category, long Day, long PreviousClose,
    TradingIntradayPoint[] Intraday, TradingCandle[] Candles, TradingTurnover? Turnover = null);
public sealed record TradingIntradayPoint(int Hour, long Price, TradingTurnover? Turnover = null);
public sealed record TradingCandle(long Day, long Open, long High, long Low, long Close,
    TradingTurnover? Turnover = null, long? PreviousClose = null, long? Volume = null);
public readonly record struct TradingTurnover(Int128 Buy, Int128 Sell, Int128 Auction);
public sealed record TradingHolding(string Category, int Quantity, decimal? CostBasis = null);
public sealed record TradingPortfolio(long Cash, TradingHolding[] Holdings);
public sealed record TradingOrder(long Id, string Category, string Side, int Quantity, long LimitPrice,
    int Remaining, string Status, long Hour);
public sealed record TradingPortfolioDetail(long Cash, TradingPosition[] Holdings, long AvailableCash);
public sealed record TradingPosition(string Category, int Quantity, Int128? TotalCost, decimal? AverageCost,
    long Bid, Int128 MarketValue, Int128? UnrealizedPnl, decimal? UnrealizedPnlPercent,
    int AvailableQuantity, bool ValuationUsesLastPrice);
public sealed record TradingFill(long Hour, string Category, string Side, int Quantity, long Price,
    long Total, long Cash, Int128? RealizedPnl, long? Fee = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LivingBatchInput[]? Batches = null);
public sealed record TradingFillPage(TradingFill[] Trades, int? NextOffset);

public sealed record TradingSnapshot(
    long Hour, TradingMarketSnapshot[] Markets, TradingPlayerSnapshot[] Players, TradingPortfolio[] Bots,
    TradingOrderSnapshot[]? Orders = null, long LastOrderId = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LivingSnapshot? Living = null);

// Legacy mid and volume fields remain readable; new snapshots store the last price in MidFen.
public sealed record TradingMarketSnapshot(
    string Category, long MidFen, int MidFractionNanofen, long Bought, long Sold, TradingHistoryPoint[] History,
    long? PreviousClose = null, long? Open = null, long? Close = null,
    long? DayPreviousClose = null, TradingIntradayPoint[]? Intraday = null, TradingCandle[]? Candles = null,
    TradingTurnover? Turnover = null);

public sealed record TradingPlayerSnapshot(Guid Id, TradingPortfolio Portfolio, TradingFill[]? Trades = null);
public sealed record TradingOrderSnapshot(TradingOrder Order, Guid? PlayerId, int? BotIndex, long FilledNotional);
