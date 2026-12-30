using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

internal static class TradingMarketRows
{
    internal static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MarketRow>(e =>
        {
            e.ToTable("trading_markets");
            e.HasKey(x => x.Category);
            e.HasIndex(x => new { x.WorldId, x.Position });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PriceHistoryRow>(e =>
        {
            e.ToTable("trading_price_history");
            e.HasKey(x => new { x.Category, x.Hour });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<IntradayPointRow>(e =>
        {
            e.ToTable("trading_intraday_points");
            e.HasKey(x => new { x.Category, x.Day, x.Hour });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DailyCandleRow>(e =>
        {
            e.ToTable("trading_daily_candles");
            e.HasKey(x => new { x.Category, x.Day });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
    }

    internal static void Apply(WorldDbContext db, TradingMarketSnapshot[] next, TradingMarketSnapshot[] previous,
        long worldHour, long previousHour)
    {
        db.Sync(next.Select((market, position) => ToMarketRow(market, position)).ToArray(),
            previous.Select((market, position) => ToMarketRow(market, position)).ToArray(), row => row.Category);
        var nextDay = worldHour / 24;
        var prevDay = previousHour / 24;
        if (!SameSeries(next, previous, market => market.History))
            db.Sync(next.SelectMany(ToHistoryRows).ToArray(), previous.SelectMany(ToHistoryRows).ToArray(),
                row => (row.Category, row.Hour));
        if (!SameSeries(next, previous, market => market.Intraday))
            db.Sync(next.SelectMany(market => ToIntradayRows(market, nextDay)).ToArray(),
                previous.SelectMany(market => ToIntradayRows(market, prevDay)).ToArray(),
                row => (row.Category, row.Day, row.Hour));
        if (!SameSeries(next, previous, market => market.Candles))
            db.Sync(next.SelectMany(ToCandleRows).ToArray(), previous.SelectMany(ToCandleRows).ToArray(),
                row => (row.Category, row.Day));
    }

    private static bool SameSeries<T>(TradingMarketSnapshot[] next, TradingMarketSnapshot[] previous,
        Func<TradingMarketSnapshot, T[]?> series) where T : IEquatable<T>
    {
        if (next.Length != previous.Length) return false;
        for (var i = 0; i < next.Length; i++)
        {
            if (!string.Equals(next[i].Category, previous[i].Category, StringComparison.Ordinal)) return false;
            var left = series(next[i]);
            var right = series(previous[i]);
            if (left is null || right is null)
            {
                if (left is not null || right is not null) return false;
                continue;
            }

            if (!left.AsSpan().SequenceEqual(right)) return false;
        }

        return true;
    }

    internal static async Task<TradingMarketSnapshot[]> ReadAsync(WorldDbContext db)
    {
        var markets = await db.Set<MarketRow>().AsNoTracking().Where(row => row.WorldId == TradingWorldRow.SingletonId)
            .OrderBy(row => row.Position).ToArrayAsync();
        var history = (await db.Set<PriceHistoryRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Hour).ToArrayAsync())
            .ToLookup(row => row.Category, row => new TradingHistoryPoint(row.Hour, row.Price));
        var intraday = (await db.Set<IntradayPointRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Day).ThenBy(row => row.Hour).ToArrayAsync())
            .ToLookup(row => row.Category, row => new TradingIntradayPoint(row.Hour, row.Price,
                ReadTurnover(row.TurnoverBuy, row.TurnoverSell, row.TurnoverAuction)));
        var candles = (await db.Set<DailyCandleRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Day).ToArrayAsync())
            .ToLookup(row => row.Category, row => new TradingCandle(row.Day, row.Open, row.High, row.Low, row.Close,
                ReadTurnover(row.TurnoverBuy, row.TurnoverSell, row.TurnoverAuction), row.PreviousClose, row.Volume));

        return markets.Select(row => new TradingMarketSnapshot(row.Category, row.MidFen, row.MidFractionNanofen,
            row.Bought, row.Sold, history[row.Category].ToArray(), row.PreviousClose, row.Open, row.Close,
            row.DayPreviousClose, row.HasIntraday ? intraday[row.Category].ToArray() : null,
            row.HasCandles ? candles[row.Category].ToArray() : null,
            ReadTurnover(row.TurnoverBuy, row.TurnoverSell, row.TurnoverAuction))).ToArray();
    }

    private static MarketRow ToMarketRow(TradingMarketSnapshot market, int position) => new(
        market.Category, position, market.MidFen, market.MidFractionNanofen, market.Bought, market.Sold,
        market.PreviousClose, market.Open, market.Close, market.DayPreviousClose, market.Intraday is not null,
        market.Candles is not null, market.Turnover?.Buy, market.Turnover?.Sell, market.Turnover?.Auction);

    private static IEnumerable<PriceHistoryRow> ToHistoryRows(TradingMarketSnapshot market)
    {
        var history = market.History ?? [];
        if (history.Length == 0) yield break;
        var position = 0;
        var hour = history[0].Hour;
        var price = history[0].Price;
        for (var i = 1; i < history.Length; i++)
        {
            if (history[i].Hour == hour)
                price = history[i].Price;
            else
            {
                yield return new PriceHistoryRow(market.Category, hour, position++, price);
                hour = history[i].Hour;
                price = history[i].Price;
            }
        }

        yield return new PriceHistoryRow(market.Category, hour, position, price);
    }

    private static IEnumerable<IntradayPointRow> ToIntradayRows(TradingMarketSnapshot market, long day)
    {
        var points = market.Intraday ?? [];
        if (points.Length == 0) yield break;
        var position = 0;
        var index = 0;
        while (index < points.Length)
        {
            var hour = points[index].Hour;
            var price = points[index].Price;
            var turnover = points[index].Turnover;
            index++;
            while (index < points.Length && points[index].Hour == hour)
            {
                price = points[index].Price;
                turnover = MergeTurnover(turnover, points[index].Turnover);
                index++;
            }

            yield return new IntradayPointRow(market.Category, day, hour, position++, price,
                turnover?.Buy, turnover?.Sell, turnover?.Auction);
        }
    }

    private static TradingTurnover? MergeTurnover(TradingTurnover? left, TradingTurnover? right)
    {
        if (left is null) return right;
        if (right is null) return left;
        var a = left.Value;
        var b = right.Value;
        return new TradingTurnover(a.Buy + b.Buy, a.Sell + b.Sell, a.Auction + b.Auction);
    }

    private static IEnumerable<DailyCandleRow> ToCandleRows(TradingMarketSnapshot market) =>
        (market.Candles ?? []).Select((candle, position) =>
            new DailyCandleRow(market.Category, candle.Day, position, candle.Open, candle.High, candle.Low,
                candle.Close, candle.PreviousClose, candle.Turnover?.Buy, candle.Turnover?.Sell, candle.Turnover?.Auction,
                candle.Volume));

    private static TradingTurnover? ReadTurnover(Int128? buy, Int128? sell, Int128? auction) =>
        (buy, sell, auction) switch
        {
            (null, null, null) => null,
            ({ } b, { } s, { } a) => new TradingTurnover(b, s, a),
            _ => throw new InvalidDataException("Trading turnover must have either all or no components.")
        };

    private sealed record PriceHistoryRow(string Category, long Hour, int? Position, long Price);

    private sealed record IntradayPointRow(string Category, long Day, int Hour, int? Position, long Price,
        Int128? TurnoverBuy, Int128? TurnoverSell, Int128? TurnoverAuction);

    private sealed record DailyCandleRow(string Category, long Day, int? Position, long Open, long High, long Low,
        long Close, long? PreviousClose, Int128? TurnoverBuy, Int128? TurnoverSell, Int128? TurnoverAuction, long? Volume);
}

internal sealed record MarketRow(string Category, int Position, long MidFen, int MidFractionNanofen, long Bought,
    long Sold, long? PreviousClose, long? Open, long? Close, long? DayPreviousClose, bool HasIntraday, bool HasCandles,
    Int128? TurnoverBuy, Int128? TurnoverSell, Int128? TurnoverAuction)
{
    public int WorldId { get; init; } = TradingWorldRow.SingletonId;
}