namespace MarketEra.Api.Services;

public static class TradingClock
{
    private const int DayStartMinute = 8 * 60;
    private const int DayEndMinute = 22 * 60;
    private const int MinutesPerDay = 24 * 60;
    private const int OvernightInterval = 25;

    /// <summary>
    /// Returns the first scheduled instant strictly after <paramref name="after"/>,
    /// with the offset in <paramref name="zone"/> at that instant.
    /// Local slots run every minute from 08:01 through 22:00, then every 25 minutes
    /// from 22:25 through 08:00 the next day.
    /// </summary>
    public static DateTimeOffset NextHourAt(DateTimeOffset after, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        // Walk UTC minutes so nonexistent local slots are skipped and repeated slots
        // are visited in chronological order, with their respective offsets.
        var utcTicks = after.UtcTicks;
        var minute = new DateTimeOffset(utcTicks - utcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
        while (true)
        {
            minute = minute.AddMinutes(1);
            var local = minute.ToOffset(zone.GetUtcOffset(minute));
            var minuteOfDay = local.Hour * 60 + local.Minute;
            if (minuteOfDay > DayStartMinute && minuteOfDay <= DayEndMinute)
                return local;

            if (minuteOfDay <= DayStartMinute)
                minuteOfDay += MinutesPerDay;

            if ((minuteOfDay - DayEndMinute) % OvernightInterval == 0)
                return local;
        }
    }
}
