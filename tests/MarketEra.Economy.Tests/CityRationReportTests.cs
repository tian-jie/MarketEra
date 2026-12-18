using System.Globalization;
using MarketEra.Sim;

namespace MarketEra.Economy.Tests;

public sealed class CityRationReportTests
{
    [Fact]
    public void ReportsEveryCompletedDayWithTradePricesAndCityStock()
    {
        using var output = new StringWriter();
        CityRationReport.Write(output);

        using var csv = new StringReader(output.ToString());
        Assert.Equal("day,game_hour,previous_close_fen,open_fen,high_fen,low_fen,close_fen,volume,city_stock,city_bought,city_consumed,city_unmet,city_cash_fen",
            csv.ReadLine());
        var previousClose = 3_100L;
        var previousStock = 0L;
        var tradedDays = 0;
        for (var day = 1; day <= 140; day++)
        {
            var line = csv.ReadLine();
            Assert.NotNull(line);
            var cells = line.Split(',');
            Assert.Equal(13, cells.Length);
            long Value(int index) => long.Parse(cells[index], CultureInfo.InvariantCulture);

            Assert.Equal(day, Value(0));
            Assert.Equal(day * 24, Value(1));
            Assert.Equal(previousClose, Value(2));
            var close = Value(6);
            var volume = Value(7);
            var stock = Value(8);
            var bought = Value(9);
            var consumed = Value(10);
            Assert.True(stock >= 0);
            Assert.InRange(bought, 0, volume);
            Assert.Equal(previousStock + bought - consumed, stock);
            Assert.InRange(consumed, 0, 160);
            Assert.Equal(160 - consumed, Value(11));
            Assert.True(Value(12) >= 0);
            if (volume == 0)
            {
                Assert.All(cells[3..6], Assert.Empty);
                Assert.Equal(previousClose, close);
            }
            else
            {
                tradedDays++;
                Assert.InRange(Value(3), Value(5), Value(4));
                Assert.InRange(close, Value(5), Value(4));
            }
            previousClose = close;
            previousStock = stock;
        }
        Assert.Null(csv.ReadLine());
        Assert.True(tradedDays > 0);
    }
}
