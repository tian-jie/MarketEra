using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Sim;

public static class CityRationReport
{
    public static void Write(TextWriter output)
    {
        const string item = "ration";
        const int hoursPerDay = 24;
        var world = TradingWorld.CreateCityWorld();
        var previousClose = world.Quotes().Single(quote => quote.Category == item).Price;
        var previousConsumed = 0L;
        var previousStock = 0;
        output.WriteLine("day,game_hour,previous_close_fen,open_fen,high_fen,low_fen,close_fen,volume,city_stock,city_bought,city_consumed,city_unmet,city_cash_fen");

        for (var day = 1; day <= 140; day++)
        {
            for (var hour = 0; hour < hoursPerDay; hour++)
                world.AdvanceHour();

            var snapshot = world.Capture();
            var city = snapshot.Living?.City ?? throw new InvalidOperationException("The city is missing from the world.");
            var buyer = snapshot.Players.Single().Portfolio;
            var market = snapshot.Markets.Single(market => market.Category == item);
            // At midnight the chart has rolled over; the completed market day is the previous one.
            var candle = market.Candles?.SingleOrDefault(candle => candle.Day == day - 1);
            var stock = buyer.Holdings.SingleOrDefault(holding => holding.Category == item)?.Quantity ?? 0;
            var consumed = city.RationsConsumed - previousConsumed;
            var bought = stock - previousStock + consumed;
            var close = market.MidFen;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{day},{snapshot.Hour},{previousClose},{candle?.Open},{candle?.High},{candle?.Low},{close},{candle?.Volume ?? 0},{stock},{bought},{consumed},{city.RationsNeeded},{buyer.Cash}"));
            previousClose = close;
            previousConsumed = city.RationsConsumed;
            previousStock = stock;
        }
    }
}
