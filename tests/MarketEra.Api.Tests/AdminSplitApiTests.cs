using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MarketEra.Admin.Api;
using MarketEra.Api.Admin;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketEra.Api.Tests;

public sealed class AdminSplitApiTests
{
    private const string Username = "operator";
    private const string Password = "admin-test-password";

    [Fact]
    public async Task AdminJsonIsIndependentAndRequiresHttpsCookieAndAntiforgery()
    {
        await using var factory = CreateAdminFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/admin/api/v1/session")).StatusCode);

        var csrf = (await (await client.GetAsync("/admin/api/v1/csrf")).Content
            .ReadFromJsonAsync<CsrfResponse>())!.RequestToken;
        var invalid = await client.PostAsJsonAsync("/admin/api/v1/login",
            new { username = Username, password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var request = JsonMessage(HttpMethod.Post, "/admin/api/v1/login",
            new { username = Username, password = Password }, csrf);
        var login = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("__Secure-MarketEra.Admin", login.Headers.GetValues("Set-Cookie").Single());
        Assert.Contains("secure", login.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/api/v1/session")).StatusCode);
        var tableDto = await (await client.GetAsync("/admin/api/v1/rules/table/catalog")).Content
            .ReadFromJsonAsync<AdminTableDto>();
        Assert.Contains("商品 ID", tableDto!.Headers);
        var editorDto = await (await client.GetAsync("/admin/api/v1/rules/editor/catalog?key=grain")).Content
            .ReadFromJsonAsync<AdminEditorDto>();
        Assert.True(Assert.Single(editorDto!.Fields, field => field.Name == "item").Locked);
        var history = await (await client.GetAsync("/admin/api/v1/city/history?page=1")).Content
            .ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, history.GetProperty("days")[0].GetProperty("rationsReceived").ValueKind);

        using var noToken = await client.PostAsJsonAsync("/admin/api/v1/rules/command", Command());
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        var authenticatedCsrf = (await (await client.GetAsync("/admin/api/v1/csrf")).Content
            .ReadFromJsonAsync<CsrfResponse>())!.RequestToken;
        var changed = await client.SendAsync(JsonMessage(HttpMethod.Post, "/admin/api/v1/rules/command", Command(), authenticatedCsrf));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(8, factory.Game.Rules.Recipes.Single(recipe => recipe.Item == "grain").Quantity);
    }

    [PostgresFact]
    public async Task GameInternalListenerAcceptsCommandsWithoutCredentialsAndIsNotPublic()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/internal/admin/v1/rules")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync("/internal/admin/v1/rules/command", Command())).StatusCode);

        var internalPort = factory.Services.GetRequiredService<IConfiguration>().GetValue<int>("InternalApi:Port");
        using var internalClient = new HttpClient(factory.Server.CreateHandler(context =>
        {
            context.Connection.LocalPort = internalPort;
            context.Connection.RemoteIpAddress = IPAddress.Parse("172.30.0.3");
        })) { BaseAddress = new Uri($"http://game-api:{internalPort}") };

        using var read = await internalClient.GetAsync("/internal/admin/v1/rules");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.True(read.Headers.CacheControl?.NoStore);
        using var write = await internalClient.PostAsJsonAsync("/internal/admin/v1/rules/command", Command());
        Assert.Equal(HttpStatusCode.OK, write.StatusCode);
        Assert.Equal(8, (await factory.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())
            .Recipes.Single(recipe => recipe.Item == "grain").Quantity);
        Assert.Equal(HttpStatusCode.NotFound, (await internalClient.GetAsync("/market")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await internalClient.GetAsync("/internal/admin/v1/unknown")).StatusCode);
    }

    [Fact]
    public async Task AdminGameClientUsesConfiguredDockerServiceAddressWithoutCredentials()
    {
        using var handler = new GameRequestHandler();
        await using var factory = new WebApplicationFactory<AdminProgram>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                    { ["InternalApi:BaseUrl"] = "http://game-api:5101" });
                config.AddNullSerilogSinks();
            });
            builder.ConfigureServices(services => services.AddHttpClient(nameof(IAdminGameClient))
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        });
        using var scope = factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IAdminGameClient>();
        await client.GetRulesAsync();
        Assert.Equal(new Uri("http://game-api:5101/internal/admin/v1/rules"), handler.RequestUri);
    }

    [Fact]
    public void ProjectsKeepOneWayDependenciesAndAdminHasNoDbRegistration()
    {
        var services = Path.Combine("..", "..", "..", "..", "..", "src");
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, services));
        var admin = File.ReadAllText(Path.Combine(root, "MarketEra.Admin.Api", "Program.cs"));
        Assert.DoesNotContain("AddDbContext", admin);
        Assert.DoesNotContain("TradingHost", admin);
        var game = File.ReadAllText(Path.Combine(root, "MarketEra.Api", "MarketEra.Api.csproj"));
        Assert.Contains("MarketEra.Services", game);
        var data = File.ReadAllText(Path.Combine(root, "MarketEra.Data", "MarketEra.Data.csproj"));
        Assert.DoesNotContain("ProjectReference Include=\"..\\MarketEra.Services", data);
    }

    [Theory]
    [InlineData("http://+:8080")]
    [InlineData("http://*:8080")]
    [InlineData("http://0.0.0.0:8080")]
    public void GameDockerWildcardUrlRemainsAValidPublicListener(string url)
    {
        var parsed = GameListenerUrls.Parse(url);
        Assert.Equal(8080, parsed.Port);
        Assert.Equal(IPAddress.Any, GameListenerUrls.ParseHost(parsed.Host));
    }

    [Fact]
    public void RuleSchemaUsesExplicitOptionDtosForTablesAndEditors()
    {
        var table = EconomyAdminSchema.Table("catalog", LivingRules.Default);
        Assert.Contains("商品 ID", table.Headers);
        var editor = EconomyAdminSchema.Editor("catalog", LivingRules.Default, null, null);
        var kind = Assert.Single(editor.Fields, field => field.Name == "kind");
        Assert.All(kind.Options, option => Assert.False(string.IsNullOrWhiteSpace(option.Label)));
        Assert.DoesNotContain("ValueTuple", editor.GetType().AssemblyQualifiedName);
        var inputs = EconomyAdminSchema.Table("inputs", LivingRules.Default);
        var grain = Assert.Single(inputs.Groups, group => group.Key == "grain");
        Assert.True(grain.HasRecipe);
        Assert.False(grain.CanAdd);
        Assert.All(inputs.Groups, group => Assert.NotNull(group.Rows));
    }

    [Fact]
    public async Task PackagedVueShellProtectsDeepLinksAssetsAndUnknownRoutes()
    {
        var root = Path.Combine(AppContext.BaseDirectory, $"admin-vue-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html><script type=\"module\" src=\"/admin/assets/app.js\"></script></html>");
        await File.WriteAllTextAsync(Path.Combine(root, "assets", "app.js"), "console.log('admin');");
        try
        {
            await using var factory = new AdminFactory(root);
            using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            using var deepRedirect = await client.GetAsync("/admin/city/history?page=2");
            Assert.Equal(HttpStatusCode.Redirect, deepRedirect.StatusCode);
            Assert.Equal("/admin/login?next=%2Fcity%2Fhistory%3Fpage%3D2",
                deepRedirect.Headers.Location?.OriginalString);
            using var invalidAnonymousRule = await client.GetAsync("/admin/rules/not-a-table");
            Assert.Equal(HttpStatusCode.NotFound, invalidAnonymousRule.StatusCode);
            var csrf = (await (await client.GetAsync("/admin/api/v1/csrf")).Content.ReadFromJsonAsync<CsrfResponse>())!.RequestToken;
            using var login = await client.SendAsync(JsonMessage(HttpMethod.Post, "/admin/api/v1/login",
                new { username = Username, password = Password }, csrf));
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            foreach (var path in new[] { "/admin", "/admin/rules/catalog", "/admin/city/history", "/admin/bots/history?page=2" })
            {
                using var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Contains("script-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
                Assert.DoesNotContain("unsafe-inline", string.Join(';', response.Headers.GetValues("Content-Security-Policy")));
            }
            using var asset = await client.GetAsync("/admin/assets/app.js");
            Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
            using var missingAsset = await client.GetAsync("/admin/assets/missing.js");
            Assert.Equal(HttpStatusCode.NotFound, missingAsset.StatusCode);
            using var unknown = await client.GetAsync("/admin/not-a-route");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            using var unknownApi = await client.GetAsync("/admin/api/v1/not-an-endpoint");
            Assert.Equal(HttpStatusCode.NotFound, unknownApi.StatusCode);
            using var unknownTable = await client.GetAsync("/admin/rules/not-a-table");
            Assert.Equal(HttpStatusCode.NotFound, unknownTable.StatusCode);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static AdminFactory CreateAdminFactory() => new();

    private static AdminRuleCommand Command() => new("recipes", "grain", null, false, false,
        new Dictionary<string, string?>
        {
            ["output"] = "8", ["hours"] = "1", ["fee"] = "0", ["tool"] = null, ["toolHours"] = null,
        });

    private static HttpRequestMessage JsonMessage(HttpMethod method, string path, object body, string token)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("RequestVerificationToken", token);
        return request;
    }

    private sealed class AdminFactory(string? webRoot = null) : WebApplicationFactory<AdminProgram>
    {
        public FakeGame Game { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            if (webRoot is not null) builder.UseWebRoot(webRoot);
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Admin:Username"] = Username,
                    ["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(Username, Password),
                    ["InternalApi:BaseUrl"] = "http://127.0.0.1:5101",
                });
                config.AddNullSerilogSinks();
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAdminGameClient>();
                services.AddSingleton<IAdminGameClient>(Game);
            });
        }
    }

    private sealed class FakeGame : IAdminGameClient
    {
        public LivingRules Rules { get; private set; } = LivingRules.Default;
        public Task<LivingRules> GetRulesAsync(CancellationToken cancellationToken = default) => Task.FromResult(Rules);
        public Task<TradingCityOverview?> GetCityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<TradingCityOverview?>(null);
        public Task<AdminHistory<MarketEra.Api.Data.CityWarehouseDay>> GetCityHistoryAsync(int page, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminHistory<MarketEra.Api.Data.CityWarehouseDay>(Rules,
                [new(0, 160, 100, 5)]));
        public Task<BotWorkNow> GetBotsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BotWorkNow(0, Rules, []));
        public Task<AdminHistory<MarketEra.Api.Data.BotWorkDay>> GetBotHistoryAsync(int page, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdminHistory<MarketEra.Api.Data.BotWorkDay>(Rules, []));
        public Task<LivingRules> ApplyRuleAsync(AdminRuleCommand command, CancellationToken cancellationToken = default)
        {
            Rules = AdminRuleCommands.Apply(Rules, command);
            return Task.FromResult(Rules);
        }
        public Task<TradingCityOverview> ApplyPopulationAsync(PopulationMixCommand command, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TradingCityOverview(0, 160, []));
        public Task<TradingCityOverview> ApplyCityStockAsync(CityStockCommand command, string? operatorName, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TradingCityOverview(0, 160, []));
        public Task<CityStockAdjustment[]> GetCityStockAdjustmentsAsync(int page, CancellationToken cancellationToken = default) =>
            Task.FromResult(Array.Empty<CityStockAdjustment>());
    }

    private sealed record CsrfResponse(string RequestToken);

    private sealed class GameRequestHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Assert.Null(request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(LivingRules.Default) });
        }
    }
}
