namespace MarketEra.Api.Services;

public sealed class WorldAdvanceWorker(WorldHost world, IConfiguration config, IQuoteCache quotes, WorldPersistence persistence, ILogger<WorldAdvanceWorker> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = config.GetValue<int>("World:AutoAdvanceSeconds", 0);
        if (seconds <= 0)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                world.Simulation.Advance(1);
                quotes.InvalidateAll();
                await persistence.SaveAsync(world, stoppingToken);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "auto advance failed");
            }
        }
    }
}