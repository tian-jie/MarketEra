using System.Globalization;
using MarketEra.Api.Services;

namespace MarketEra.Api.Tests;

public class TradingClockTests
{
    private static readonly TimeZoneInfo Shanghai = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");

    [Theory]
    [InlineData("2026-01-02T07:59:59.9999999+08:00", "2026-01-02T08:00:00+08:00")]
    [InlineData("2026-01-02T08:00:00+08:00", "2026-01-02T08:01:00+08:00")]
    [InlineData("2026-01-02T08:01:00+08:00", "2026-01-02T08:02:00+08:00")]
    [InlineData("2026-01-02T13:42:17+08:00", "2026-01-02T13:43:00+08:00")]
    [InlineData("2026-01-02T21:59:59.9999999+08:00", "2026-01-02T22:00:00+08:00")]
    [InlineData("2026-01-02T22:00:00+08:00", "2026-01-02T22:25:00+08:00")]
    [InlineData("2026-01-02T22:24:59.9999999+08:00", "2026-01-02T22:25:00+08:00")]
    [InlineData("2026-01-02T22:25:00.0000001+08:00", "2026-01-02T22:50:00+08:00")]
    [InlineData("2026-01-02T23:40:00+08:00", "2026-01-03T00:05:00+08:00")]
    [InlineData("2026-01-02T16:00:00+00:00", "2026-01-03T00:05:00+08:00")]
    public void NextHourAt_ReturnsNextLocalSlot(string after, string expected)
    {
        AssertSlot(Shanghai, after, expected);
    }

    [Fact]
    public void NextHourAt_AdvancesExactlyTwentyFourTimesOvernight()
    {
        var start = Parse("2026-01-02T22:00:00+08:00");
        var end = Parse("2026-01-03T08:00:00+08:00");
        var slot = start;

        for (var hour = 1; hour <= 24; hour++)
        {
            slot = TradingClock.NextHourAt(slot, Shanghai);
            Assert.True(start.AddMinutes(25 * hour).EqualsExact(slot));
        }

        Assert.True(end.EqualsExact(slot));
        Assert.True(end.AddMinutes(1).EqualsExact(TradingClock.NextHourAt(end, Shanghai)));
    }

    [Theory]
    [InlineData("2026-03-08T01:45:00-05:00", "2026-03-08T03:00:00-04:00")]
    [InlineData("2026-11-01T01:45:00-04:00", "2026-11-01T01:20:00-05:00")]
    [InlineData("2026-11-01T01:20:00-05:00", "2026-11-01T01:45:00-05:00")]
    public void NextHourAt_OrdersSlotsByInstantAcrossDaylightSavingTransitions(string after, string expected)
    {
        AssertSlot(TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), after, expected);
    }

    private static void AssertSlot(TimeZoneInfo zone, string after, string expected)
    {
        var expectedSlot = Parse(expected);
        var actual = TradingClock.NextHourAt(Parse(after), zone);
        Assert.True(expectedSlot.EqualsExact(actual), $"Expected {expectedSlot:O}, got {actual:O}");
    }

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
}
