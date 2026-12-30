using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;

using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public sealed class LivingApiTests
{
    [PostgresFact]
    public async Task ManufacturingCanBeQueuedAndTheCurrentManufacturingJobCanBeAppended()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var host = factory.Services.GetRequiredService<TradingHost>();
        var rules = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(rules with { Recipes = rules.Recipes.Select(recipe => recipe.Item == "clothes"
            ? new LivingRecipe("clothes", 1, 1, 1_000, [new("cloth", 2)]) : recipe).ToArray() });
        await Act(client, new { action = "produce", item = "cloth", quantity = 4 });
        var queued = await Act(client, new { action = "craft", item = "clothes", quantity = 1 });
        Assert.Equal("clothes", Assert.Single(queued.QueuedBatches()).Item);
        await host.AdvanceHourAsync();
        var manufacturing = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal("clothes", manufacturing.Job!.Item);
        await Act(client, new { action = "craft", item = "ration", quantity = 3 });
        await Act(client, new { action = "craft", item = "clothes", quantity = 2 });
        var appended = await Act(client, new { action = "produce", item = "cloth", quantity = 4 });
        Assert.Equal(new[] { "ration", "clothes", "cloth" }, appended.QueuedBatches().Select(work => work.Item));
        Assert.Equal(new[] { 3, 2, 4 }, appended.QueuedBatches().Select(work => work.Quantity));
        await host.AdvanceHourAsync();
        var next = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal("clothes", next.Job!.Item);
        Assert.Equal("ration", Assert.Single(next.WorkFailures!).Item);
        await host.AdvanceHourAsync();
        var after = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal("cloth", after.Job!.Item);
        Assert.Equal(2, after.Inventory.Single(item => item.Item == "clothes").Quantity);
        Assert.Equal(new[] { "ration", "clothes" }, after.WorkFailures!.Select(failure => failure.Item));
    }

    [PostgresFact]
    public async Task LivingTimingCountsDownTheEntireCurrentSubmittedTask()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var host = factory.Services.GetRequiredService<TradingHost>();

        var started = await Act(client, new { action = "produce", item = "cloth", quantity = 12 });
        Assert.Equal(factory.Time.GetUtcNow().ToUnixTimeMilliseconds(), started.ServerTime);
        Assert.Equal(factory.Time.GetUtcNow().AddMinutes(3).ToUnixTimeMilliseconds(), started.WorkCompletesAt);
        Assert.Equal(12, started.RunningBatch()!.Quantity);

        var refreshed = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal(started.WorkCompletesAt, refreshed.WorkCompletesAt);

        await host.AdvanceHourAsync();
        var continued = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Null(continued.Job);
        Assert.Equal(12, continued.Batches.Single(batch => batch.Status == LivingProductionStatus.Done && batch.Item == "cloth").Quantity);
    }

    [PostgresFact]
    public async Task FreshCityWorldProductionPersistsWithoutHousing()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var factory = environment.CreateFactory(retiredLivingSetting: "false"))
        using (var client = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/living")).StatusCode);
            var market = (await client.GetFromJsonAsync<TradingMarket>("/market"))!;
            Assert.Equal(100, market.Quotes.Single(item => item.Category == "grain").Price);
            Assert.Equal(125, market.Quotes.Single(item => item.Category == "wood").Price);
            Assert.Equal(125, market.Quotes.Single(item => item.Category == "cloth").Price);
            Assert.Equal(250, market.Quotes.Single(item => item.Category == "iron").Price);
            await SignIn(client, "/accounts");
            var view = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.NotEqual(Guid.Empty, view.PlayerId);
            Assert.Empty(view.Houses);
            Assert.DoesNotContain(view.Catalog, item => item.Kind == LivingItemKind.Housing);
            var working = await Act(client, new { action = "produce", item = "grain", quantity = 5 });
            Assert.Equal("grain", working.Job!.Item);
            var queued = await Act(client, new { action = "produce", item = "wood", quantity = 8 });
            Assert.Equal(8, Assert.Single(queued.QueuedBatches()).Quantity);
        }
        await using (var factory = environment.CreateFactory())
        using (var client = factory.CreateClient())
        {
            await SignIn(client, "/sessions");
            var restored = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Equal("grain", restored.Job!.Item);
            Assert.Equal(8, Assert.Single(restored.QueuedBatches()).Quantity);
            Assert.Empty(restored.Houses);
            var host = factory.Services.GetRequiredService<TradingHost>();
            await host.AdvanceHourAsync();
            var after = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Equal("wood", after.Job!.Item);
            Assert.Equal(5, after.Inventory.Single(line => line.Item == "grain").AvailableQuantity);
            Assert.Contains(after.Batches, batch => batch.Item == "grain" && batch.FinishedHour is not null);
            await host.AdvanceHourAsync();
            Assert.Equal(5, (await client.GetFromJsonAsync<LivingView>("/living"))!.Inventory.Single(line => line.Item == "grain").AvailableQuantity);
            await host.AdvanceHourAsync();
            var completed = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Null(completed.Job);
            Assert.Equal(8, completed.Inventory.Single(line => line.Item == "wood").AvailableQuantity);
        }
    }

    [PostgresFact]
    public async Task ActiveJobFollowsOpenBatchAfterPersistenceReload()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var host = factory.Services.GetRequiredService<TradingHost>();
        var grainHours = (await host.GetLivingRulesAsync())!.Recipes.Single(recipe => recipe.Item == "grain").Hours;

        var started = await Act(client, new { action = "produce", item = "grain", quantity = 5 });
        Assert.Equal("grain", started.Job!.Item);
        Assert.Equal(grainHours, started.Job.CompletesHour - started.Job.StartedHour);
        Assert.Contains(started.Batches, batch => batch.Item == "grain" && batch.FinishedHour is null);

        await using var reloaded = environment.CreateFactory();
        using var reloadedClient = reloaded.CreateClient();
        await SignIn(reloadedClient, "/sessions");
        var afterReload = (await reloadedClient.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal("grain", afterReload.Job!.Item);
        Assert.Equal(grainHours, afterReload.Job.CompletesHour - afterReload.Job.StartedHour);
        Assert.Contains(afterReload.Batches, batch => batch.Item == "grain" && batch.FinishedHour is null);
    }

    [PostgresFact]
    public async Task OneActionCreatesOneProductionBatchRow()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var view = await Act(client, new { action = "craft", item = "ration", quantity = 2 });
        Assert.Equal(2, Assert.Single(view.Batches.Where(batch => batch.Status is LivingProductionStatus.Running or LivingProductionStatus.Queued)).Quantity);
    }

    [PostgresFact]
    public async Task StartupRejectsLegacyWorldWithoutReplacingIt()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var legacy = new TradingSnapshot(42, [new("grain", 10_000, 0, 0, 0, [])], [], []);
        await environment.SaveWorldAsync(new(legacy, []));
        var oldSnapshot = await environment.DumpWorldAsync();
        await using var factory = environment.CreateFactory(retiredLivingSetting: "false");
        var error = Record.Exception(() => factory.CreateClient());
        Assert.Contains("legacy world without a living economy", error?.ToString());
        Assert.Equal(oldSnapshot, await environment.DumpWorldAsync());
    }


    private static async Task SignIn(HttpClient client, string path)
    {
        using var response = await client.PostAsJsonAsync(path, new { username = "LivingPlayer", password = "test-password" });
        response.EnsureSuccessStatusCode();
        var session = (await response.Content.ReadFromJsonAsync<TradingSession>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
    }

    private static async Task<LivingView> Act(HttpClient client, object request)
    {
        using var response = await client.PostAsJsonAsync("/living/actions", request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LivingView>())!;
    }
}