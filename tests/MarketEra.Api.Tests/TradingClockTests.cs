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
    [InlineData("2026-01-02T22:00:00+08:00", "2026-01-02T22:01:00+08:00")]
    [InlineData("2026-01-02T22:24:59.9999999+08:00", "2026-01-02T22:25:00+08:00")]
    [InlineData("2026-01-02T22:25:00.0000001+08:00", "2026-01-02T22:26:00+08:00")]
    [InlineData("2026-01-02T23:59:30+08:00", "2026-01-03T00:00:00+08:00")]
    [InlineData("2026-01-02T16:00:00+00:00", "2026-01-03T00:01:00+08:00")]
    [InlineData("2026-01-03T05:59:59+08:00", "2026-01-03T06:00:00+08:00")]
    public void NextHourAt_ReturnsNextLocalSlot(string after, string expected)
    {
        AssertSlot(Shanghai, after, expected);
    }

    [Fact]
    public void NextHourAt_AdvancesEveryMinuteOvernight()
    {
        var start = Parse("2026-01-02T22:00:00+08:00");
        var end = Parse("2026-01-03T08:00:00+08:00");
        var slot = start;

        for (var hour = 1; hour <= 600; hour++)
        {
            slot = TradingClock.NextHourAt(slot, Shanghai);
            Assert.True(start.AddMinutes(hour).EqualsExact(slot));
        }

        Assert.True(end.EqualsExact(slot));
        Assert.True(end.AddMinutes(1).EqualsExact(TradingClock.NextHourAt(end, Shanghai)));
    }

    [Theory]
    [InlineData("2026-03-08T01:59:00-05:00", "2026-03-08T03:00:00-04:00")]
    [InlineData("2026-11-01T01:59:00-04:00", "2026-11-01T01:00:00-05:00")]
    [InlineData("2026-11-01T01:20:00-05:00", "2026-11-01T01:21:00-05:00")]
    public void NextHourAt_OrdersSlotsByInstantAcrossDaylightSavingTransitions(string after, string expected)
    {
        AssertSlot(TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), after, expected);
    }

    [Theory]
    [InlineData("2026-01-02T21:59:30+08:00", 1, "2026-01-02T22:00:00+08:00")]
    [InlineData("2026-01-02T21:59:30+08:00", 2, "2026-01-02T22:01:00+08:00")]
    [InlineData("2026-01-03T01:30:15+08:00", 2, "2026-01-03T01:32:00+08:00")]
    [InlineData("2026-01-03T07:59:30+08:00", 2, "2026-01-03T08:01:00+08:00")]
    public void EstimateCompletion_UsesActualScheduledSlots(string now, long hours, string expected)
    {
        Assert.Equal(Parse(expected), TradingClock.EstimateCompletion(Parse(now), Shanghai, hours));
    }

    [Fact]
    public void EstimateCompletion_RejectsUnboundedOrUnrepresentableProjections()
    {
        Assert.Null(TradingClock.EstimateCompletion(Parse("2026-01-02T08:00:00+08:00"), Shanghai, 0));
        Assert.Null(TradingClock.EstimateCompletion(Parse("2026-01-02T08:00:00+08:00"), Shanghai, 10_001));
        Assert.Null(TradingClock.EstimateCompletion(DateTimeOffset.MaxValue.AddHours(-1), Shanghai, 1));
    }

    [Fact]
    public void EstimateCompletion_UsesChronologicalSlotsThroughDaylightSaving()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        Assert.Equal(Parse("2026-03-08T03:01:00-04:00"),
            TradingClock.EstimateCompletion(Parse("2026-03-08T01:59:00-05:00"), zone, 2));
    }

    private static void AssertSlot(TimeZoneInfo zone, string after, string expected)
    {
        var expectedSlot = Parse(expected);
        var actual = TradingClock.NextHourAt(Parse(after), zone);
        Assert.True(expectedSlot.EqualsExact(actual), $"Expected {expectedSlot:O}, got {actual:O}");
    }

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
}
