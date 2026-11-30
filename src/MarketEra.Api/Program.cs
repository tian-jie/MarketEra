using System.Text.Json;
using System.Text.Json.Serialization;
using MarketEra.Api;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy;
using MarketEra.Economy.Simulation;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var postgres = builder.Configuration.GetConnectionString("Postgres");
if (!string.IsNullOrWhiteSpace(postgres))
{
    builder.Services.AddDbContext<WorldDbContext>(o => o.UseNpgsql(postgres));
}

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddHttpClient<IWeChatSessionClient, WeChatSessionClient>();
builder.Services.AddSingleton<SessionTokenStore>();
builder.Services.AddSingleton<WorldHost>();
builder.Services.AddSingleton<WorldPersistence>();
builder.Services.AddHostedService<WorldAdvanceWorker>();

var redisConn = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConn))
{
    try
    {
        var mux = StackExchange.Redis.ConnectionMultiplexer.Connect(redisConn);
        builder.Services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(mux);
        builder.Services.AddSingleton<IQuoteCache, RedisQuoteCache>();
    }
    catch
    {
        builder.Services.AddSingleton<IQuoteCache, MemoryQuoteCache>();
    }
}
else
{
    builder.Services.AddSingleton<IQuoteCache, MemoryQuoteCache>();
}

var app = builder.Build();

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};
jsonOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));

if (!string.IsNullOrWhiteSpace(postgres))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
    await db.Database.EnsureCreatedAsync();
}

var persistence = app.Services.GetRequiredService<WorldPersistence>();
var world = app.Services.GetRequiredService<WorldHost>();
await persistence.LoadIntoAsync(world);

async Task PersistWorld()
{
    await persistence.SaveAsync(world);
}

app.UseCors();

app.MapPost("/players", async (CreatePlayerRequest req, WorldHost world) =>
{
    if (string.IsNullOrWhiteSpace(req.ShopName) || req.ShopName.Length > 24)
        return Results.BadRequest(new { error = "shopName required, max 24 chars" });

    if (string.IsNullOrWhiteSpace(req.PrimaryCategory) || !WorldHost.IsKnownCategory(req.PrimaryCategory, world.Simulation))
        return Results.BadRequest(new { error = "primaryCategory must be a known category" });

    var shop = world.CreatePlayer(req.ShopName.Trim(), req.Sign ?? "", req.PrimaryCategory);
    var player = world.Simulation.GetPlayer(shop.Id);
    await PersistWorld();
    return Results.Json(new
    {
        id = shop.Id,
        cashFen = player.Cash,
        shopName = shop.ShopName,
        sign = shop.Sign,
        primaryCategory = shop.PrimaryCategory,
        reputation = player.Reputation,
    }, jsonOptions);
});

app.MapGet("/players/{id}", (string id, WorldHost world) =>
{
    if (!world.ShopExists(id) || !world.Simulation.TryGetPlayer(id, out var player))
        return Results.NotFound();

    var shop = world.TryGetShop(id, out var s) ? s : null;
    return Results.Json(MapPlayer(player, shop, world), jsonOptions);
});

app.MapGet("/players/{id}/ledger", (string id, WorldHost world) =>
{
    if (!world.Simulation.TryGetPlayer(id, out var player))
        return Results.NotFound();

    var lines = player.CashLedger
        .OrderBy(l => l.Tick)
        .Select(l => new { tick = l.Tick, kind = l.Kind.ToString(), amountFen = l.AmountFen });
    return Results.Json(lines, jsonOptions);
});

app.MapPost("/players/{id}/actions", async (string id, HttpRequest httpRequest, WorldHost world, SessionTokenStore sessions) =>
{
    var auth = PlayerAuth.Resolve(httpRequest, id, sessions);
    if (auth.Forbidden)
        return Results.StatusCode(403);
    if (!auth.Ok)
        return Results.StatusCode(403);

    if (!world.ShopExists(id) || !world.Simulation.TryGetPlayer(id, out _))
        return Results.NotFound();

    JsonElement body;
    try
    {
        body = await JsonSerializer.DeserializeAsync<JsonElement>(httpRequest.Body);
    }
    catch
    {
        return Results.Json(new ActionResponse(false, "invalid", 0), jsonOptions);
    }

    var (action, parseError) = ActionParsing.Parse(id, world.Simulation.OpenTick, body, world.Simulation);
    if (parseError != null)
        return Results.Json(new ActionResponse(false, parseError, world.Simulation.GetPlayer(id).Cash), jsonOptions);

    if (action == null)
        return Results.Json(new ActionResponse(false, "invalid", world.Simulation.GetPlayer(id).Cash), jsonOptions);

    var before = world.Simulation.GetPlayer(id).Cash;
    var rejectsBefore = world.Simulation.RejectCountersSnapshot();
    var result = world.Simulation.Submit(action);
    if (!result.Accepted && result.Reason == null)
    {
        var rejectsAfter = world.Simulation.RejectCountersSnapshot();
        var delta = RejectCounters.Delta(rejectsBefore, rejectsAfter);
        result = new ActionSubmitResult
        {
            Accepted = false,
            Reason = delta.PrimaryReasonCode() ?? "invalid",
            CashFen = before,
        };
    }
    else if (result.Accepted)
        await PersistWorld();

    return Results.Json(new ActionResponse(result.Accepted, result.Reason, result.CashFen), jsonOptions);
});

