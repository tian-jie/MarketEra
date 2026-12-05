using System.Text.Json;
using System.Threading.Channels;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MarketEra.Api.Tests;

internal sealed class TradingApiTestEnvironment : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("marketera-api-tests-");

    public string SnapshotPath => Path.Combine(_directory.FullName, "world.json");

    public Factory CreateFactory() => new(SnapshotPath);

    public void SeedOpeningMarket(string seller, string password)
    {
        var snapshot = new TradingWorld().Capture();
        var id = Guid.NewGuid();
        var account = new TradingAccount(id, seller, new PasswordHasher<string>().HashPassword(seller, password));
        var sellerPortfolio = new TradingPortfolio(1_000_000, [new TradingHolding("grain", 3, 27_000)]);
        // Keep the full bot population so startup does not add funded bots to the fixture.
        var inactiveBot = new TradingPortfolio(0, []);
        var seed = snapshot with
        {
            Hour = 5,
            Players = [new TradingPlayerSnapshot(id, sellerPortfolio)],
            Bots = Enumerable.Repeat(inactiveBot, snapshot.Bots.Length).ToArray(),
        };
        File.WriteAllText(SnapshotPath, JsonSerializer.Serialize(new TradingSave(seed, [account]), JsonSerializerOptions.Web));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    internal sealed class Factory(string snapshotPath) : WebApplicationFactory<Program>
    {
        public TradingTestTimeProvider Time { get; } = new();

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // Program reads the connection string before Build(), so supply it as a startup argument too.
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "",
                ["Trading:SnapshotPath"] = snapshotPath,
                ["Trading:TimeZone"] = "UTC",
                ["Logging:LogLevel:Default"] = "Warning",
            };
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(settings));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            return base.CreateHost(builder);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }
}

// TradingWorker uses one-shot Task.Delay timers. Capture them so a test can wait for
// the worker to schedule the next slot before handing it another hour.
internal sealed class TradingTestTimeProvider : TimeProvider
{
    private readonly Channel<DelayTimer> _timers = Channel.CreateUnbounded<DelayTimer>();
    private long _utcTicks = new DateTimeOffset(2026, 1, 2, 8, 0, 0, TimeSpan.Zero).Ticks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (period != Timeout.InfiniteTimeSpan)
            throw new NotSupportedException("Only one-shot delays are supported by the test clock.");

        var timer = new DelayTimer(GetUtcNow().Add(dueTime), () => callback(state));
        _timers.Writer.TryWrite(timer);
        return timer;
    }

    public async Task<DateTimeOffset> AdvanceToNextScheduledHourAsync()
    {
        var slot = TradingClock.NextHourAt(GetUtcNow(), TimeZoneInfo.Utc);
        while (GetUtcNow() < slot)
            await FireNextTimerAsync();
        return GetUtcNow();
    }

    public async Task FireNextTimerAsync(DateTimeOffset? wallTime = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var timer = await _timers.Reader.ReadAsync(timeout.Token);
        Interlocked.Exchange(ref _utcTicks, (wallTime ?? timer.DueAt).UtcTicks);
        timer.Fire();
        await _timers.Reader.WaitToReadAsync(timeout.Token);
    }

    private sealed class DelayTimer(DateTimeOffset dueAt, Action callback) : ITimer
    {
        private Action? _callback = callback;
        public DateTimeOffset DueAt { get; } = dueAt;
        public void Fire() => Interlocked.Exchange(ref _callback, null)?.Invoke();
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        public void Dispose() => Interlocked.Exchange(ref _callback, null);
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
