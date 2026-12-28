using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using System.Text.RegularExpressions;
using MarketEra.Api.Admin;
using MarketEra.Admin.Api;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketEra.Api.Tests;

public sealed class AdminApiTests
{
    private const string AdminName = "EconomyOperator";
    private const string AdminPassword = "admin-test-password";
    private const string PlayerPassword = "player-test-password";
    private const string TokenField = "__RequestVerificationToken";
    private static readonly string PasswordHash = new PasswordHasher<string>().HashPassword(AdminName, AdminPassword);

    [PostgresTheory]
    [InlineData(null, false)]
    [InlineData(AdminName, false)]
    [InlineData(null, true)]
    public async Task EitherMissingCredentialMakesAdminUnavailable(string? username, bool hasHash)
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory, username, hasHash ? PasswordHash : null);
        using var client = CreateClient(factory);
        foreach (var path in new[] { "/admin", "/admin/login" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        using var login = await PostAsync(client, "/admin/login", null, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.NotFound, login.StatusCode);
    }

    [PostgresFact]
    public async Task AdminRoutingAndGameStaticFilesCoexist()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var web = Directory.CreateDirectory(Path.Combine(environment.Root, "web"));
        await File.WriteAllTextAsync(Path.Combine(web.FullName, "index.html"), "<html>game-home</html>");
        await File.WriteAllTextAsync(Path.Combine(web.FullName, "game.js"), "game asset");
        var reserved = Directory.CreateDirectory(Path.Combine(web.FullName, "admin"));
        await File.WriteAllTextAsync(Path.Combine(reserved.FullName, "index.html"), "must-not-serve");
        await using var baseFactory = environment.CreateFactory();
        await using var adminFactory = Configure(baseFactory);
        await using var factory = adminFactory.WithWebHostBuilder(builder => builder.UseWebRoot(web.FullName));
        using var client = CreateClient(factory);
        using var gameClient = factory.CreateGameClient(new());
        Assert.Contains("game-home", await gameClient.GetStringAsync("/"));
        Assert.Equal("game asset", await gameClient.GetStringAsync("/game.js"));
        using var login = await client.GetAsync("/admin/login");
        Assert.Contains("管理员登录", WebUtility.HtmlDecode(await login.Content.ReadAsStringAsync()));
        Assert.Contains("style-src 'self'", Assert.Single(login.Headers.GetValues("Content-Security-Policy")));
        using var style = await client.GetAsync("/admin/style.css");
        Assert.Equal("text/css", style.Content.Headers.ContentType?.MediaType);
        Assert.Contains("--blue:#1d4ed8", await style.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/does-not-exist")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await gameClient.GetAsync("/market")).StatusCode);
    }

    [PostgresFact]
    public async Task PromptedPasswordCanSignInWithoutCopyingAHash()
    {
        using var output = new StringWriter();
        var keys = new Queue<ConsoleKeyInfo>(AdminPassword.Select(character => new ConsoleKeyInfo(character, ConsoleKey.A, false, false, false)));
        keys.Enqueue(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        var hash = AdminPasswordCommand.ReadHash(AdminName, keys.Dequeue, output);
        Assert.Equal($"Admin password (hidden): {Environment.NewLine}", output.ToString());

        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory, AdminName, hash);
        using var client = CreateClient(factory);
        await SignInAsync(client);
    }

    [Fact]
    public void ConfiguredPasswordBecomesAHashAndDoesNotReplaceAnExistingHash()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = AdminName,
            ["Admin:Password"] = AdminPassword,
        }).Build();
        AdminPasswordCommand.ApplyConfiguredPassword(config);
        var hash = config["Admin:PasswordHash"];
        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.NotEqual(AdminPassword, hash);
        Assert.NotEqual(PasswordVerificationResult.Failed,
            new PasswordHasher<string>().VerifyHashedPassword(AdminName, hash, AdminPassword));

        var preserved = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = AdminName,
            ["Admin:PasswordHash"] = PasswordHash,
            ["Admin:Password"] = "different-password-value",
        }).Build();
        AdminPasswordCommand.ApplyConfiguredPassword(preserved);
        Assert.Equal(PasswordHash, preserved["Admin:PasswordHash"]);

        var tooShort = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = AdminName,
            ["Admin:Password"] = "short",
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => AdminPasswordCommand.ApplyConfiguredPassword(tooShort));
        Assert.Contains("12", error.Message);
    }

    [PostgresFact]
    public async Task AdminSignInAndMarketWorkWithoutAGameWebRoot()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var missingWebRoot = Path.Combine(environment.Root, "missing-web");
        await using var baseFactory = environment.CreateFactory();
        await using var adminFactory = Configure(baseFactory);
        await using var factory = adminFactory.WithWebHostBuilder(builder => builder.UseWebRoot(missingWebRoot));
        using var client = CreateClient(factory);
        using var gameClient = factory.CreateGameClient(new());
        using var home = await gameClient.GetAsync("/");
        Assert.Equal(HttpStatusCode.NotFound, home.StatusCode);
        using var market = await gameClient.GetAsync("/market");
        Assert.Equal(HttpStatusCode.OK, market.StatusCode);
        using var admin = await client.GetAsync("/admin");
        AssertRedirect(admin, "/admin/login");
        await SignInAsync(client);
        var page = await OpenEditorAsync(client);
        Assert.Contains("<table>", page);
        Assert.Contains("/admin/style.css", page);
        Assert.DoesNotContain("<textarea", page);
    }

    [PostgresFact]
    public async Task BotPagesAreAdminOnlyAndShowCurrentWorkAndRecordedHours()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var seed = TradingWorld.CreateCityWorld().Capture();
        var living = seed.Living!;
        living.Bots[0] = living.Bots[0] with
        {
            Job = new("grain", 5, 22, 24, 0, [], null, 0),
            BotProductionTarget = "ration",
            BotFunding = true,
        };
        living.Bots[1] = living.Bots[1] with { Job = new("ration", 1, 22, 24, 0, [], null, 0) };
        living.Bots[2] = living.Bots[2] with { Job = new("clothes", 1, 12, 24, 0, [], null, 240) };
        living.Bots[3] = living.Bots[3] with { Job = new("wood", 4, 23, 24, 0, [], null, 0) };
        await environment.SaveWorldAsync(new TradingSave(seed with { Hour = 23 }, []));
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        foreach (var path in new[] { "/admin/bots", "/admin/bots/history" })
        {
            using var denied = await client.GetAsync(path);
            AssertRedirect(denied, "/admin/login");
        }

        await SignInAsync(client);
        var current = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/bots"));
        Assert.Contains("160 台 · 4 台忙碌 · 156 台空闲", current);
        Assert.Contains("<th scope=\"row\">0</th><td>粮食 × 5</td><td>基础口粮</td><td>筹款中</td>", current);
        var emptyHistory = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/bots/history"));
        Assert.Contains("此页暂无已记录的机器人工作", emptyHistory);
        Assert.DoesNotContain("<svg", emptyHistory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/admin/bots/history?page=0")).StatusCode);

        await factory.Services.GetRequiredService<TradingHost>().AdvanceHourAsync();

        var history = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/bots/history"));
        Assert.Contains("<th scope=\"row\">第 1 天</th><td>1 / 24</td><td>4</td><td>156</td>", history);
        Assert.Contains("普通衣服 1；粮食 1；基础口粮 1；木料 1", history);
        Assert.Contains("<span>100%</span>", history);
        Assert.Contains("<span>0%</span>", history);
        Assert.Contains("共 160/3840 工时", history);
        Assert.Contains("""aria-label="第 1 天的工时占比" aria-describedby="bot-chart-day-0"></button>""", history);
        Assert.Contains("""id="bot-chart-day-0" role="tooltip">""", history);
        Assert.Contains("""采粮</dt><dd><strong>0.03%</strong> <small>1 工时</small></dd>""", history);
        Assert.Contains("""空闲</dt><dd><strong>4.06%</strong> <small>156 工时</small></dd>""", history);
        Assert.Contains(">1*</span>", history);
        Assert.Matches("""<rect class="bot-chart-idle" x="[^"]+" y="95\.833" width=""", history);
        foreach (var category in new[] { "grain", "ration", "clothes", "other", "idle" })
            Assert.Contains($"<rect class=\"bot-chart-{category}\"", history);
    }

    [PostgresFact]
    public async Task PopulationMixRejectsABadRatioAndLeavesTheCurrentCycleAlone()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        seed = seed with
        {
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new("ration", 3_200)] } }],
            Living = seed.Living! with { City = seed.Living.City! with { RationsNeeded = 40, ClothesNeeded = 12 } },
        };
        await environment.SaveWorldAsync(new TradingSave(seed, []));
        await using var factory = environment.CreateFactory();
        var host = factory.Services.GetRequiredService<TradingHost>();
        await host.InitializeAsync();
        var before = (await host.GetCityOverviewAsync())!;
        await Assert.ThrowsAsync<TradingException>(() => host.ApplyPopulationMixAsync(new PopulationMixCommand("80", "1.23456")));
        var rejected = (await host.GetCityOverviewAsync())!;
        Assert.Equal((before.Population, before.BotTarget, 40), (rejected.Population, rejected.BotTarget,
            rejected.Warehouse.Single(stock => stock.Item == "ration").PendingDemand));
        Assert.Equal(160, (await host.GetBotWorkNowAsync()).Bots.Count(bot => !bot.Dormant));

        var saved = await host.ApplyPopulationMixAsync(new PopulationMixCommand("80", "1"));
        Assert.Equal((160, 80, "1", 80, 80, 40, 1_600), (saved.Population, saved.BotTarget, saved.ResidentRatio,
            saved.ActiveBots, saved.DormantBots, saved.Warehouse.Single(stock => stock.Item == "ration").PendingDemand,
            saved.Warehouse.Single(stock => stock.Item == "ration").Quantity));

        await host.AdvanceHourAsync();
        var (_, days) = await host.GetBotWorkHistoryAsync(1);
        var day = Assert.Single(days, item => item.HoursObserved > 0);
        Assert.Equal(80, day.IdleHours + day.WorkHours.Values.Sum());
    }

    [PostgresFact]
    public async Task AdminCanReplaceCityStockAndReadTheAdjustmentAfterRestart()
    {
        const string cityId = "00000000-0000-0000-0000-000000000001";
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var baseFactory = environment.CreateFactory();
        var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        await SignInAsync(client);
        var csrf = await CsrfAsync(client);
        var expectedAt = baseFactory.Time.GetUtcNow();
        using var saved = await client.SendAsync(StockRequest(csrf, $$"""
            {"cityId":"{{cityId}}","operator":"forged","items":[{"item":"ration","quantity":10},{"item":"clothes","quantity":0}]}
            """));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var overview = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(160, overview.GetProperty("population").GetInt32());
        Assert.Equal(7, overview.GetProperty("warehouse").GetArrayLength());
        Assert.Equal(10, Quantity(overview, "ration"));
        Assert.Equal(0, Quantity(overview, "clothes"));
        Assert.Equal(cityId, overview.GetProperty("cityId").GetString());

        var listed = await (await client.GetAsync("/admin/api/v1/city")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(10, Quantity(listed, "ration"));
        Assert.Equal(0, Quantity(listed, "clothes"));
        Assert.Equal(7, listed.GetProperty("warehouse").GetArrayLength());
        Assert.Equal(cityId, listed.GetProperty("cityId").GetString());
        var adjustments = await (await client.GetAsync("/admin/api/v1/city/stock-adjustments?page=1")).Content.ReadFromJsonAsync<JsonElement>();
        var rows = adjustments.GetProperty("adjustments").EnumerateArray().ToArray();
        Assert.Equal(2, rows.Length);
        Assert.All(rows, row =>
        {
            Assert.Equal(AdminName, row.GetProperty("operator").GetString());
            Assert.Equal(cityId, row.GetProperty("cityId").GetString());
            Assert.Equal(0, row.GetProperty("beforeQuantity").GetInt32());
            Assert.Equal(expectedAt, row.GetProperty("at").GetDateTimeOffset());
        });
        Assert.Contains(rows, row => row.GetProperty("item").GetString() == "ration" && row.GetProperty("afterQuantity").GetInt32() == 10);
        Assert.Contains(rows, row => row.GetProperty("item").GetString() == "clothes" && row.GetProperty("afterQuantity").GetInt32() == 0);

        await factory.DisposeAsync();
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var host = restarted.Services.GetRequiredService<TradingHost>();
        await host.InitializeAsync();
        var restored = (await host.GetCityOverviewAsync())!;
        Assert.Equal((10, 0, 7), (
            restored.Warehouse.Single(stock => stock.Item == "ration").Quantity,
            restored.Warehouse.Single(stock => stock.Item == "clothes").Quantity,
            restored.Warehouse.Length));
        var restoredRows = await host.GetCityStockAdjustmentsAsync(1);
        Assert.Contains(restoredRows, row => row.Operator == AdminName && row.CityId == cityId && row.Item == "ration" &&
            row.BeforeQuantity == 0 && row.AfterQuantity == 10 && row.At == expectedAt);

        using var again = CreateClient(restarted);
        await SignInAsync(again);
        var againToken = await CsrfAsync(again);
        using var updated = await again.SendAsync(StockRequest(againToken,
            $$"""{"cityId":"{{cityId.ToUpperInvariant()}}","items":[{"item":"ration","quantity":4}]}"""));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(4, Quantity(await (await again.GetAsync("/admin/api/v1/city")).Content.ReadFromJsonAsync<JsonElement>(), "ration"));
        var changed = Assert.Single(await host.GetCityStockAdjustmentsAsync(1), row => row.Item == "ration" && row.AfterQuantity == 4);
        Assert.Equal((AdminName, 10, cityId), (changed.Operator, changed.BeforeQuantity, changed.CityId));

        var beforeFailure = await host.GetCityStockAdjustmentsAsync(1);
        foreach (var body in new[]
                 {
                     $$"""{"cityId":"00000000-0000-0000-0000-000000000002","items":[{"item":"ration","quantity":9}]}""",
                     $$"""{"cityId":"{{cityId}}","items":[{"item":"ration","quantity":99},{"item":"grain","quantity":1}]}""",
                     $$"""{"cityId":"{{cityId}}","items":[{"item":"ration","quantity":-1}]}""",
                     $$"""{"cityId":"{{cityId}}","items":[{"item":"ration","quantity":1.5}]}""",
                     $$"""{"cityId":"{{cityId}}","items":[{"item":"ration"}]}""",
                     $$"""{"cityId":"{{cityId}}","items":[]}""",
                     $$"""{"cityId":"{{cityId}}","items":[{"item":"ration","quantity":1},{"item":"ration","quantity":2}]}""",
                 })
        {
            using var rejected = await again.SendAsync(StockRequest(await CsrfAsync(again), body));
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Equal("invalid_input", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        }
        var afterFailure = (await host.GetCityOverviewAsync())!;
        Assert.Equal(4, afterFailure.Warehouse.Single(stock => stock.Item == "ration").Quantity);
        Assert.Equal(0, afterFailure.Warehouse.Single(stock => stock.Item == "clothes").Quantity);
        Assert.Equal(beforeFailure.Select(row => (row.Item, row.BeforeQuantity, row.AfterQuantity, row.At)),
            (await host.GetCityStockAdjustmentsAsync(1)).Select(row => (row.Item, row.BeforeQuantity, row.AfterQuantity, row.At)));

        using var unauthenticated = CreateClient(restarted);
        Assert.Equal(HttpStatusCode.Unauthorized, (await unauthenticated.PostAsJsonAsync("/admin/api/v1/city/stock", new { cityId, items = new[] { new { item = "ration", quantity = 1 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await unauthenticated.GetAsync("/admin/api/v1/city/stock-adjustments")).StatusCode);
        using var forgedToken = await again.SendAsync(StockRequest("not-a-token",
            $$"""{"cityId":"{{cityId}}","items":[{"item":"jewelry","quantity":3}]}"""));
        Assert.Equal(HttpStatusCode.BadRequest, forgedToken.StatusCode);
        Assert.Equal("invalid_antiforgery_token", (await forgedToken.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        using var gameClient = restarted.CreateGameClient(new());
        using var account = await gameClient.PostAsJsonAsync("/accounts", new { username = "stock-bearer", password = PlayerPassword });
        Assert.Equal(HttpStatusCode.Created, account.StatusCode);
        var playerToken = (await account.Content.ReadFromJsonAsync<JsonObject>())!["token"]!.GetValue<string>();
        using var bearer = CreateClient(restarted);
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync("/admin/api/v1/city/stock", new { cityId, items = new[] { new { item = "ration", quantity = 1 } } })).StatusCode);
        Assert.Equal(4, (await host.GetCityOverviewAsync())!.Warehouse.Single(stock => stock.Item == "ration").Quantity);

        using var publicGame = restarted.CreateGameClient(new() { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.NotFound, (await publicGame.PostAsJsonAsync("/internal/admin/v1/city/stock",
            new { cityId, @operator = "night-clerk", items = new[] { new { item = "jewelry", quantity = 6 } } })).StatusCode);
        Assert.Equal(0, (await host.GetCityOverviewAsync())!.Warehouse.Single(stock => stock.Item == "jewelry").Quantity);

        var internalPort = restarted.Services.GetRequiredService<IConfiguration>().GetValue<int>("InternalApi:Port");
        using var internalClient = new HttpClient(restarted.Game.Server.CreateHandler(context =>
        {
            context.Connection.LocalPort = internalPort;
            context.Connection.RemoteIpAddress = IPAddress.Parse("172.30.0.3");
        })) { BaseAddress = new Uri($"http://game-api:{internalPort}") };
        var beforeInternal = await host.GetCityStockAdjustmentsAsync(1);
        using var missingOperator = await internalClient.PostAsJsonAsync("/internal/admin/v1/city/stock",
            new { cityId, items = new[] { new { item = "jewelry", quantity = 6 } } });
        Assert.Equal(HttpStatusCode.BadRequest, missingOperator.StatusCode);
        Assert.Equal(beforeInternal.Length, (await host.GetCityStockAdjustmentsAsync(1)).Length);
        using var internalWrite = await internalClient.PostAsJsonAsync("/internal/admin/v1/city/stock",
            new { cityId, @operator = "night-clerk", items = new[] { new { item = "jewelry", quantity = 6 } } });
        Assert.Equal(HttpStatusCode.OK, internalWrite.StatusCode);
        Assert.Equal(6, (await host.GetCityOverviewAsync())!.Warehouse.Single(stock => stock.Item == "jewelry").Quantity);
        Assert.Contains(await host.GetCityStockAdjustmentsAsync(1), row => row.Operator == "night-clerk" && row.Item == "jewelry" &&
            row.BeforeQuantity == 0 && row.AfterQuantity == 6);
    }

    private static async Task<string> CsrfAsync(HttpClient client)
    {
        var body = await (await client.GetAsync("/admin/api/v1/csrf")).Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("requestToken").GetString()!;
    }

    private static HttpRequestMessage StockRequest(string token, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/admin/api/v1/city/stock")
        {
            Content = JsonContent.Create(JsonSerializer.Deserialize<JsonElement>(json)),
        };
        request.Headers.TryAddWithoutValidation("RequestVerificationToken", token);
        return request;
    }

    private static int Quantity(JsonElement overview, string item) =>
        overview.GetProperty("warehouse").EnumerateArray().Single(stock => stock.GetProperty("item").GetString() == item)
            .GetProperty("quantity").GetInt32();

    [PostgresFact]
    public async Task CityPageIsAdminOnlyAndShowsResidentsAndWarehouseStock()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        await environment.SaveWorldAsync(new TradingSave(seed with
        {
            Hour = 71,
            Players = [buyer with { Portfolio = buyer.Portfolio with
            {
                Holdings = [new("ration", 3_200), new("clothes", 240)],
            } }],
            Living = seed.Living! with
            {
                City = seed.Living.City! with { RationsNeeded = 40, ClothesNeeded = 120 },
            },
        }, []));
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        using var denied = await client.GetAsync("/admin/city");
        AssertRedirect(denied, "/admin/login");
        using var historyDenied = await client.GetAsync("/admin/city/history");
        AssertRedirect(historyDenied, "/admin/login");

        await SignInAsync(client);
        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/city"));
        Assert.Contains("160 人", page);
        Assert.Contains("第 3 天 23:00", page);
        Assert.Contains("基础口粮", page);
        Assert.Contains(">3200</td>", page);
        Assert.Contains(">20.0 天</td>", page);
        Assert.Contains(">4800</td>", page);
        Assert.Contains("普通衣服", page);
        Assert.Contains(">240</td>", page);
        Assert.Contains(">15.0 天</td>", page);
        Assert.Contains(">480</td>", page);
        Assert.Contains(">补货中</td>", page);
        Assert.Contains("本轮未满足需求不会滚入下一轮", page);
        Assert.Contains("""href="/admin/city/history">查看城市历史""", page);
        using var empty = await client.GetAsync("/admin/city/history");
        Assert.True(empty.Headers.CacheControl?.NoStore);
        Assert.Contains("暂无城市历史记录", WebUtility.HtmlDecode(await empty.Content.ReadAsStringAsync()));
        using var invalid = await client.GetAsync("/admin/city/history?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        await factory.Services.GetRequiredService<TradingHost>().AdvanceHourAsync();
        var history = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/city/history"));
        Assert.Matches("""<th scope="row">第 3 天</th><td>160</td>\s*<td>—</td><td>—</td><td>3200</td>\s*<td>—</td><td>—</td><td>240</td>""", history);
    }

    [Fact]
    public void CityHistoryRendersEachGoodsFlowsAndClosingStock()
    {
        var tokens = new AntiforgeryTokenSet("token", "cookie", "name", "header");
        var page = Assert.IsType<ContentHttpResult>(EconomyAdminPages.CityHistory(tokens, LivingRules.Default,
            [new(0, 160, 40, 0, 200, 160, 0, 3)], 1));
        var history = WebUtility.HtmlDecode(page.ResponseContent);
        Assert.Contains("当日入库", history);
        Assert.Contains("当日出库", history);
        Assert.Contains("日末结余", history);
        Assert.Contains("高级口粮", history);
        Assert.Contains("精致家具", history);
        Assert.Matches("""<td>200</td><td>160</td><td>40</td>\s*<td>—</td><td>—</td><td>—</td>\s*<td>0</td><td>3</td><td>0</td>""", history);
    }

    [Fact]
    public void CityPageRendersStockAndUnavailableState()
    {
        var tokens = new AntiforgeryTokenSet("token", "cookie", "name", "header");
        var overview = new TradingCityOverview(49, 160,
        [
            new("ration", 3_200, 160m, 40, 4_800),
            new("fine-ration", 0, 16m, 0, 480),
            new("clothes", 0, 16m, 160, 480),
            new("fine-clothes", 0, 1.6m, 0, 48),
            new("jewelry", 0, 1.6m, 0, 48),
            new("decoration", 0, 0.16m, 0, 5),
            new("fine-furnishing", 0, 0.16m, 0, 5),
        ]);
        var page = Assert.IsType<ContentHttpResult>(EconomyAdminPages.City(tokens, LivingRules.Default, overview));
        var content = WebUtility.HtmlDecode(page.ResponseContent);
        Assert.Contains("基础口粮", content);
        Assert.Contains(">3200</td>", content);
        Assert.Contains(">4800</td>", content);
        Assert.Contains(">补货中</td>", content);
        Assert.Contains("普通衣服", content);
        Assert.Contains(">库存告急</td>", content);

        var unavailable = Assert.IsType<ContentHttpResult>(EconomyAdminPages.City(tokens, LivingRules.Default, null));
        Assert.Contains("当前世界未启用城市", WebUtility.HtmlDecode(unavailable.ResponseContent));
    }

    [Fact]
    public void BotChartUsesEachDaysObservedPopulationForFullDayCapacity()
    {
        var tokens = new AntiforgeryTokenSet("token", "cookie", "name", "header");
        var page = Assert.IsType<ContentHttpResult>(EconomyAdminPages.BotHistory(tokens, LivingRules.Default,
            [new(1, 24, 4_320, new() { ["grain"] = 480 }), new(0, 6, 480, new() { ["grain"] = 480 })], 1));
        var history = WebUtility.HtmlDecode(page.ResponseContent);

        Assert.Contains("记录 6/24 小时，共 960/3840 工时", history);
        Assert.Contains("""采粮</dt><dd><strong>12.5%</strong> <small>480 工时</small></dd>""", history);
        Assert.Contains("记录 24/24 小时，共 4800/4800 工时", history);
        Assert.Contains("""采粮</dt><dd><strong>10%</strong> <small>480 工时</small></dd>""", history);
        Assert.Contains("""做衣服</dt><dd><strong>0%</strong> <small>0 工时</small></dd>""", history);
        Assert.Matches("""<rect class="bot-chart-idle" x="[^"]+" y="75" width="[^"]+" height="12\.5"/>""", history);
        Assert.Matches("""<rect class="bot-chart-idle" x="[^"]+" y="0" width="[^"]+" height="90"/>""", history);
    }

    [PostgresFact]
    public async Task PlayerCredentialsAndBearerTokenDoNotGrantAdminAccessOrViceVersa()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        using var gameClient = factory.CreateGameClient(new());
        using var account = await gameClient.PostAsJsonAsync("/accounts", new { username = AdminName, password = PlayerPassword });
        Assert.Equal(HttpStatusCode.Created, account.StatusCode);
        var playerToken = (await account.Content.ReadFromJsonAsync<JsonObject>())!["token"]!.GetValue<string>();
        gameClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        using var playerSession = await gameClient.GetAsync("/session");
        Assert.Equal(HttpStatusCode.OK, playerSession.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        using var denied = await client.GetAsync("/admin");
        AssertRedirect(denied, "/admin/login");

        var token = await GetLoginTokenAsync(client);
        using var rejected = await PostAsync(client, "/admin/login", token, ("username", AdminName), ("password", PlayerPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Contains("Invalid admin credentials.", await rejected.Content.ReadAsStringAsync());
        using var login = await PostAsync(client, "/admin/login", token, ("username", AdminName), ("password", AdminPassword));
        AssertRedirect(login, "/admin");
        var cookie = AssertSecureCookie(login, "__Secure-MarketEra.Admin");
        client.DefaultRequestHeaders.Authorization = null;
        gameClient.DefaultRequestHeaders.Authorization = null;
        using var gameRequest = new HttpRequestMessage(HttpMethod.Get, "/session");
        gameRequest.Headers.TryAddWithoutValidation("Cookie", cookie.Split(';')[0]);
        using var notAPlayer = await gameClient.SendAsync(gameRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, notAPlayer.StatusCode);

        using var admin = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        var configuration = factory.AdminServices.GetRequiredService<IConfiguration>();
        configuration["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(AdminName, "rotated-test-password");
        using var revoked = await client.GetAsync("/admin");
        AssertRedirect(revoked, "/admin/login");
        configuration["Admin:PasswordHash"] = null;
        using var disabled = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
    }

    [PostgresFact]
    public async Task LoginSaveAndLogoutRequireAntiforgeryAndUnknownAdminRoutesReturnNotFound()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        using var insecureClient = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var insecure = await insecureClient.GetAsync("/admin/login");
        Assert.Equal(HttpStatusCode.NotFound, insecure.StatusCode);
        var anonymousToken = await GetLoginTokenAsync(client);
        using var missing = await PostAsync(client, "/admin/login", null, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var mismatched = await PostAsync(otherClient, "/admin/login", anonymousToken, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);
        using var stillSignedOut = await client.GetAsync("/admin");
        AssertRedirect(stillSignedOut, "/admin/login");
        await SignInAsync(client);

        using var wrongIdentity = await PostAsync(client, "/admin/economy", anonymousToken, ("rules", "{}"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongIdentity.StatusCode);
        using var noSaveToken = await PostAsync(client, "/admin/economy", null, ("rules", "{}"));
        Assert.Equal(HttpStatusCode.BadRequest, noSaveToken.StatusCode);
        using var noLogoutToken = await PostAsync(client, "/admin/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, noLogoutToken.StatusCode);
        using var open = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        using var logout = await PostAsync(client, "/admin/logout", ExtractToken(await open.Content.ReadAsStringAsync()));
        AssertRedirect(logout, "/admin/login");
        using var signedOut = await client.GetAsync("/admin");
        AssertRedirect(signedOut, "/admin/login");
        foreach (var path in new[] { "/admin/unknown", "/admin/nested/unknown.html" })
        {
            using var unknown = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }

    [PostgresFact]
    public async Task RecipeInputsAreGroupedByProductAndCanBeAddedEditedAndDeletedSafely()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var host = factory.Services.GetRequiredService<TradingHost>();
            var initial = (await host.GetLivingRulesAsync())!;
            await host.UpdateLivingRulesAsync(initial with
            {
                Catalog = [.. initial.Catalog, new("no-recipe", "<未配置>", LivingItemKind.Commodity, 100),
                    new("no-input", "无耗材商品", LivingItemKind.Commodity, 100)],
                Recipes = [.. initial.Recipes.Select(recipe => recipe.Item switch
                {
                    "clothes" => recipe with { Inputs = [new("cloth", 2)] },
                    "fine-clothes" => recipe with { Inputs = [new("cloth", 5), new("iron", 1)] },
                    "jewelry" => recipe with { Inputs = [new("iron", 3), new("cloth", 1)] },
                    _ => recipe,
                }), new("no-input", 1, 1, 0, [])],
            });
            var page = await client.GetStringAsync("/admin?table=inputs");
            Assert.Contains("&lt;", page);
            Assert.DoesNotContain("<未配置>", page);
            var decoded = WebUtility.HtmlDecode(page);
            var clothesGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>普通衣服 · clothes</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.True(clothesGroup.Success);
            Assert.Contains("布匹 · cloth", clothesGroup.Value);
            Assert.DoesNotContain("粮食 · grain", clothesGroup.Value);
            Assert.Contains("/admin?table=inputs&parent=clothes&new=1", clothesGroup.Value);
            Assert.Contains("/admin?table=inputs&key=cloth&parent=clothes&delete=1", clothesGroup.Value);
            var rawGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>粮食 · grain</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("基础原料生产不允许耗材", rawGroup.Value);
            var emptyGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3><未配置> · no-recipe</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("暂无生产配方", emptyGroup.Value);
            var noInputGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>无耗材商品 · no-input</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("暂无耗材", noInputGroup.Value);
            Assert.Contains("/admin?table=inputs&parent=no-input&new=1", noInputGroup.Value);
            using var invalidParent = await client.GetAsync("/admin?table=inputs&parent=no-recipe&new=1");
            Assert.Equal(HttpStatusCode.NotFound, invalidParent.StatusCode);

            var token = ExtractToken(page);
            var addPage = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs&parent=clothes&new=1"));
            Assert.Contains("普通衣服 · clothes", addPage);
            Assert.Contains("readonly", addPage);
            using var add = await PostAsync(client, "/admin/economy?table=inputs&parent=clothes&new=1", token,
                ("recipe", "fine-clothes"), ("item", "wood"), ("quantity", "3"));
            AssertRedirect(add, "/admin?table=inputs&saved=1");
            var updated = (await host.GetLivingRulesAsync())!;
            Assert.Contains(updated.Recipes.Single(r => r.Item == "clothes").Inputs, input => input == new LivingIngredient("wood", 3));
            Assert.DoesNotContain(updated.Recipes.Single(r => r.Item == "fine-clothes").Inputs, input => input.Item == "wood");
            using var edit = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("quantity", "5"));
            AssertRedirect(edit, "/admin?table=inputs&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs,
                input => input == new LivingIngredient("wood", 5));
            using var duplicate = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("item", "cloth"), ("quantity", "5"));
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            using var replace = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("item", "iron"), ("quantity", "5"));
            AssertRedirect(replace, "/admin?table=inputs&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs,
                input => input == new LivingIngredient("iron", 5));

            const string remove = "/admin/economy?table=inputs&key=iron&parent=clothes&delete=1";
            using var missingToken = await PostAsync(client, remove, null);
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
            var confirmation = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs&key=iron&parent=clothes&delete=1"));
            Assert.Contains("确认删除耗材", confirmation);
            Assert.Contains("普通衣服", confirmation);
            Assert.Contains("铁料", confirmation);
            using var delete = await PostAsync(client, remove, token);
            AssertRedirect(delete, "/admin?table=inputs&saved=1");
            using var duplicateDelete = await PostAsync(client, remove, token);
            Assert.Equal(HttpStatusCode.BadRequest, duplicateDelete.StatusCode);
            Assert.DoesNotContain((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs, input => input.Item == "iron");

            using var rawAdd = await PostAsync(client, "/admin/economy?table=inputs&parent=grain&new=1", token, ("item", "wood"), ("quantity", "1"));
            Assert.Equal(HttpStatusCode.BadRequest, rawAdd.StatusCode);
            using var removeLuxury = await PostAsync(client, "/admin/economy?table=inputs&key=iron&parent=jewelry&delete=1", token);
            AssertRedirect(removeLuxury, "/admin?table=inputs&saved=1");
            using var lastLuxury = await PostAsync(client, "/admin/economy?table=inputs&key=cloth&parent=jewelry&delete=1", token);
            Assert.Equal(HttpStatusCode.BadRequest, lastLuxury.StatusCode);
            Assert.Contains("role=\"alert\"", await lastLuxury.Content.ReadAsStringAsync());
            Assert.Equal(new LivingIngredient("cloth", 1), Assert.Single((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "jewelry").Inputs));
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var restored = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal(new LivingIngredient("cloth", 2), Assert.Single(restored.Recipes.Single(r => r.Item == "clothes").Inputs));
        Assert.Equal(new LivingIngredient("cloth", 1), Assert.Single(restored.Recipes.Single(r => r.Item == "jewelry").Inputs));
    }

    [PostgresFact]
    public async Task RemovingAnIngredientDoesNotChangeAnAlreadyStartedJob()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        await SignInAsync(client);
        var host = factory.Services.GetRequiredService<TradingHost>();
        var rules = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(rules with { Recipes = rules.Recipes.Select(recipe => recipe.Item == "clothes"
            ? new LivingRecipe("clothes", 1, 1, 1_000, [new("cloth", 2)]) : recipe).ToArray() });
        var player = await host.RegisterAsync("RecipeWorker", PlayerPassword);
        await host.ActLivingAsync(player.Token, "produce", "cloth", null, 1, null);
        await host.AdvanceHourAsync();
        var started = await host.ActLivingAsync(player.Token, "craft", "clothes", null, 1, null);
        Assert.Equal("cloth", Assert.Single(started.Job!.Inputs).Item);
        var token = ExtractToken(await client.GetStringAsync("/admin?table=inputs"));
        using var delete = await PostAsync(client, "/admin/economy?table=inputs&key=cloth&parent=clothes&delete=1", token);
        AssertRedirect(delete, "/admin?table=inputs&saved=1");
        Assert.Empty((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs);
        Assert.Equal("cloth", Assert.Single((await host.GetLivingAsync(player.Token)).Job!.Inputs).Item);
        await host.AdvanceHourAsync();
        Assert.Contains((await host.GetLivingAsync(player.Token)).Batches,
            batch => batch.Item == "clothes" && batch.Inputs.Any(input => input.Item == "cloth"));
    }

    [PostgresFact]
    public async Task ProductLinksAllowEditingRawAndManufacturingBatchTimesAndAmounts()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var catalog = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=catalog"));
            Assert.Contains("/admin?table=recipes&key=grain", catalog);
            Assert.Contains("/admin?table=recipes&key=clothes", catalog);
            var inputs = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs"));
            Assert.Contains("/admin?table=recipes&key=grain", inputs);
            Assert.Contains("每批 5，耗时 1 游戏小时", inputs);
            var token = ExtractToken(await client.GetStringAsync("/admin?table=recipes&key=grain"));
            using var raw = await PostAsync(client, "/admin/economy?table=recipes&key=grain", token,
                ("output", "8"), ("hours", "2"), ("fee", "0"), ("tool", ""));
            AssertRedirect(raw, "/admin?table=recipes&saved=1");
            using var manufactured = await PostAsync(client, "/admin/economy?table=recipes&key=clothes", token,
                ("output", "2"), ("hours", "3"), ("fee", "1000"), ("tool", "work-tool"), ("toolHours", "120"));
            AssertRedirect(manufactured, "/admin?table=recipes&saved=1");
            inputs = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs"));
            Assert.Contains("每批 8，耗时 2 游戏小时", inputs);
            Assert.Contains("每批 2，耗时 3 游戏小时", inputs);
            var host = factory.Services.GetRequiredService<TradingHost>();
            var player = await host.RegisterAsync("BatchWorker", PlayerPassword);
            var started = await host.ActLivingAsync(player.Token, "produce", "grain", null, 1, null);
            Assert.Equal(8, started.Job!.Quantity);
            Assert.Equal(started.Hour + 2, started.Job.CompletesHour);
            await host.AdvanceHourAsync();
            Assert.DoesNotContain((await host.GetLivingAsync(player.Token)).Batches, batch => batch.Item == "grain");
            await host.AdvanceHourAsync();
            Assert.Contains((await host.GetLivingAsync(player.Token)).Batches, batch => batch.Item == "grain" && batch.Quantity == 8);
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var rules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal((8, 2), (rules.Recipes.Single(r => r.Item == "grain").Quantity, rules.Recipes.Single(r => r.Item == "grain").Hours));
        var clothes = rules.Recipes.Single(r => r.Item == "clothes");
        Assert.Equal((2, 3, "work-tool", (int?)120), (clothes.Quantity, clothes.Hours, clothes.Tool, clothes.ToolHours));
    }

    [PostgresFact]
    public async Task FreshCityAdminCannotEnableHousingOrAddMoreUniqueToolKinds()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            using var housingPage = await client.GetAsync("/admin?table=housing&new=1");
            Assert.Equal(HttpStatusCode.NotFound, housingPage.StatusCode);
            var form = await client.GetStringAsync("/admin?table=catalog&new=1");
            Assert.DoesNotContain("value=\"Housing\"", form);
            Assert.DoesNotContain("value=\"Tool\"", form);
            var token = ExtractToken(form);
            using var create = await PostAsync(client, "/admin/economy?table=catalog&new=1", token,
                ("item", "loft"), ("name", "阁楼"), ("kind", "Housing"), ("price", "1000"),
                ("durability", "2400"), ("tier", "1"), ("withRecipe", "1"),
                ("output", "1"), ("hours", "6"), ("fee", "0"), ("tool", ""),
                ("ingredient", "grain"), ("inputQuantity", "2"));
            Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
            using var addTool = await PostAsync(client, "/admin/economy?table=catalog&new=1", token,
                ("item", "test-tool"), ("name", "Test tool"), ("kind", "Tool"), ("price", "1000"),
                ("durability", "100"), ("tier", "0"), ("withRecipe", "1"),
                ("output", "1"), ("hours", "6"), ("fee", "0"), ("tool", ""),
                ("ingredient", "grain"), ("inputQuantity", "2"));
            Assert.Equal(HttpStatusCode.BadRequest, addTool.StatusCode);
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var rules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Null(rules.Housing);
        Assert.Equal(new[] { "farm-tool", "work-tool" },
            rules.Catalog.Where(item => item.Kind == LivingItemKind.Tool).Select(item => item.Id));
    }

    [PostgresFact]
    public async Task IndividualRecordsCanBeEditedAndAddedAndSurviveRestart()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var world = new TradingWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(100_000, 1_000_000) }).Capture();
        await environment.SaveWorldAsync(new TradingSave(world, []));
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var page = await OpenEditorAsync(client);
            var token = ExtractToken(page);
            var host = factory.Services.GetRequiredService<TradingHost>();
            Assert.DoesNotContain("用餐预算", page);
            var recipesPage = await client.GetStringAsync("/admin?table=recipes&key=ration");
            Assert.DoesNotContain("name=\"minimumSkill\"", recipesPage);

            using var housing = await PostAsync(client, "/admin/economy?table=housing&key=housing", token, ("month", "31"));
            AssertRedirect(housing, "/admin?table=housing&saved=1");
            using var plan = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=house-plain", token,
                ("item", "wood"), ("quantity", "111"));
            AssertRedirect(plan, "/admin?table=inputs&saved=1");

            const string catalog = "/admin/economy?table=catalog&new=1";
            using var invalidLuxury = await PostAsync(client, catalog, token, ("item", "display-case"), ("name", "Display case"),
                ("kind", "Luxury"), ("price", "700"), ("durability", "0"), ("tier", "0"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidLuxury.StatusCode);
            Assert.DoesNotContain((await host.GetLivingRulesAsync())!.Catalog, i => i.Id == "display-case");
            using var addLuxury = await PostAsync(client, catalog, token, ("item", "display-case"), ("name", "Display case"),
                ("kind", "Luxury"), ("price", "700"), ("durability", "0"), ("tier", "0"), ("output", "1"), ("hours", "2"), ("fee", "10"),
                ("tool", ""), ("ingredient", "wood"), ("inputQuantity", "2"));
            AssertRedirect(addLuxury, "/admin?table=catalog&saved=1");
            using var add = await PostAsync(client, catalog, token, ("item", "test-token"), ("name", "<script>Test</script>"),
                ("kind", "Commodity"), ("price", "100"), ("durability", "0"), ("tier", "0"));
            AssertRedirect(add, "/admin?table=catalog&saved=1");
            var listing = await client.GetStringAsync("/admin?table=catalog");
            Assert.Contains("&lt;script&gt;Test&lt;/script&gt;", listing);
            Assert.DoesNotContain("<script>", listing);
            using var edit = await PostAsync(client, "/admin/economy?table=catalog&key=test-token", token,
                ("name", "Test token"), ("kind", "Raw"), ("price", "125"), ("durability", "0"));
            AssertRedirect(edit, "/admin?table=catalog&saved=1");

            using var recipe = await PostAsync(client, "/admin/economy?table=recipes&new=1", token, ("item", "test-token"),
                ("output", "2"), ("hours", "1"), ("fee", "0"), ("tool", ""), ("ingredient", ""));
            AssertRedirect(recipe, "/admin?table=recipes&saved=1");
            using var recipeEdit = await PostAsync(client, "/admin/economy?table=recipes&key=test-token", token,
                ("output", "4"), ("hours", "1"), ("fee", "0"), ("tool", ""));
            AssertRedirect(recipeEdit, "/admin?table=recipes&saved=1");
            const string inputs = "/admin/economy?table=inputs&new=1";
            using var unknownInput = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "missing"), ("quantity", "2"));
            Assert.Equal(HttpStatusCode.BadRequest, unknownInput.StatusCode);
            using var input = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "grain"), ("quantity", "2"));
            AssertRedirect(input, "/admin?table=inputs&saved=1");
            using var duplicate = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "grain"), ("quantity", "8"));
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            using var inputEdit = await PostAsync(client, "/admin/economy?table=inputs&key=grain&parent=test-token", token, ("quantity", "3"));
            AssertRedirect(inputEdit, "/admin?table=inputs&saved=1");
        }

        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        using var afterRestart = CreateClient(restarted);
        await SignInAsync(afterRestart);
        Assert.Contains("Test token", await afterRestart.GetStringAsync("/admin?table=catalog"));
        var restartedRules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal(31, restartedRules.Housing!.DaysPerMonth);
        Assert.Equal(111, restartedRules.Recipes.Single(recipe => recipe.Item == "house-plain").Inputs.Single(input => input.Item == "wood").Quantity);
        Assert.Equal(LivingItemKind.Commodity, Assert.Single(restartedRules.Catalog, i => i.Id == "test-token").Kind);
        var addedRecipe = Assert.Single(restartedRules.Recipes, r => r.Item == "test-token");
        Assert.Equal(4, addedRecipe.Quantity);
        Assert.Equal(new LivingIngredient("grain", 3), Assert.Single(addedRecipe.Inputs));
        Assert.Equal(new LivingIngredient("wood", 2), Assert.Single(Assert.Single(restartedRules.Recipes, r => r.Item == "display-case").Inputs));
    }

    private static SplitAdminFactory Configure(WebApplicationFactory<Program> factory,
        string? username, string? hash) => new(factory, username, hash);

    private static SplitAdminFactory Configure(WebApplicationFactory<Program> factory) =>
        Configure(factory, AdminName, PasswordHash);

    private static HttpClient CreateClient(SplitAdminFactory factory) => factory.Admin.CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    private static async Task SignInAsync(HttpClient client)
    {
        using var response = await PostAsync(client, "/admin/login", await GetLoginTokenAsync(client),
            ("username", AdminName), ("password", AdminPassword));
        AssertRedirect(response, "/admin");
    }

    private sealed class SplitAdminFactory(WebApplicationFactory<Program> game, string? username, string? hash) : IAsyncDisposable
    {
        public WebApplicationFactory<Program> Game { get; } = game;
        public WebApplicationFactory<AdminProgram> Admin { get; } = new WebApplicationFactory<AdminProgram>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Admin:Username"] = username,
                        ["Admin:PasswordHash"] = hash,
                        ["InternalApi:BaseUrl"] = "http://127.0.0.1:5101",
                    });
                    config.AddNullSerilogSinks();
                });
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IAdminGameClient>();
                    services.AddSingleton<IAdminGameClient>(new DirectGameClient(game));
                });
            });
        public IServiceProvider Services => Game.Services;
        public IServiceProvider AdminServices => Admin.Services;
        public SplitAdminFactory WithWebHostBuilder(Action<IWebHostBuilder> configure) =>
            new(Game.WithWebHostBuilder(configure), username, hash);
        public HttpClient CreateClient(WebApplicationFactoryClientOptions options) => Admin.CreateClient(options);
        public HttpClient CreateGameClient(WebApplicationFactoryClientOptions options) => Game.CreateClient(options);
        public async ValueTask DisposeAsync()
        {
            await Admin.DisposeAsync();
            await Game.DisposeAsync();
        }
    }

    private sealed class DirectGameClient(WebApplicationFactory<Program> game) : IAdminGameClient
    {
        private TradingHost Host => game.Services.GetRequiredService<TradingHost>();
        public Task<LivingRules> GetRulesAsync(CancellationToken cancellationToken = default) => Host.GetLivingRulesAsync();
        public Task<TradingCityOverview?> GetCityAsync(CancellationToken cancellationToken = default) => Host.GetCityOverviewAsync();
        public async Task<AdminHistory<CityWarehouseDay>> GetCityHistoryAsync(int page, CancellationToken cancellationToken = default)
        {
            var (rules, days) = await Host.GetCityHistoryAsync(page);
            return new(rules, days);
        }
        public Task<BotWorkNow> GetBotsAsync(CancellationToken cancellationToken = default) => Host.GetBotWorkNowAsync();
        public async Task<AdminHistory<BotWorkDay>> GetBotHistoryAsync(int page, CancellationToken cancellationToken = default)
        {
            var (rules, days) = await Host.GetBotWorkHistoryAsync(page);
            return new(rules, days);
        }
        public Task<LivingRules> ApplyRuleAsync(AdminRuleCommand command, CancellationToken cancellationToken = default) =>
            Host.ApplyAdminCommandAsync(command);
        public Task<TradingCityOverview> ApplyPopulationAsync(PopulationMixCommand command, CancellationToken cancellationToken = default) =>
            Host.ApplyPopulationMixAsync(command);
        public Task<TradingCityOverview> ApplyCityStockAsync(CityStockCommand command, string? operatorName, CancellationToken cancellationToken = default) =>
            Host.ApplyCityStockAsync(command, operatorName);
        public Task<CityStockAdjustment[]> GetCityStockAdjustmentsAsync(int page, CancellationToken cancellationToken = default) =>
            Host.GetCityStockAdjustmentsAsync(page);
    }

    private static async Task<string> GetLoginTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/admin/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        if (response.Headers.Contains("Set-Cookie")) AssertSecureCookie(response, "__Secure-MarketEra.Admin.Csrf");
        return ExtractToken(await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> OpenEditorAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? token,
        params (string Key, string Value)[] fields)
    {
        var values = fields.ToDictionary(field => field.Key, field => field.Value);
        if (token is not null) values[TokenField] = token;
        using var form = new FormUrlEncodedContent(values);
        return await client.PostAsync(path, form);
    }

    private static string ExtractToken(string page)
    {
        var token = Regex.Match(page, $"name=\"{TokenField}\" value=\"([^\"]+)\"");
        Assert.True(token.Success, "Missing antiforgery form token.");
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }


    private static string AssertSecureCookie(HttpResponseMessage response, string name)
    {
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(name + "=", StringComparison.Ordinal));
        Assert.Contains("; path=/admin;", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        return cookie;
    }

    private static void AssertRedirect(HttpResponseMessage response, string location)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }
}
