namespace MarketEra.Api.Services;

public static class TradingClock
{
    private const int MaxProjectedHours = 10_000;

    public static DateTimeOffset? EstimateCompletion(DateTimeOffset now, TimeZoneInfo zone, long remainingHours)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (remainingHours <= 0 || remainingHours > MaxProjectedHours) return null;
        var slot = now;
        for (var hour = 0L; hour < remainingHours; hour++)
        {
            if (slot >= DateTimeOffset.MaxValue.AddDays(-1)) return null;
            slot = NextHourAt(slot, zone);
        }
        return slot;
    }

    /// <summary>
    /// Returns the first scheduled instant strictly after <paramref name="after"/>,
    /// with the offset in <paramref name="zone"/> at that instant.
    /// Slots run every minute, including overnight.
    /// </summary>
    public static DateTimeOffset NextHourAt(DateTimeOffset after, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var utcTicks = after.UtcTicks;
        var minute = new DateTimeOffset(utcTicks - utcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero).AddMinutes(1);
        return TimeZoneInfo.ConvertTime(minute, zone);
    }
}
