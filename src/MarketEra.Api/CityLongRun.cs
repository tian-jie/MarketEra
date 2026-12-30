using System.Diagnostics;
using System.Globalization;
using MarketEra.Api.Configuration;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MarketEra.Api;

internal static class CityLongRun
{
    internal sealed record Options(int Days, int Bots, string ResidentRatio, bool Reset, int LogEveryDays);

    internal static Options ParseOptions(string[] args)
    {
        var days = 5000;
        var bots = 10_000;
        var ratio = "1.3";
        var reset = true;
        var logEvery = 1;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (TryRead(arg, "--days", out var daysText) || (arg == "--days" && TryPeek(args, i, out daysText)))
            {
                if (arg == "--days") i++;
                days = ParsePositive(daysText, nameof(days));
                continue;
            }
            if (TryRead(arg, "--bots", out var botsText) || (arg == "--bots" && TryPeek(args, i, out botsText)))
            {
                if (arg == "--bots") i++;
                bots = ParsePositive(botsText, nameof(bots));
                if (bots > 10_000) throw new ArgumentException("Bot count cannot exceed 10000.");
                continue;
            }
            if (TryRead(arg, "--resident-ratio", out var ratioText) ||
                (arg == "--resident-ratio" && TryPeek(args, i, out ratioText)))
            {
                if (arg == "--resident-ratio") i++;
                ratio = ratioText ?? throw new ArgumentException("Missing resident ratio.");
                continue;
            }
            if (string.Equals(arg, "--reset", StringComparison.Ordinal)) { reset = true; continue; }
            if (string.Equals(arg, "--no-reset", StringComparison.Ordinal)) { reset = false; continue; }
            if (TryRead(arg, "--log-every-days", out var logText) ||
                (arg == "--log-every-days" && TryPeek(args, i, out logText)))
            {
                if (arg == "--log-every-days") i++;
                logEvery = ParsePositive(logText, "log-every-days");
                continue;
            }
        }
        if (days < 1) throw new ArgumentException("Days must be at least 1.");
        if (logEvery < 1) throw new ArgumentException("log-every-days must be at least 1.");
        return new(days, bots, ratio, reset, logEvery);
    }

    public static async Task<int> RunAsync(string[] args)
    {
        Options options;
        try { options = ParseOptions(args); }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            PrintUsage();
            return 1;
        }

        var settings = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Living:ResetConfirmation"] = Environment.GetEnvironmentVariable("Living__ResetConfirmation"),
            })
            .Build();
        var contentRoot = Directory.GetCurrentDirectory();
        var baseConnection = PostgresConfiguration.GetConnectionString(settings, contentRoot);
        var searchPath = Environment.GetEnvironmentVariable("MARKETERA_LONGRUN_PG_SCHEMA")
            ?? settings["MARKETERA_LONGRUN_PG_SCHEMA"];
        if (string.IsNullOrWhiteSpace(searchPath))
        {
            searchPath = $"marketera_longrun_{Guid.NewGuid():N}";
            await using var bootstrap = new NpgsqlConnection(baseConnection);
            await bootstrap.OpenAsync();
            await using var create = new NpgsqlCommand($"""CREATE SCHEMA "{searchPath}";""", bootstrap);
            await create.ExecuteNonQueryAsync();
            Console.WriteLine($"[city-long-run] created schema {searchPath}");
        }

        var connectionString = new NpgsqlConnectionStringBuilder(baseConnection)
        {
            Pooling = false,
            SearchPath = searchPath,
        }.ConnectionString;
        var optionsBuilder = new DbContextOptionsBuilder<WorldDbContext>().UseNpgsql(connectionString).Options;
        await using var services = new ServiceCollection()
            .AddScoped(_ => new WorldDbContext(optionsBuilder))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<TradingPersistence>()
            .AddSingleton(sp => new TradingHost(sp.GetRequiredService<TradingPersistence>(), TimeProvider.System, settings))
            .BuildServiceProvider();

        if (options.Reset)
            await LivingWorldReset.RunAsync(services, settings);

        await using (var initScope = services.CreateAsyncScope())
            await WorldDatabase.InitializeAsync(initScope.ServiceProvider);
        var host = services.GetRequiredService<TradingHost>();
        await host.InitializeAsync();
        var overview = await host.ApplyPopulationMixAsync(new(options.Bots.ToString(CultureInfo.InvariantCulture),
            options.ResidentRatio));
        var targetHour = (long)options.Days * 24;
        var startHour = overview.Hour;
        if (startHour > targetHour)
        {
            Console.Error.WriteLine(
                $"World hour {startHour} is already past target {targetHour}; use --reset or raise --days.");
            return 1;
        }

        Console.WriteLine(
            $"[city-long-run] bots={options.Bots} residentRatio={options.ResidentRatio} population={overview.Population} " +
            $"fromHour={startHour} targetHour={targetHour} days={options.Days} reset={options.Reset}");
        var totalHours = targetHour - startHour;
        var sw = Stopwatch.StartNew();
        var lastLoggedDay = startHour / 24 - 1;
        while (true)
        {
            await host.AdvanceHourAsync();
            var market = await host.GetMarketAsync();
            var hour = market.Hour;
            if (hour >= targetHour) break;
            var day = hour / 24;
            if (day <= lastLoggedDay || day % options.LogEveryDays != 0) continue;
            lastLoggedDay = day;
            var city = await host.GetCityOverviewAsync();
            var elapsed = sw.Elapsed;
            var done = hour - startHour;
            var rate = done / Math.Max(elapsed.TotalSeconds, 0.001);
            var remaining = TimeSpan.FromSeconds((totalHours - done) / Math.Max(rate, 0.001));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[day {day}] hour={hour} population={city?.Population} rationsUnmet={city?.Warehouse.FirstOrDefault(s => s.Item == "ration")?.PendingDemand} " +
                $"elapsed={elapsed:hh\\:mm\\:ss} ~{rate:F1} h/s eta={remaining:hh\\:mm\\:ss}"));
        }

        sw.Stop();
        var final = await host.GetCityOverviewAsync();
        var history = await host.GetCityHistoryAsync(1);
        Console.WriteLine(
            $"[city-long-run] done hour={targetHour} wall={sw.Elapsed:hh\\:mm\\:ss} population={final?.Population} " +
            $"warehouseDays={history.Days.Length} (page 1)");
        return 0;
    }

    private static void PrintUsage() =>
        Console.Error.WriteLine("""
            Usage: dotnet run --project src/MarketEra.Api -- --city-long-run [--reset|--no-reset] [--days N] [--bots N]
              [--resident-ratio R] [--log-every-days N]
            Environment: POSTGRES_* and Living__ResetConfirmation=DELETE-MARKETERA-DATA when using --reset.
            """);

    private static bool TryRead(string arg, string name, out string? value)
    {
        if (!arg.StartsWith(name + '=', StringComparison.Ordinal)) { value = null; return false; }
        value = arg[(name.Length + 1)..];
        return true;
    }

    private static bool TryPeek(string[] args, int index, out string? value)
    {
        value = index + 1 < args.Length ? args[index + 1] : null;
        return value is not null;
    }

    private static int ParsePositive(string? text, string label)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1)
            throw new ArgumentException($"{label} must be a positive integer.");
        return value;
    }
}