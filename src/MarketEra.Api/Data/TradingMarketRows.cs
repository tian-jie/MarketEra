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
            e.HasKey(x => new { x.Category, x.Hour, x.Occurrence });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<IntradayPointRow>(e =>
        {
            e.ToTable("trading_intraday_points");
            e.HasKey(x => new { x.Category, x.Hour, x.Occurrence });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DailyCandleRow>(e =>
        {
            e.ToTable("trading_daily_candles");
            e.HasKey(x => new { x.Category, x.Day, x.Occurrence });
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Cascade);
        });
    }

    internal static void Apply(WorldDbContext db, TradingMarketSnapshot[] next, TradingMarketSnapshot[] previous)
    {
        db.Sync(next.Select(ToMarketRow).ToArray(), previous.Select(ToMarketRow).ToArray(), row => row.Category);
        db.Sync(next.SelectMany(ToHistoryRows).ToArray(), previous.SelectMany(ToHistoryRows).ToArray(),
            row => (row.Category, row.Hour, row.Occurrence));
        db.Sync(next.SelectMany(ToIntradayRows).ToArray(), previous.SelectMany(ToIntradayRows).ToArray(),
            row => (row.Category, row.Hour, row.Occurrence));
        db.Sync(next.SelectMany(ToCandleRows).ToArray(), previous.SelectMany(ToCandleRows).ToArray(),
            row => (row.Category, row.Day, row.Occurrence));
    }

    internal static async Task<TradingMarketSnapshot[]> ReadAsync(WorldDbContext db)
    {
        var markets = await db.Set<MarketRow>().AsNoTracking().Where(row => row.WorldId == TradingWorldRow.SingletonId)
            .OrderBy(row => row.Position).ToArrayAsync();
        var history = (await db.Set<PriceHistoryRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Hour).ThenBy(row => row.Occurrence).ToArrayAsync())
            .ToLookup(row => row.Category, row => new TradingHistoryPoint(row.Hour, row.Price));
        var intraday = (await db.Set<IntradayPointRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Hour).ThenBy(row => row.Occurrence).ToArrayAsync())
            .ToLookup(row => row.Category, row => new TradingIntradayPoint(row.Hour, row.Price,
                ReadTurnover(row.TurnoverBuy, row.TurnoverSell, row.TurnoverAuction)));
        var candles = (await db.Set<DailyCandleRow>().AsNoTracking().OrderBy(row => row.Position)
            .ThenBy(row => row.Day).ThenBy(row => row.Occurrence).ToArrayAsync())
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

    private static IEnumerable<PriceHistoryRow> ToHistoryRows(TradingMarketSnapshot market) =>
        WithOrder(market.History, point => point.Hour).Select(item =>
            new PriceHistoryRow(market.Category, item.Value.Hour, item.Occurrence, item.Position, item.Value.Price));

    private static IEnumerable<IntradayPointRow> ToIntradayRows(TradingMarketSnapshot market) =>
        WithOrder(market.Intraday ?? [], point => point.Hour).Select(item =>
            new IntradayPointRow(market.Category, item.Value.Hour, item.Occurrence, item.Position, item.Value.Price,
                item.Value.Turnover?.Buy, item.Value.Turnover?.Sell, item.Value.Turnover?.Auction));

    private static IEnumerable<DailyCandleRow> ToCandleRows(TradingMarketSnapshot market) =>
        WithOrder(market.Candles ?? [], candle => candle.Day).Select(item =>
            new DailyCandleRow(market.Category, item.Value.Day, item.Occurrence, item.Position, item.Value.Open,
                item.Value.High, item.Value.Low, item.Value.Close, item.Value.PreviousClose,
                item.Value.Turnover?.Buy, item.Value.Turnover?.Sell, item.Value.Turnover?.Auction,
                item.Value.Volume));

    private static IEnumerable<(T Value, int Occurrence, int? Position)> WithOrder<T>(T[] values, Func<T, long> time)
    {
        // A rolling chronological window keeps its existing keys and needs no position updates.
        // Restore also accepts legacy arrays as-is, including repeated or out-of-order timestamps.
        var ordered = true;
        for (var i = 1; i < values.Length; i++)
            if (time(values[i - 1]) > time(values[i]))
            {
                ordered = false;
                break;
            }

        var occurrences = new Dictionary<long, int>();
        for (var i = 0; i < values.Length; i++)
        {
            var timestamp = time(values[i]);
            var occurrence = occurrences.GetValueOrDefault(timestamp);
            occurrences[timestamp] = occurrence + 1;
            yield return (values[i], occurrence, ordered ? null : i);
        }
    }

    private static TradingTurnover? ReadTurnover(Int128? buy, Int128? sell, Int128? auction) =>
        (buy, sell, auction) switch
        {
            (null, null, null) => null,
            ({ } b, { } s, { } a) => new TradingTurnover(b, s, a),
            _ => throw new InvalidDataException("Trading turnover must have either all or no components.")
        };

    private sealed record PriceHistoryRow(string Category, long Hour, int Occurrence, int? Position, long Price);

    private sealed record IntradayPointRow(string Category, int Hour, int Occurrence, int? Position, long Price,
        Int128? TurnoverBuy, Int128? TurnoverSell, Int128? TurnoverAuction);

    private sealed record DailyCandleRow(string Category, long Day, int Occurrence, int? Position, long Open,
        long High, long Low, long Close, long? PreviousClose, Int128? TurnoverBuy, Int128? TurnoverSell,
        Int128? TurnoverAuction, long? Volume);
}

internal sealed record MarketRow(string Category, int Position, long MidFen, int MidFractionNanofen, long Bought,
    long Sold, long? PreviousClose, long? Open, long? Close, long? DayPreviousClose, bool HasIntraday, bool HasCandles,
    Int128? TurnoverBuy, Int128? TurnoverSell, Int128? TurnoverAuction)
{
    public int WorldId { get; init; } = TradingWorldRow.SingletonId;
}