app.MapGet("/markets/{region}", (string region, WorldHost world, IQuoteCache cache) =>
{
    if (!WorldHost.IsKnownRegion(region))
        return Results.NotFound();

    if (cache.TryGet(region, out var cached) && cached != null)
        return Results.Content(cached, "application/json");

    var json = MarketEndpoints.BuildMarketJson(region, world.Simulation, jsonOptions);
    cache.Set(region, json);
    return Results.Content(json, "application/json");
});

app.MapGet("/world", (WorldHost world) =>
{
    var tick = world.Simulation.CurrentTick;
    return Results.Json(new
    {
        tick,
        day = tick / Constants.TicksPerDay,
        conservationDifference = world.Simulation.ConservationDifference,
    }, jsonOptions);
});

app.MapPost("/world/advance", async (AdvanceWorldRequest req, WorldHost world, IQuoteCache cache) =>
{
    if (req.Ticks is < 1 or > Constants.TicksPerDay)
        return Results.BadRequest(new { error = "ticks must be 1..24" });

    var result = world.Simulation.Advance(req.Ticks);
    cache.InvalidateAll();
    await PersistWorld();
    return Results.Json(new
    {
        tick = result.CurrentTick,
        day = result.CurrentTick / Constants.TicksPerDay,
        conservationDifference = result.ConservationDifference,
    }, jsonOptions);
});

app.MapGet("/leaderboards/assets", (WorldHost world) =>
{
    var rows = BuildLeaderboard(world)
        .OrderByDescending(r => r.NetWorthFen)
        .ThenBy(r => r.Id, StringComparer.Ordinal)
        .Select(r => new { id = r.Id, shopName = r.ShopName, netWorthFen = r.NetWorthFen, reputation = r.Reputation })
        .ToList();
    return Results.Json(rows, jsonOptions);
});

app.MapGet("/leaderboards/reputation", (WorldHost world) =>
{
    var rows = BuildLeaderboard(world)
        .OrderByDescending(r => r.Reputation)
        .ThenBy(r => r.Id, StringComparer.Ordinal)
        .Select(r => new { id = r.Id, shopName = r.ShopName, netWorthFen = r.NetWorthFen, reputation = r.Reputation })
        .ToList();
    return Results.Json(rows, jsonOptions);
});

app.MapPost("/guilds", async (CreateGuildRequest req, HttpRequest http, WorldHost world, SessionTokenStore sessions) =>
{
    var actor = PlayerAuth.ResolveActor(http, sessions);
    if (actor == null || !world.ShopExists(actor))
        return Results.StatusCode(403);
    if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length > 32)
        return Results.BadRequest(new { error = "name required" });

    try
    {
        var guild = world.CreateGuild(req.Name.Trim(), actor);
        await PersistWorld();
        return Results.Json(new { id = guild.Id, name = guild.Name, poolCashFen = guild.PoolCash }, jsonOptions);
    }
    catch (InvalidOperationException)
    {
        return Results.Json(new { error = "already_in_guild" }, statusCode: 400);
    }
});

app.MapPost("/guilds/{guildId}/join", async (string guildId, HttpRequest http, WorldHost world, SessionTokenStore sessions) =>
{
    var actor = PlayerAuth.ResolveActor(http, sessions);
    if (actor == null)
        return Results.StatusCode(403);
    if (!world.Simulation.TryGetGuild(guildId, out _))
        return Results.NotFound();
    if (!world.TryJoinGuild(actor, guildId))
        return Results.Json(new { accepted = false, reason = "already_in_guild" }, jsonOptions);
    await PersistWorld();
    return Results.Json(new { accepted = true }, jsonOptions);
});

app.MapGet("/guilds/{guildId}", (string guildId, WorldHost world) =>
{
    if (!world.Simulation.TryGetGuild(guildId, out var guild))
        return Results.NotFound();

    world.TryGetGuildMessages(guildId, out var messages);
    return Results.Json(new
    {
        id = guild.Id,
        name = guild.Name,
        poolCashFen = guild.PoolCash,
        members = guild.MemberIds.ToList(),
        messages = (messages ?? []).Select(m => new { playerId = m.PlayerId, text = m.Text, tick = m.Tick }),
    }, jsonOptions);
});

