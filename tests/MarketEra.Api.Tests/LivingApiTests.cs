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
        await using var factory = environment.CreateFactory(useApplicationDefaults: true);
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var host = factory.Services.GetRequiredService<TradingHost>();
        await Act(client, new { action = "produce", item = "cloth" });
        var queued = await Act(client, new { action = "craft", item = "clothes", quantity = 1 });
        Assert.Equal("clothes", Assert.Single(queued.WorkQueue!).Item);
        await host.AdvanceHourAsync();
        var manufacturing = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal("clothes", manufacturing.Job!.Item);
        await Act(client, new { action = "craft", item = "ration", quantity = 3 });
        await Act(client, new { action = "craft", item = "clothes", quantity = 2 });
        var appended = await Act(client, new { action = "produce", item = "cloth", quantity = 1 });
        Assert.Equal(new[] { "ration", "clothes", "cloth" }, appended.WorkQueue!.Select(work => work.Item));
        Assert.Equal(new[] { 3, 2, 1 }, appended.WorkQueue!.Select(work => work.RemainingBatches));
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
        await using var factory = environment.CreateFactory(useApplicationDefaults: true);
        using var client = factory.CreateClient();
        await SignIn(client, "/accounts");
        var host = factory.Services.GetRequiredService<TradingHost>();

        var started = await Act(client, new { action = "produce", item = "cloth", quantity = 3 });
        Assert.Equal(factory.Time.GetUtcNow().ToUnixTimeMilliseconds(), started.ServerTime);
        Assert.Equal(factory.Time.GetUtcNow().AddMinutes(3).ToUnixTimeMilliseconds(), started.WorkCompletesAt);
        Assert.Equal(2, started.ActiveWork!.RemainingBatches);

        var refreshed = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal(started.WorkCompletesAt, refreshed.WorkCompletesAt);

        await host.AdvanceHourAsync();
        var continued = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal(factory.Time.GetUtcNow().AddMinutes(2).ToUnixTimeMilliseconds(), continued.WorkCompletesAt);
        Assert.Equal(1, continued.ActiveWork!.RemainingBatches);

        await host.AdvanceHourAsync();
        var nearlyDone = (await client.GetFromJsonAsync<LivingView>("/living"))!;
        Assert.Equal(factory.Time.GetUtcNow().AddMinutes(1).ToUnixTimeMilliseconds(), nearlyDone.WorkCompletesAt);
        Assert.Equal(0, nearlyDone.ActiveWork!.RemainingBatches);
    }

    [PostgresFact]
    public async Task FreshWorldProductionAndHousingPersistThroughRestart()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var factory = environment.CreateFactory(useApplicationDefaults: true))
        using (var client = factory.CreateClient())
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/living")).StatusCode);
            var market = (await client.GetFromJsonAsync<TradingMarket>("/market"))!;
            Assert.Equal(100, market.Quotes.Single(item => item.Category == "grain").Price);
            Assert.Equal(200, market.Quotes.Single(item => item.Category == "wood").Price);
            Assert.Equal(500, market.Quotes.Single(item => item.Category == "cloth").Price);
            Assert.Equal(1_000, market.Quotes.Single(item => item.Category == "iron").Price);
            await SignIn(client, "/accounts");
            var view = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.NotEqual(Guid.Empty, view.PlayerId);
            var forSale = view.Houses.First(house => house.Unit.Kind == HousingKind.Plain && house.Unit.AskingPriceFen is not null);
            var owned = await Act(client, new { action = "buy-house", reference = forSale.Unit.Id.ToString(), limitPrice = forSale.Unit.AskingPriceFen });
            Assert.Equal(view.PlayerId, owned.Houses.Single(house => house.Unit.Id == forSale.Unit.Id).Unit.Owner.PlayerId);
            var working = await Act(client, new { action = "produce", item = "grain" });
            Assert.Equal("grain", working.Job!.Item);
            var queued = await Act(client, new { action = "produce", item = "wood", quantity = 2 });
            Assert.Equal(2, Assert.Single(queued.WorkQueue!).RemainingBatches);
        }
        await using (var factory = environment.CreateFactory(useApplicationDefaults: true))
        using (var client = factory.CreateClient())
        {
            await SignIn(client, "/sessions");
            var restored = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Equal("grain", restored.Job!.Item);
            Assert.Equal(2, Assert.Single(restored.WorkQueue!).RemainingBatches);
            Assert.Contains(restored.Houses, house => house.Unit.Owner.PlayerId == restored.PlayerId);
            var host = factory.Services.GetRequiredService<TradingHost>();
            await host.AdvanceHourAsync();
            var after = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Equal("wood", after.Job!.Item);
            Assert.Equal(8, after.Inventory.Single(line => line.Item == "grain").AvailableQuantity);
            Assert.Contains(after.Batches, batch => batch.ProducerId == after.PlayerId && batch.Item == "grain");
            await host.AdvanceHourAsync();
            Assert.Equal(8, (await client.GetFromJsonAsync<LivingView>("/living"))!.Inventory.Single(line => line.Item == "grain").AvailableQuantity);
            await host.AdvanceHourAsync();
            var completed = (await client.GetFromJsonAsync<LivingView>("/living"))!;
            Assert.Null(completed.Job);
            Assert.Equal(12, completed.Inventory.Single(line => line.Item == "wood").AvailableQuantity);
        }
    }

    [PostgresFact]
    public async Task EnablingLivingDoesNotSilentlyReplaceAnExistingWorld()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var legacy = environment.CreateFactory())
        using (var client = legacy.CreateClient())
            await SignIn(client, "/accounts");
        var oldSnapshot = await environment.DumpWorldAsync();
        await using var living = environment.CreateFactory(useApplicationDefaults: true);
        var error = Record.Exception(() => living.CreateClient());
        Assert.Contains("explicit living-world reset", error?.ToString());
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
