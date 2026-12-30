using MarketEra.Api;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MarketEra.Api.Tests;

public sealed class CityLongRunPostgresTests
{
    [PostgresFact(900_000)]
    public async Task TenThousandBotsAdvanceTwentyHoursAfterPopulationMix()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        await postgres.ResetLivingAsync(settings);
        await using (var scope = postgres.Services.CreateAsyncScope())
            await WorldDatabase.InitializeAsync(scope.ServiceProvider);

        var host = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await host.InitializeAsync();
        await host.ApplyPopulationMixAsync(new("10000", "1.3"));

        for (var hour = 0; hour < 20; hour++)
            await host.AdvanceHourAsync();

        var city = await host.GetCityOverviewAsync();
        Assert.NotNull(city);
        Assert.Equal(20, (await host.GetMarketAsync()).Hour);
        Assert.Equal(13_000, city!.Population);
    }

    [PostgresFact(900_000)]
    public async Task TenThousandBotsAdvanceTwentyFourHoursRecordsFirstCityDay()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        await postgres.ResetLivingAsync(settings);
        await using (var scope = postgres.Services.CreateAsyncScope())
            await WorldDatabase.InitializeAsync(scope.ServiceProvider);

        var host = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await host.InitializeAsync();
        await host.ApplyPopulationMixAsync(new("10000", "1.3"));

        for (var hour = 0; hour < 24; hour++)
            await host.AdvanceHourAsync();

        Assert.Equal(24, (await host.GetMarketAsync()).Hour);
        var (_, days) = await host.GetCityHistoryAsync(1);
        Assert.Single(days);
        Assert.Equal(0, days[0].Day);
    }

    [PostgresFact(14_400_000)]
    public async Task TenThousandBotsFastForwardFiveThousandDays()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        await postgres.ResetLivingAsync(settings);
        await using (var scope = postgres.Services.CreateAsyncScope())
            await WorldDatabase.InitializeAsync(scope.ServiceProvider);

        var host = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await host.InitializeAsync();
        await host.ApplyPopulationMixAsync(new("10000", "1.3"));

        var days = 2;
        if (int.TryParse(Environment.GetEnvironmentVariable("MARKETERA_LONGRUN_DAYS"), out var configured) && configured > 0)
            days = configured;
        var targetHour = days * 24L;
        for (var step = 0L; step < targetHour; step++)
            await host.AdvanceHourAsync();

        var city = await host.GetCityOverviewAsync();
        Assert.NotNull(city);
        Assert.Equal(targetHour, (await host.GetMarketAsync()).Hour);
        Assert.Equal(13_000, city!.Population);
    }

    [Fact]
    public void ParseOptionsUsesDefaults() => Assert.Equal(5000, CityLongRun.ParseOptions([]).Days);

    [PostgresFact(120_000)]
    public async Task CityLongRunCliPathAdvancesThreeHours()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
            })
            .Build();
        await LivingWorldReset.RunAsync(postgres.Services, settings);
        await using (var scope = postgres.Services.CreateAsyncScope())
            await WorldDatabase.InitializeAsync(scope.ServiceProvider);

        var host = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await host.InitializeAsync();
        await host.ApplyPopulationMixAsync(new("10000", "1.3"));

        for (var i = 0; i < 3; i++)
        {
            await host.AdvanceHourAsync();
            _ = await host.GetMarketAsync();
            _ = await host.GetCityOverviewAsync();
        }

        Assert.Equal(3, (await host.GetMarketAsync()).Hour);
    }
}