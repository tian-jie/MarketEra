using System.Diagnostics;
using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace MarketEra.Api.Tests;

/// <summary>
/// Isolated PostgreSQL schema per run. Measures write/read layers with city worlds at 160 and 10_000 bots.
/// Backlog (&gt;100 ms 待确认): openspec/changes/track-game-api-latency/tasks.md
/// </summary>
public sealed class TradingPerformanceBenchmarkTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [PostgresFact(900_000)]
    public async Task BenchmarkCityBotScaling()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Trading:TimeZone"] = "UTC",
        }).Build();
        var clock = TimeProvider.System;
        var results = new Dictionary<int, BotMetrics>();
        foreach (var bots in new[] { 160, 10_000 })
            results[bots] = await MeasureBotCountAsync(settings, clock, bots);

        WriteReport(results);
    }

    private void WriteReport(Dictionary<int, BotMetrics> results)
    {
        var s160 = results[160];
        var s10k = results[10_000];
        string Row(string name, Func<BotMetrics, string> fmt) =>
            $"| {name} | {fmt(s160)} | {fmt(s10k)} |";

        var lines = new[]
        {
            "| 指标 | 160 机器人 | 10000 机器人 |",
            "| --- | ---: | ---: |",
            Row("LivingState JSON (KB)", m => $"{m.LivingStateKilobytes:F1}"),
            Row("内存构建世界", m => $"{m.BuildWorldMs:F0} ms"),
            Row("首次落盘（冷启动）", m => $"{m.InitialSaveMs:F0} ms"),
            Row("纯内存 PlaceOrder", m => $"{m.DomainPlaceOrderMs:F2} ms"),
            Row("纯内存 ActLiving(produce)", m => $"{m.DomainProduceMs:F2} ms"),
            Row("Capture 快照", m => $"{m.CaptureMs:F1} ms"),
            Row("序列化 LivingState", m => $"{m.SerializeLivingMs:F1} ms"),
            Row("从 DB LoadAsync", m => $"{m.LoadWorldMs:F0} ms"),
            Row("仅 SaveAsync（无重载）", m => $"{m.SaveOnlyMs:F0} ms"),
            Row("**Host 下单（内存+落盘+锁）**", m => $"**{m.HostPlaceOrderMs:F0} ms**"),
            Row("**Host 开始制造（含落盘）**", m => $"**{m.HostProduceMs:F0} ms**"),
            Row("校验失败下单（无落盘）", m => $"{m.RejectOrderMs:F2} ms"),
            Row("串行读 4 接口", m => $"{m.ReadsSerialMs:F1} ms"),
            Row("并行读 4 接口", m => $"{m.ReadsParallelMs:F1} ms"),
            Row("模拟下单后 fan-out（写+5 读）", m => $"{m.PostOrderFanoutMs:F0} ms"),
            Row("AdvanceHour（模拟+落盘）", m => $"{m.AdvanceHourMs:F0} ms"),
            Row("落盘进行中 GET market 排队", m => $"{m.ContentionReadMs:F0} ms"),
        };
        foreach (var line in lines) output.WriteLine(line);

        output.WriteLine("");
        output.WriteLine("10k 机器人：Host 下单时间分解（SaveAsync 为独立探测，与下单内 Capture 可能重叠，供数量级对照）");
        Breakdown("Host 下单", s10k.HostPlaceOrderMs,
            ("纯内存 PlaceOrder", s10k.DomainPlaceOrderMs),
            ("Capture", s10k.CaptureMs),
            ("SaveAsync（无重载）", s10k.SaveOnlyMs));
        Breakdown("Host 制造", s10k.HostProduceMs,
            ("纯内存 produce", s10k.DomainProduceMs),
            ("Capture", s10k.CaptureMs),
            ("SaveAsync（无重载）", s10k.SaveOnlyMs));
        output.WriteLine("");
        output.WriteLine("前端相关增量（10k）：");
        output.WriteLine($"  - 仅 Host 下单: {s10k.HostPlaceOrderMs:F0} ms");
        output.WriteLine($"  - 再加并行读 fan-out（无 chart）: +{Math.Max(0, s10k.ReadsParallelMs):F0} ms → ~{s10k.HostPlaceOrderMs + s10k.ReadsParallelMs:F0} ms");
        output.WriteLine($"  - 完整 post-order（含 chart）: {s10k.PostOrderFanoutMs:F0} ms");
        output.WriteLine($"  - 整点 AdvanceHour 占锁: {s10k.AdvanceHourMs:F0} ms（期间用户请求排队）");
    }

    private void Breakdown(string label, double total, params (string name, double ms)[] parts)
    {
        output.WriteLine($"{label} ≈ {total:F0} ms");
        foreach (var (name, ms) in parts)
            output.WriteLine($"  - {name}: {ms:F1} ms ({(total > 0 ? ms / total * 100 : 0):F0}%)");
    }

    private sealed record BotMetrics(
        double LivingStateKilobytes, double BuildWorldMs, double InitialSaveMs,
        double DomainPlaceOrderMs, double DomainProduceMs, double CaptureMs, double SerializeLivingMs,
        double LoadWorldMs, double SaveOnlyMs,
        double HostPlaceOrderMs, double HostProduceMs, double RejectOrderMs,
        double ReadsSerialMs, double ReadsParallelMs, double PostOrderFanoutMs,
        double AdvanceHourMs, double ContentionReadMs);

    private async Task<BotMetrics> MeasureBotCountAsync(IConfiguration settings, TimeProvider clock, int botCount)
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();

        var buildSw = Stopwatch.StartNew();
        var world = TradingWorld.CreateCityWorld();
        world.SetPopulationParameters(botCount, 10_000);
        world.ExpandCityBots();
        var playerId = world.AddPlayer();
        var hash = new PasswordHasher<string>().HashPassword("bench", "pw");
        var snapshot = world.Capture() with { Hour = 31 };
        var initial = new TradingSave(snapshot, [new TradingAccount(playerId, "bench", hash, clock.GetUtcNow())]);
        buildSw.Stop();

        var livingKb = SerializeLivingBytes(snapshot) / 1024d;
        await using (var scope = postgres.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
            await WorldDatabase.EnsureSchemaAsync(db);
        }

        var initialSaveMs = await TimeAsync(() => persistence.SaveAsync(initial, previous: null));

        var frozen = await persistence.LoadAsync();
        var benchPrice = new TradingWorld(frozen!.World).Quotes().First(quote => quote.Category == "grain").LowerLimit;
        var domainPlaceMs = Time(() => new TradingWorld(frozen.World).PlaceOrder(playerId, "grain", "buy", 1, benchPrice));
        var domainProduceMs = Time(() => new TradingWorld(frozen.World).ActLiving(playerId, "produce", "grain", null, 1, null));
        var captureMs = Time(() => _ = new TradingWorld(frozen.World).Capture());
        var serializeMs = Time(() => _ = SerializeLivingBytes(frozen.World));

        var loadWorldMs = await TimeAsync(async () => _ = await persistence.LoadAsync());

        var before = await persistence.LoadAsync();
        var mutator = new TradingWorld(before!.World);
        var mutatePrice = mutator.Quotes().First(quote => quote.Category == "grain").LowerLimit;
        mutator.PlaceOrder(playerId, "grain", "buy", 1, mutatePrice);
        var afterSave = new TradingSave(mutator.Capture(), before.Accounts);
        var saveOnlyMs = await TimeAsync(() => persistence.SaveAsync(afterSave, before));

        var host = new TradingHost(postgres.CreatePersistence(), clock, settings);
        await host.InitializeAsync();
        var session = await host.LoginAsync("bench", "pw");
        var token = session.Token;
        var grain = (await host.GetMarketAsync()).Quotes.First(quote => quote.Category == "grain");
        var sentAt = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var gameDay = 31L / 24;

        var hostPlaceMs = await TimeAsync(() => host.PlaceOrderAsync(token, "grain", "buy", 1, grain.LowerLimit, gameDay, sentAt + 1));
        var hostProduceMs = await TimeAsync(() => host.ActLivingAsync(token, "produce", "grain", null, 1, null));
        var rejectMs = await TimeAsync(async () =>
        {
            try
            {
                await host.PlaceOrderAsync(token, "grain", "buy", 1, grain.UpperLimit + 1, gameDay, sentAt + 2);
            }
            catch (TradingException) { }
        });

        var readsSerialMs = await TimeAsync(async () =>
        {
            await host.GetMarketAsync();
            await host.GetLivingAsync(token);
            await host.GetPortfolioAsync(token);
            await host.GetOrdersAsync(token);
        });

        var readsParallelMs = await TimeAsync(async () =>
        {
            await Task.WhenAll(host.GetMarketAsync(), host.GetLivingAsync(token), host.GetPortfolioAsync(token),
                host.GetOrdersAsync(token));
        });

        var postOrderFanoutMs = await TimeAsync(async () =>
        {
            await host.PlaceOrderAsync(token, "grain", "buy", 1, grain.LowerLimit, gameDay, sentAt + 30);
            await Task.WhenAll(host.GetMarketAsync(), host.GetChartAsync("grain"), host.GetLivingAsync(token),
                host.GetPortfolioAsync(token), host.GetOrdersAsync(token));
        });

        var advanceHourMs = await TimeAsync(() => host.AdvanceHourAsync());

        double contentionReadMs;
        {
            var write = host.PlaceOrderAsync(token, "grain", "buy", 1, grain.LowerLimit, gameDay, sentAt + 40);
            await Task.Delay(10);
            var sw = Stopwatch.StartNew();
            await host.GetMarketAsync();
            sw.Stop();
            await write;
            contentionReadMs = sw.Elapsed.TotalMilliseconds;
        }

        output.WriteLine($"[bots={botCount}] build={buildSw.ElapsedMilliseconds}ms initialSave={initialSaveMs:F0}ms");
        return new BotMetrics(livingKb, buildSw.Elapsed.TotalMilliseconds, initialSaveMs,
            domainPlaceMs, domainProduceMs, captureMs, serializeMs, loadWorldMs, saveOnlyMs,
            hostPlaceMs, hostProduceMs, rejectMs, readsSerialMs, readsParallelMs, postOrderFanoutMs,
            advanceHourMs, contentionReadMs);
    }

    private static double Time(Action action)
    {
        var sw = Stopwatch.StartNew();
        action();
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    private static async Task<double> TimeAsync(Func<Task> action)
    {
        var sw = Stopwatch.StartNew();
        await action();
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    private static int SerializeLivingBytes(TradingSnapshot snapshot)
    {
        var living = snapshot.Living ?? throw new InvalidOperationException("Missing living snapshot.");
        return JsonSerializer.Serialize(new
        {
            living.Players,
            living.Bots,
            living.LastBatchId,
            living.LastAssetId,
            living.Housing,
            living.City,
            living.CityOpening,
            living.BotTarget,
            living.ResidentRatioTenThousandths,
        }, Json).Length;
    }
}