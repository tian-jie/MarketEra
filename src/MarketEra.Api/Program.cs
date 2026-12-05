using MarketEra.Api.Configuration;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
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
if (!app.Configuration.GetValue<bool>("Trading:UseFileSnapshots"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<WorldDbContext>().Database.EnsureCreatedAsync();
}
await app.Services.GetRequiredService<TradingHost>().InitializeAsync();

app.UseCors();
app.UseWebSockets();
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
            "order_not_found" => 404,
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
