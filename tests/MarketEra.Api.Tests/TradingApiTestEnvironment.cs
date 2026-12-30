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

internal sealed class TradingApiTestEnvironment : IAsyncDisposable
{
    private readonly PostgresSchema _postgres;

    private TradingApiTestEnvironment(PostgresSchema postgres, string root)
    {
        _postgres = postgres;
        Root = root;
    }

    public string Root { get; }

    public static async Task<TradingApiTestEnvironment> CreateAsync() => new(
        await PostgresSchema.CreateAsync(), Directory.CreateTempSubdirectory("marketera-api-tests-").FullName);

    public Factory CreateFactory(string? retiredLivingSetting = null) => new(_postgres.ConnectionString, retiredLivingSetting);

    public Task SeedOpeningMarketAsync(string seller, string password)
    {
        var snapshot = TradingWorld.CreateCityWorld().Capture();
        var id = Guid.NewGuid();
        var account = new TradingAccount(id, seller, new PasswordHasher<string>().HashPassword(seller, password));
        var sellerPortfolio = new TradingPortfolio(1_000_000, [new TradingHolding("grain", 3, 27_000)]);
        var living = snapshot.Living!;
        var batch = LivingBatch.Legacy(living.LastBatchId + 1, "grain", 3, 0, id, null, "startup", []);
        var seed = snapshot with
        {
            Hour = 5,
            Players = [new TradingPlayerSnapshot(id, sellerPortfolio)],
            Bots = [],
            Living = living with
            {
                Players = [new(id, new([batch], null, []))],
                Bots = [],
                LastBatchId = batch.Id,
                City = null,
                CityOpening = null,
            },
        };
        seed.Markets[0] = seed.Markets[0] with { MidFen = 10_000, PreviousClose = 10_000, DayPreviousClose = 10_000 };
        return SaveWorldAsync(new TradingSave(seed, [account]));
    }

    public async Task SaveWorldAsync(TradingSave save)
    {
        await using var scope = _postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MarketEra.Api.Data.WorldDbContext>();
        await MarketEra.Api.Services.WorldDatabase.EnsureSchemaAsync(db);
        await _postgres.ExecuteAsync("""
            TRUNCATE TABLE ONLY trading_worlds, ONLY trading_markets, ONLY trading_price_history,
                ONLY trading_intraday_points, ONLY trading_daily_candles, ONLY trading_players,
                ONLY trading_accounts, ONLY trading_holders, ONLY trading_fills, ONLY trading_orders,
                ONLY trading_city_warehouse_days, ONLY trading_city_stock_adjustments,
                ONLY living_settings, ONLY living_catalog, ONLY living_recipes, ONLY living_recipe_inputs,
                ONLY living_housing_settings, ONLY living_housing_plans,
                ONLY living_world, ONLY living_floating_goods, ONLY living_human_meta, ONLY living_batches,
                ONLY living_assets, ONLY living_work_queue, ONLY living_work_failures, ONLY living_skills
            CONTINUE IDENTITY RESTRICT
            """);
        await _postgres.CreatePersistence().SaveAsync(save, previous: null);
    }

    public async Task<string> DumpWorldAsync() => JsonSerializer.Serialize(
        await _postgres.CreatePersistence().LoadAsync(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public async Task<bool> HasWorldAsync() => (await _postgres.CreatePersistence().LoadAsync()) is not null;

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        Directory.Delete(Root, recursive: true);
    }

    internal sealed class Factory(string connectionString, string? retiredLivingSetting) : WebApplicationFactory<Program>
    {
        public TradingTestTimeProvider Time { get; } = new();

        protected override IHost CreateHost(IHostBuilder builder)
        {

            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = connectionString,
                ["Trading:TimeZone"] = "UTC",
                ["Logging:LogLevel:Default"] = "Warning",
            };

            if (retiredLivingSetting is not null) settings["Living:Enabled"] = retiredLivingSetting;
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(settings);
                config.AddNullSerilogSinks();
            });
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
