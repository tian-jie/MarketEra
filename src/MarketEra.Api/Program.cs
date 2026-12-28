using System.Net;
using MarketEra.Api;
using MarketEra.Api.Configuration;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

const string resetArgument = "--reset-living-world";
const string migrateLivingRuntimeArgument = "--migrate-living-runtime";
var resetWorld = args.Contains(resetArgument, StringComparer.Ordinal);
var migrateLivingRuntime = args.Contains(migrateLivingRuntimeArgument, StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not resetArgument and not migrateLivingRuntimeArgument).ToArray());
builder.UseMarketEraSerilog((config, contentRoot) =>
{
    try { return [PostgresConfiguration.GetConnectionString(config, contentRoot)]; }
    catch (InvalidOperationException) { return []; }
});
if (builder.Configuration.GetValue<int?>("InternalApi:Port") is > 0 and var internalPort)
{
    var publicUrls = (builder.Configuration["urls"] ?? "http://localhost:5000")
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var internalAddress = builder.Configuration["InternalApi:BindAddress"] ?? "localhost";
    builder.WebHost.ConfigureKestrel(options =>
    {
        foreach (var text in publicUrls)
        {
            var uri = GameListenerUrls.Parse(text);
            if (uri.Scheme == Uri.UriSchemeHttps)
                options.Listen(GameListenerUrls.ParseHost(uri.Host), uri.Port, listener => listener.UseHttps());
            else
                options.Listen(GameListenerUrls.ParseHost(uri.Host), uri.Port);
        }
        if (string.Equals(internalAddress, "localhost", StringComparison.OrdinalIgnoreCase))
            options.ListenLocalhost(internalPort);
        else if (IPAddress.TryParse(internalAddress, out var address))
            options.Listen(address, internalPort);
        else
            throw new InvalidOperationException("Set InternalApi:BindAddress to localhost or an IP address.");
    });
}
builder.Services.AddDbContext<WorldDbContext>((services, options) => options.UseNpgsql(
    PostgresConfiguration.GetConnectionString(services.GetRequiredService<IConfiguration>(),
        services.GetRequiredService<IHostEnvironment>().ContentRootPath)));

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TradingPersistence>();
builder.Services.AddSingleton<TradingHost>();
builder.Services.AddHostedService<TradingWorker>();

var app = builder.Build();

if (resetWorld)
{
    await LivingWorldReset.RunAsync(app.Services, app.Configuration);
    return;
}
if (migrateLivingRuntime)
{
    await LivingRuntimeMigrate.RunAsync(app.Services, app.Configuration);
    return;
}
await WorldDatabase.InitializeAsync(app.Services);
await app.Services.GetRequiredService<TradingHost>().InitializeAsync();

app.UseRouting();
app.Use(async (context, next) =>
{
    var internalPort = app.Configuration.GetValue<int?>("InternalApi:Port");
    var onInternalListener = internalPort is > 0 && context.Connection.LocalPort == internalPort;
    var requestsInternalApi = InternalAdminEndpoints.IsInternalPath(context.Request.Path);
    if (onInternalListener != requestsInternalApi)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    if (onInternalListener)
        context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseWhen(context => !InternalAdminEndpoints.IsInternalPath(context.Request.Path), game =>
{
    game.UseCors();
});
app.UseWebSockets();
var webRoot = app.Environment.WebRootPath;
if (Directory.Exists(webRoot))
{
    app.UseWhen(context => !context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase), game =>
    {
        game.UseDefaultFiles();
        game.UseStaticFiles();
    });
}
app.MapInternalAdmin();
app.MapGet("/market/stream", TradingStream.HandleAsync);
app.MapPost("/accounts", (Credentials input, TradingHost host) => Run(async () =>
    Results.Json(await host.RegisterAsync(input.Username, input.Password), statusCode: 201)));
app.MapPost("/sessions", (Credentials input, TradingHost host) => Run(async () =>
    Results.Ok(await host.LoginAsync(input.Username, input.Password))));
app.MapGet("/session", (HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(new { username = await host.GetUsernameAsync(Token(request)) })));
app.MapGet("/portfolio", (HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.GetPortfolioAsync(Token(request)))));
app.MapGet("/portfolio/trades", (HttpRequest request, TradingHost host, int offset = 0, int limit = 20) => Run(async () =>
    Results.Ok(await host.GetTradeHistoryAsync(Token(request), offset, limit))));
app.MapGet("/market", async (TradingHost host) => Results.Ok(await host.GetMarketAsync()));
app.MapGet("/market/history", (string? category, TradingHost host) => Run(async () =>
    Results.Ok(new { category, points = await host.GetHistoryAsync(category ?? "") })));
app.MapGet("/market/chart", (string? category, TradingHost host) => Run(async () =>
    Results.Ok(await host.GetChartAsync(category ?? ""))));
app.MapGet("/market/orders", (HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.GetOrdersAsync(Token(request)))));
app.MapPost("/market/orders", (PlaceOrderRequest input, HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.PlaceOrderAsync(Token(request), input.Category ?? "", input.Side ?? "", input.Quantity,
        input.LimitPrice, input.GameDay, input.SentAt))));
app.MapPost("/market/orders/{id:long}/cancel", (long id, CancelOrderRequest input, HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.CancelOrderAsync(Token(request), id, input.GameDay, input.SentAt))));
app.MapGet("/living", (HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.GetLivingAsync(Token(request)))));
app.MapPost("/living/actions", (LivingActionRequest input, HttpRequest request, TradingHost host) => Run(async () =>
    Results.Ok(await host.ActLivingAsync(Token(request), input.Action, input.Item, input.Reference, input.Quantity,
        input.LimitPrice))));
app.MapFallback(async context =>
{
    if (context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase) ||
        InternalAdminEndpoints.IsInternalPath(context.Request.Path) ||
        (context.Request.Method != HttpMethods.Get && context.Request.Method != HttpMethods.Head))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    if (string.IsNullOrWhiteSpace(webRoot))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    var index = Path.Combine(webRoot, "index.html");
    if (!File.Exists(index))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.SendFileAsync(index);
});
app.Run();

static string Token(HttpRequest request)
{
    const string prefix = "Bearer ";
    var authorization = request.Headers.Authorization.ToString();
    return authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? authorization[prefix.Length..].Trim() : "";
}

static async Task<IResult> Run(Func<Task<IResult>> operation)
{
    try { return await operation(); }
    catch (TradingException error)
    {
        return Results.Json(new { error = error.Code }, statusCode: error.Code switch
        {
            "unauthorized" or "invalid_credentials" => 401,
            "order_not_found" or "housing_not_found" => 404,
            "username_taken" or "stale_request" => 409,
            _ => 400,
        });
    }
}

public partial class Program;
public sealed record Credentials(string? Username, string? Password);
public sealed record PlaceOrderRequest(string? Category, string? Side, int Quantity, long LimitPrice,
    long? GameDay, long? SentAt);
public sealed record CancelOrderRequest(long? GameDay, long? SentAt);
public sealed record LivingActionRequest(string? Action, string? Item, string? Reference, int Quantity = 1, long? LimitPrice = null);