app.MapPost("/guilds/{guildId}/messages", async (string guildId, GuildMessageRequest req, HttpRequest http, WorldHost world, SessionTokenStore sessions) =>
{
    var actor = PlayerAuth.ResolveActor(http, sessions);
    if (actor == null || !world.Simulation.TryGetGuild(guildId, out var guild) || !guild.MemberIds.Contains(actor))
        return Results.StatusCode(403);
    if (string.IsNullOrWhiteSpace(req.Text) || req.Text.Length > 200)
        return Results.BadRequest(new { error = "text max 200 chars" });

    world.PostGuildMessage(guildId, actor, req.Text.Trim(), world.Simulation.CurrentTick);
    await PersistWorld();
    return Results.Json(new { accepted = true }, jsonOptions);
});

app.MapPost("/sessions/dev", (DevSessionRequest req, SessionTokenStore sessions, WorldHost world) =>
{
    if (string.IsNullOrWhiteSpace(req.PlayerId) || !world.ShopExists(req.PlayerId))
        return Results.NotFound();
    var token = sessions.IssueDevToken(req.PlayerId);
    return Results.Json(new { token }, jsonOptions);
});

app.MapPost("/sessions/wechat", async (WeChatSessionRequest req, SessionTokenStore sessions, IWeChatSessionClient wechat, IConfiguration config) =>
{
    var appId = config["WeChat:AppId"];
    var secret = config["WeChat:AppSecret"];
    if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(secret))
        return Results.Json(new { error = "wechat_not_configured" }, statusCode: 503);

    var result = await wechat.ExchangeCodeAsync(req.Code);
    if (result == null)
        return Results.BadRequest(new { error = "invalid_code" });

    string playerId;
    if (sessions.TryGetPlayerIdForOpenId(result.OpenId, out var existing) && world.ShopExists(existing))
        playerId = existing;
    else
    {
        var shop = world.EnsureShopForOpenId(result.OpenId);
        playerId = shop.Id;
        await PersistWorld();
    }

    sessions.BindOpenId(result.OpenId, playerId);
    var token = sessions.IssueWeChatToken(result.OpenId);
    return Results.Json(new { token, playerId }, jsonOptions);
});

app.MapGet("/ops/daily", (WorldHost world) =>
{
    var snap = world.Simulation.LastCompletedDayMetrics;
    if (snap == null)
        return Results.Json(new { closed = false }, jsonOptions);

    return Results.Json(new
    {
        closed = true,
        day = snap.Day,
        mintByFlow = snap.MintByFlow.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
        burnByFlow = snap.SinkByFlow.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
        conservationDifference = snap.ConservationDifference,
        distressRateBps = snap.DistressRateBps,
        playerPlayerQuantity = snap.PlayerPlayerQuantity,
        playerNpcQuantity = snap.PlayerNpcQuantity,
    }, jsonOptions);
});

app.Run();

static object MapPlayer(MarketEra.Economy.Accounts.PlayerAccount player, ShopRecord? shop, WorldHost world) => new
{
    id = player.Id,
    cashFen = player.Cash,
    inventory = player.Inventory
        .Where(l => l.Quantity > 0)
        .Select(l => new { category = l.Category, quantity = l.Quantity, costFen = l.TotalCostFen }),
    skills = new
    {
        commerce = player.Skills.Commerce,
        negotiation = player.Skills.Negotiation,
        craft = player.Skills.Craft,
        finance = player.Skills.Finance,
        management = player.Skills.Management,
    },
    inDistress = player.InDistress,
    loanPrincipalFen = player.LoanPrincipal,
    unpaidInterestFen = player.UnpaidInterest,
    guildLoanPrincipalFen = player.GuildLoanPrincipal,
    unpaidGuildInterestFen = player.UnpaidGuildInterest,
    dailyBankPrincipalFen = player.DailyBankPrincipalFen,
    warehouseCap = world.Simulation.EconomyParameters.CategoryPositionCap,
    shopName = shop?.ShopName,
    sign = shop?.Sign,
    primaryCategory = shop?.PrimaryCategory,
    reputation = player.Reputation,
    netWorthFen = player.NetWorth(),
    guildId = player.GuildId,
    acceptedContracts = player.AcceptedContracts.Select(c => new
    {
        category = c.Category,
        quantity = c.Quantity,
        dueTick = c.DueTick,
    }).ToList(),
};

static IEnumerable<LeaderboardRow> BuildLeaderboard(WorldHost world) =>
    world.Simulation.AllPlayers
        .Where(p => world.ShopExists(p.Id))
        .Select(p =>
        {
            world.TryGetShop(p.Id, out var shop);
            return new LeaderboardRow(p.Id, shop?.ShopName, p.NetWorth(), p.Reputation);
        });

sealed record LeaderboardRow(string Id, string? ShopName, long NetWorthFen, int Reputation);

public partial class Program;

public sealed record CreatePlayerRequest(string ShopName, string? Sign, string PrimaryCategory);
public sealed record AdvanceWorldRequest(int Ticks);
public sealed record ActionResponse(bool Accepted, string? Reason, long CashFen);
public sealed record CreateGuildRequest(string Name);
public sealed record GuildMessageRequest(string Text);
public sealed record DevSessionRequest(string PlayerId);
public sealed record WeChatSessionRequest(string Code);