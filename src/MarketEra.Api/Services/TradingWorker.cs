namespace MarketEra.Api.Services;

public sealed class TradingWorker(TradingHost world, TimeProvider time, IConfiguration config, ILogger<TradingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan ClockCheckInterval = TimeSpan.FromSeconds(15);
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(config["Trading:TimeZone"] ?? "Asia/Shanghai");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var slot = TradingClock.NextHourAt(time.GetUtcNow(), _zone);
            var remaining = slot - time.GetUtcNow();
            // Relative timers can stop during system sleep. Recheck wall time frequently so
            // an overnight wait cannot keep the world frozen after the machine wakes.
            while (remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining < ClockCheckInterval ? remaining : ClockCheckInterval, time, stoppingToken);
                remaining = slot - time.GetUtcNow();
            }
            if (stoppingToken.IsCancellationRequested) break;
            if (remaining < -ClockCheckInterval) continue; // Resume at the next slot; don't replay missed hours.

            try { await world.AdvanceHourAsync(); }
            catch (Exception error) { logger.LogError(error, "Could not settle trading hour at {Slot}", slot); }
        }
    }
}
