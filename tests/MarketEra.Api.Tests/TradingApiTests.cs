using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public class TradingApiTests
{
    private const string Password = "test-password";

    [PostgresTheory]
    [InlineData(null)]
    [InlineData("invalid-token")]
    public async Task PrivateEndpointsRejectMissingOrInvalidSession(string? token)
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var market = await GetMarketAsync(client);
        if (token is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var session = await client.GetAsync("/session");
        await AssertErrorAsync(session, HttpStatusCode.Unauthorized, "unauthorized");
        using var portfolio = await client.GetAsync("/portfolio");
        await AssertErrorAsync(portfolio, HttpStatusCode.Unauthorized, "unauthorized");
        using var trades = await client.GetAsync("/portfolio/trades");
        await AssertErrorAsync(trades, HttpStatusCode.Unauthorized, "unauthorized");
        using var orders = await client.GetAsync("/market/orders");
        await AssertErrorAsync(orders, HttpStatusCode.Unauthorized, "unauthorized");
        using var place = await PostOrderAsync(client, market, "buy", 1, Grain(market).Price);
        await AssertErrorAsync(place, HttpStatusCode.Unauthorized, "unauthorized");
        using var cancel = await PostCancelAsync(client, market, 1);
        await AssertErrorAsync(cancel, HttpStatusCode.Unauthorized, "unauthorized");
    }

    [PostgresFact]
    public async Task AccountsHoldingsFillsAndOpenOrdersSurviveRestartButSessionsDoNot()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await environment.SeedOpeningMarketAsync("Bob", Password);
        string oldToken;
        Fill purchase;
        Order restingBuy;
        Order restingSell;
        long bobCash;

        await using (var factory = environment.CreateFactory())
        {
            using var alice = factory.CreateClient();
            using var bob = factory.CreateClient();
            oldToken = await AuthenticateAsync(alice, "Alice", register: true);
            await AuthenticateAsync(bob, "Bob", register: false);
            await AssertSessionAsync(alice, "Alice");
            await AssertSessionAsync(bob, "Bob");
            var aliceStart = await GetPortfolioAsync(alice);
            var bobStart = await GetPortfolioAsync(bob);
            Assert.Empty(aliceStart.Holdings);

            var closed = await GetMarketAsync(alice);
            var price = Grain(closed).PreviousClose;
            await PlaceOrderAsync(alice, closed, "buy", 3, price);
            await PlaceOrderAsync(bob, closed, "sell", 3, price);
            await factory.Time.AdvanceToNextScheduledHourAsync();
            await factory.Time.AdvanceToNextScheduledHourAsync();
            var market = await GetMarketAsync(alice);
            purchase = new Fill(market.Hour, "grain", "buy", 3, price, 3 * price, aliceStart.Cash - 3 * price - 50, null, 50);
            bobCash = bobStart.Cash + 3 * price - 50;
            Assert.Equal(purchase, Assert.Single((await GetAsync<TradePage>(alice, "/portfolio/trades")).Trades));
            await AssertOpeningChartAsync(alice, price);
            Assert.Empty(await GetOrdersAsync(alice));
            await AssertHoldingsAsync(bob, bobCash, 0);
            using var bobSale = await PostOrderAsync(bob, market, "sell", 1, price);
            await AssertErrorAsync(bobSale, HttpStatusCode.BadRequest, "insufficient_inventory");

            restingBuy = await PlaceOrderAsync(alice, market, "buy", 2, Grain(market).LowerLimit);
            restingSell = await PlaceOrderAsync(alice, market, "sell", 1, Grain(market).UpperLimit);
            Assert.Equal("open", restingBuy.Status);
            Assert.Equal("open", restingSell.Status);
            Assert.Empty(await GetOrdersAsync(bob));
        }

        Assert.True(await environment.HasWorldAsync(), "The first host did not persist the isolated world.");
        await using (var restarted = environment.CreateFactory())
        {
            using var alice = restarted.CreateClient();
            using var bob = restarted.CreateClient();
            alice.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
            using var expired = await alice.GetAsync("/session");
            await AssertErrorAsync(expired, HttpStatusCode.Unauthorized, "unauthorized");

            using var wrongPassword = await bob.PostAsJsonAsync("/sessions", new { username = "Alice", password = "wrong" });
            await AssertErrorAsync(wrongPassword, HttpStatusCode.Unauthorized, "invalid_credentials");
            var newToken = await AuthenticateAsync(alice, "Alice", register: false);
            Assert.NotEqual(oldToken, newToken);
            await AuthenticateAsync(bob, "Bob", register: false);
            await AssertSessionAsync(alice, "Alice");
            await AssertSessionAsync(bob, "Bob");
            await AssertHoldingsAsync(alice, purchase.Cash, 3);
            await AssertHoldingsAsync(bob, bobCash, 0);
            var fills = await GetAsync<TradePage>(alice, "/portfolio/trades");
            Assert.Equal(purchase, Assert.Single(fills.Trades));
            await AssertOpeningChartAsync(alice, purchase.Price);
            Assert.Null(fills.NextOffset);
            Assert.Equal("sell", Assert.Single((await GetAsync<TradePage>(bob, "/portfolio/trades")).Trades).Side);
            Assert.Equal(new[] { restingBuy, restingSell }, await GetOrdersAsync(alice));
            Assert.Empty(await GetOrdersAsync(bob));

            var portfolio = await GetPortfolioAsync(alice);
            Assert.Equal(purchase.Total + purchase.Fee, Assert.Single(portfolio.Holdings).TotalCost);
            Assert.Equal(2, Assert.Single(portfolio.Holdings).AvailableQuantity);
            Assert.Equal(purchase.Cash - 2 * restingBuy.LimitPrice - 50, portfolio.AvailableCash);
            var market = await GetMarketAsync(alice);
            Assert.Equal(restingBuy.LimitPrice, Grain(market).Bid);
            Assert.Equal(restingSell.LimitPrice, Grain(market).Ask);
            Assert.Equal("cancelled", (await CancelOrderAsync(alice, market, restingBuy.Id)).Status);
            Assert.Equal("cancelled", (await CancelOrderAsync(alice, market, restingSell.Id)).Status);
            portfolio = await GetPortfolioAsync(alice);
            Assert.Equal(purchase.Cash, portfolio.AvailableCash);
            Assert.Equal(3, Assert.Single(portfolio.Holdings).AvailableQuantity);
            Assert.Empty(await GetOrdersAsync(alice));
        }
    }

    [PostgresFact]
    public async Task OpeningAuctionFillsQueuedOrdersAndPortfolioListsExecutionsNewestFirst()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await environment.SeedOpeningMarketAsync("Seller", Password);
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        using var seller = factory.CreateClient();
        await AuthenticateAsync(client, "Trader", register: true);
        await AuthenticateAsync(seller, "Seller", register: false);
        var startingCash = (await GetPortfolioAsync(client)).Cash;
        var closed = await GetMarketAsync(client);
        var grain = Grain(closed);
        var openingPrice = grain.PreviousClose;
        Assert.Equal("closed", closed.Phase);
        Assert.Null(grain.Bid);
        Assert.Null(grain.Ask);
        Assert.Null(grain.Open);

        var buy = await PlaceOrderAsync(client, closed, "buy", 3, grain.UpperLimit);
        var sell = await PlaceOrderAsync(seller, closed, "sell", 3, grain.LowerLimit);
        Assert.Equal("queued", buy.Status);
        Assert.Equal("queued", sell.Status);
        Assert.Empty((await GetAsync<TradePage>(client, "/portfolio/trades")).Trades);
        await AssertHoldingsAsync(client, startingCash, 0);

        await factory.Time.AdvanceToNextScheduledHourAsync();
        var auction = await GetMarketAsync(client);
        Assert.Equal(6, auction.Hour);
        Assert.Equal("auction", auction.Phase);
        Assert.Equal(buy.LimitPrice, Grain(auction).Bid);
        Assert.Equal(sell.LimitPrice, Grain(auction).Ask);
        Assert.Null(Grain(auction).Open);
        Assert.Equal(buy with { Status = "open" }, Assert.Single(await GetOrdersAsync(client)));
        Assert.Empty((await GetAsync<TradePage>(client, "/portfolio/trades")).Trades);

        await factory.Time.AdvanceToNextScheduledHourAsync();
        var opening = await GetMarketAsync(client);
        Assert.Equal(7, opening.Hour);
        Assert.Equal("continuous", opening.Phase);
        Assert.Equal(openingPrice, Grain(opening).Open);
        Assert.Equal(openingPrice, Grain(opening).Price);
        Assert.Null(Grain(opening).Bid);
        Assert.Null(Grain(opening).Ask);
        Assert.Empty(await GetOrdersAsync(client));
        Assert.Empty(await GetOrdersAsync(seller));
        var afterBuy = startingCash - 3 * openingPrice - 50;
        await AssertHoldingsAsync(client, afterBuy, 3);
        var atOpen = Assert.Single((await GetPortfolioAsync(client)).Holdings);
        Assert.True(atOpen.ValuationUsesLastPrice);
        Assert.Equal(openingPrice, atOpen.Bid);

        await factory.Time.AdvanceToNextScheduledHourAsync();
        var continuous = await GetMarketAsync(client);
        var executionPrice = Grain(continuous).UpperLimit;
        await PlaceOrderAsync(seller, continuous, "buy", 1, executionPrice);
        var sale = await PlaceOrderAsync(client, continuous, "sell", 1, openingPrice);
        Assert.Equal("filled", sale.Status);
        Assert.Equal(0, sale.Remaining);
        var liveBid = Grain(continuous).LowerLimit;
        await PlaceOrderAsync(seller, continuous, "buy", 1, liveBid);
        using var rejected = await PostOrderAsync(client, continuous, "sell", 3, liveBid);
        await AssertErrorAsync(rejected, HttpStatusCode.BadRequest, "insufficient_inventory");

        var expectedCash = afterBuy + executionPrice - 50;
        var averageCost = (3 * openingPrice + 50) / 3m;
        var remainingCost = decimal.Round(2 * averageCost);
        var portfolio = await GetPortfolioAsync(client);
        Assert.Equal(expectedCash, portfolio.Cash);
        var position = Assert.Single(portfolio.Holdings);
        Assert.Equal("grain", position.Category);
        Assert.Equal(2, position.Quantity);
        Assert.Equal(remainingCost, position.TotalCost);
        Assert.Equal(averageCost, Assert.IsType<decimal>(position.AverageCost), 10);
        Assert.False(position.ValuationUsesLastPrice);
        Assert.Equal(liveBid, position.Bid);
        Assert.Equal(liveBid * 2, position.MarketValue);
        Assert.Equal(liveBid * 2 - remainingCost, position.UnrealizedPnl);
        Assert.Equal((liveBid - averageCost) / averageCost * 100, Assert.IsType<decimal>(position.UnrealizedPnlPercent), 10);

        var latest = await GetAsync<TradePage>(client, "/portfolio/trades?offset=0&limit=1");
        Assert.Equal(1, latest.NextOffset);
        var realizedPnl = executionPrice - 50 - (3 * openingPrice + 50 - remainingCost);
        Assert.Equal(new Fill(continuous.Hour, "grain", "sell", 1, executionPrice, executionPrice, expectedCash, realizedPnl, 50), Assert.Single(latest.Trades));
        var older = await GetAsync<TradePage>(client, "/portfolio/trades?offset=1&limit=1");
        Assert.Null(older.NextOffset);
        Assert.Equal(new Fill(opening.Hour, "grain", "buy", 3, openingPrice, 3 * openingPrice, afterBuy, null, 50), Assert.Single(older.Trades));
        var empty = await GetAsync<TradePage>(client, "/portfolio/trades?offset=2147483647");
        Assert.Empty(empty.Trades);
        Assert.Null(empty.NextOffset);
        using var invalid = await client.GetAsync("/portfolio/trades?offset=-1&limit=0");
        await AssertErrorAsync(invalid, HttpStatusCode.BadRequest, "invalid_input");
    }

    [PostgresFact]
    public async Task LimitsOutsideTheDailyBandAreRejectedWithoutReservingCash()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await AuthenticateAsync(client, "Trader", register: true);
        var before = await GetPortfolioAsync(client);
        var market = await GetMarketAsync(client);
        var grain = Grain(market);
        Assert.True(grain.LowerLimit < grain.PreviousClose);
        Assert.True(grain.UpperLimit > grain.PreviousClose);

        foreach (var price in new[] { grain.LowerLimit - 1, grain.UpperLimit + 1 })
        {
            using var rejected = await PostOrderAsync(client, market, "buy", 1, price);
            await AssertErrorAsync(rejected, HttpStatusCode.BadRequest, "price_out_of_band");
        }
        Assert.Empty(await GetOrdersAsync(client));
        Assert.Equal(before.AvailableCash, (await GetPortfolioAsync(client)).AvailableCash);
        Assert.Equal(market.Revision, (await GetMarketAsync(client)).Revision);

        foreach (var price in new[] { grain.LowerLimit, grain.UpperLimit })
            Assert.Equal("queued", (await PlaceOrderAsync(client, market, "buy", 1, price)).Status);
    }

    [PostgresFact]
    public async Task OnlyTheOwnerCanCancelAndReleaseAQueuedOrderReservation()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var owner = factory.CreateClient();
        using var other = factory.CreateClient();
        await AuthenticateAsync(owner, "Owner", register: true);
        await AuthenticateAsync(other, "Other", register: true);
        var originalCash = (await GetPortfolioAsync(owner)).Cash;
        var market = await GetMarketAsync(owner);
        var price = Grain(market).UpperLimit;
        var quantity = (int)((originalCash - 1_000) / price);
        var order = await PlaceOrderAsync(owner, market, "buy", quantity, price);
        Assert.Equal("queued", order.Status);
        Assert.Equal(quantity, order.Remaining);
        Assert.Equal(order, Assert.Single(await GetOrdersAsync(owner)));
        Assert.Empty(await GetOrdersAsync(other));
        var reserved = await GetPortfolioAsync(owner);
        Assert.Equal(originalCash, reserved.Cash);
        var notional = quantity * price;
        var fee = Math.Max(50L, (long)decimal.Round(notional * 0.0005m, 0, MidpointRounding.AwayFromZero));
        Assert.Equal(originalCash - notional - fee, reserved.AvailableCash);

        // The reservation leaves less cash than one more unit at this limit price needs.
        using var overBudget = await PostOrderAsync(owner, market, "buy", (int)(reserved.AvailableCash / price) + 1, price);
        await AssertErrorAsync(overBudget, HttpStatusCode.BadRequest, "insufficient_cash");
        using var foreignCancel = await PostCancelAsync(other, market, order.Id);
        await AssertErrorAsync(foreignCancel, HttpStatusCode.NotFound, "order_not_found");
        Assert.Equal(order, Assert.Single(await GetOrdersAsync(owner)));
        Assert.Equal(reserved.AvailableCash, (await GetPortfolioAsync(owner)).AvailableCash);

        Assert.Equal(order with { Status = "cancelled" }, await CancelOrderAsync(owner, market, order.Id));
        Assert.Empty(await GetOrdersAsync(owner));
        Assert.Equal(originalCash, (await GetPortfolioAsync(owner)).AvailableCash);
        Assert.Empty((await GetAsync<TradePage>(owner, "/portfolio/trades")).Trades);
        using var repeat = await PostCancelAsync(owner, market, order.Id);
        await AssertErrorAsync(repeat, HttpStatusCode.NotFound, "order_not_found");
    }

    [PostgresTheory]
    [InlineData("POST", "/players")]
    [InlineData("GET", "/players/p1")]
    [InlineData("GET", "/players/p1/ledger")]
    [InlineData("POST", "/players/p1/actions")]
    [InlineData("GET", "/markets/main")]
    [InlineData("GET", "/world")]
    [InlineData("POST", "/world/advance")]
    [InlineData("POST", "/market/trades")]
    [InlineData("GET", "/leaderboards/assets")]
    [InlineData("GET", "/leaderboards/reputation")]
    [InlineData("POST", "/guilds")]
    [InlineData("POST", "/guilds/g1/join")]
    [InlineData("GET", "/guilds/g1")]
    [InlineData("POST", "/guilds/g1/messages")]
    [InlineData("POST", "/sessions/dev")]
    [InlineData("POST", "/sessions/wechat")]
    [InlineData("GET", "/ops/daily")]
    public async Task LegacyRoutesAreNotMapped(string method, string path)
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
            request.Content = JsonContent.Create(new { });

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }


    [PostgresFact]
    public async Task MarketChartIsPublicAndRejectsInvalidCategories()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var chart = await GetAsync<Chart>(client, "/market/chart?category=grain");
        Assert.Equal(("grain", 0L, 100L), (chart.Category, chart.Day, chart.PreviousClose));
        Assert.Empty(chart.Intraday);
        Assert.Empty(chart.Candles);
        Assert.Equal(new Turnover(0, 0, 0), chart.Turnover);
        using var missing = await client.GetAsync("/market/chart");
        await AssertErrorAsync(missing, HttpStatusCode.BadRequest, "invalid_input");
        using var unknown = await client.GetAsync("/market/chart?category=no-such-item");
        await AssertErrorAsync(unknown, HttpStatusCode.BadRequest, "invalid_input");
    }

    [PostgresFact]
    public async Task MarketChartSerializesWideTurnoverAsNumbersAndUnavailableLegacyTurnoverAsNull()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var world = new TradingWorld(LivingRules.Default).Capture() with { Hour = 24 + 7 };
        var turnover = new TradingTurnover((Int128)long.MaxValue + 1, 100, 200);
        var markets = world.Markets.ToArray();
        var grainIndex = Array.FindIndex(markets, market => market.Category == "grain");
        markets[grainIndex] = markets[grainIndex] with
        {
            Open = 10_000, DayPreviousClose = 10_000, Turnover = turnover,
            Intraday = [new(6, 10_000, default(TradingTurnover)), new(7, 10_000, turnover)],
            Candles = [new(0, 10_000, 10_000, 10_000, 10_000), new(1, 10_000, 10_000, 10_000, 10_000, turnover)]
        };
        var clothIndex = Array.FindIndex(markets, market => market.Category == "cloth");
        markets[clothIndex] = markets[clothIndex] with
        {
            Open = 15_000, Turnover = null, Intraday = [new(7, 15_000)],
            Candles = [new(1, 15_000, 15_000, 15_000, 15_000)]
        };
        world = world with { Markets = markets };
        await environment.SaveWorldAsync(new TradingSave(world, []));
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();

        var grain = await GetAsync<JsonElement>(client, "/market/chart?category=grain");
        var candles = grain.GetProperty("candles");
        var intraday = grain.GetProperty("intraday");
        Assert.Equal(JsonValueKind.Null, candles[0].GetProperty("turnover").ValueKind);
        Assert.Equal(JsonValueKind.Null, candles[0].GetProperty("previousClose").ValueKind);
        Assert.Equal(10_000, candles[1].GetProperty("previousClose").GetInt64());
        Assert.Equal(6, intraday[0].GetProperty("hour").GetInt32());
        Assert.Equal(7, intraday[1].GetProperty("hour").GetInt32());
        Assert.Equal(10_000, intraday[1].GetProperty("price").GetInt64());
        var quietHour = intraday[0].GetProperty("turnover");
        Assert.Equal(0, quietHour.GetProperty("buy").GetInt64());
        Assert.Equal(0, quietHour.GetProperty("sell").GetInt64());
        Assert.Equal(0, quietHour.GetProperty("auction").GetInt64());
        foreach (var value in new[] { grain.GetProperty("turnover"), candles[1].GetProperty("turnover"), intraday[1].GetProperty("turnover") })
        {
            Assert.Equal("9223372036854775808", value.GetProperty("buy").GetRawText());
            Assert.Equal(100, value.GetProperty("sell").GetInt64());
            Assert.Equal(200, value.GetProperty("auction").GetInt64());
        }
        var cloth = await GetAsync<JsonElement>(client, "/market/chart?category=cloth");
        Assert.Equal(JsonValueKind.Null, cloth.GetProperty("turnover").ValueKind);
        Assert.Equal(JsonValueKind.Null, cloth.GetProperty("candles")[0].GetProperty("turnover").ValueKind);
        Assert.Equal(JsonValueKind.Null, cloth.GetProperty("intraday")[0].GetProperty("turnover").ValueKind);
    }

    [PostgresFact]
    public async Task WorkerAdvancesMarketAndRecordsAnHourlyHistoryPoint()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var now = factory.Time.GetUtcNow();
        var initial = await GetMarketAsync(client);
        Assert.Equal(0L, initial.Hour);
        Assert.Empty((await GetHistoryAsync(client)).Points);

        var slot = await factory.Time.AdvanceToNextScheduledHourAsync();
        Assert.Equal(now.AddMinutes(1), slot);
        var advanced = await GetMarketAsync(client);
        Assert.Equal(initial.Hour + 1, advanced.Hour);
        var history = await GetHistoryAsync(client);
        Assert.Equal("grain", history.Category);
        Assert.Equal(new[] { new Point(advanced.Hour, Grain(advanced).Price) }, history.Points);
    }

    [PostgresFact]
    public async Task WorkerResumesOnTheNextWallClockSlotAfterSleep()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var initial = await GetMarketAsync(client);
        var night = factory.Time.GetUtcNow().AddHours(15).AddSeconds(10);
        await factory.Time.FireNextTimerAsync(night);
        await factory.Time.FireNextTimerAsync();
        Assert.Equal(night.AddSeconds(15), factory.Time.GetUtcNow());

        var wake = night.AddHours(10);
        await factory.Time.FireNextTimerAsync(wake);
        Assert.Equal(initial.Hour, (await GetMarketAsync(client)).Hour);
        Assert.Equal(wake.AddSeconds(50), await factory.Time.AdvanceToNextScheduledHourAsync());
        Assert.Equal(initial.Hour + 1, (await GetMarketAsync(client)).Hour);
    }

    [PostgresFact]
    public async Task WorkerAdvancesEveryMinuteAtNight()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var initial = await GetMarketAsync(client);
        var night = factory.Time.GetUtcNow().AddHours(14).AddSeconds(10);
        await factory.Time.FireNextTimerAsync(night);
        Assert.Equal(initial.Hour, (await GetMarketAsync(client)).Hour);
        Assert.Equal(night.AddSeconds(50), await factory.Time.AdvanceToNextScheduledHourAsync());
        Assert.Equal(initial.Hour + 1, (await GetMarketAsync(client)).Hour);
        Assert.Equal(night.AddMinutes(1).AddSeconds(50), await factory.Time.AdvanceToNextScheduledHourAsync());
        Assert.Equal(initial.Hour + 2, (await GetMarketAsync(client)).Hour);
    }

    [PostgresFact]
    public async Task MarketReportsServerTimeInUnixMilliseconds()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        Assert.Equal(factory.Time.GetUtcNow().ToUnixTimeMilliseconds(), (await GetMarketAsync(client)).ServerTime);

        var slot = await factory.Time.AdvanceToNextScheduledHourAsync();
        Assert.Equal(slot.ToUnixTimeMilliseconds(), (await GetMarketAsync(client)).ServerTime);
    }

    [PostgresFact]
    public async Task OrderMutationsAreStaleOnlyWhenMoreThanOneSecondLateAndFromAPreviousGameDay()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        await AuthenticateAsync(client, "Trader", register: true);
        await factory.Time.AdvanceToNextScheduledHourAsync();
        var sameDay = await GetMarketAsync(client);
        Assert.Equal(1L, sameDay.Hour);
        var lateSameDay = sameDay with { ServerTime = sameDay.ServerTime - 1001 };
        var sameDayOrder = await PlaceOrderAsync(client, lateSameDay, "buy", 1, Grain(sameDay).Price);
        Assert.Equal("cancelled", (await CancelOrderAsync(client, lateSameDay, sameDayOrder.Id)).Status);

        for (var hour = 2; hour <= 24; hour++)
            await factory.Time.AdvanceToNextScheduledHourAsync();
        var current = await GetMarketAsync(client);
        Assert.Equal(24L, current.Hour);
        var previousDay = current with { Hour = current.Hour - 1, ServerTime = current.ServerTime - 1000 };
        var stale = previousDay with { ServerTime = previousDay.ServerTime - 1 };
        var price = Grain(current).PreviousClose;
        var accepted = await PlaceOrderAsync(client, previousDay, "buy", 1, price);
        var reserved = (await GetPortfolioAsync(client)).AvailableCash;

        using var stalePlace = await PostOrderAsync(client, stale, "buy", 1, price);
        await AssertErrorAsync(stalePlace, HttpStatusCode.Conflict, "stale_request");
        using var staleCancel = await PostCancelAsync(client, stale, accepted.Id);
        await AssertErrorAsync(staleCancel, HttpStatusCode.Conflict, "stale_request");
        Assert.Equal(accepted, Assert.Single(await GetOrdersAsync(client)));
        Assert.Equal(reserved, (await GetPortfolioAsync(client)).AvailableCash);

        Assert.Equal("cancelled", (await CancelOrderAsync(client, previousDay, accepted.Id)).Status);
        Assert.Empty(await GetOrdersAsync(client));
    }

    [PostgresFact]
    public async Task MarketStreamSendsInitialSnapshotSameHourOrderChangesAndScheduledUpdates()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();
        var token = await AuthenticateAsync(client, "Trader", register: true);
        var websocketClient = factory.Server.CreateWebSocketClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = await websocketClient.ConnectAsync(new Uri("ws://localhost/market/stream"), timeout.Token);
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { token }).AsMemory(), WebSocketMessageType.Text, true, timeout.Token);

        var initial = await ReceiveMarketAsync(socket, timeout.Token);
        AssertMarketSnapshot(await GetMarketAsync(client), initial);
        Assert.Null(Grain(initial).Bid);

        var order = await PlaceOrderAsync(client, initial, "buy", 1, Grain(initial).Price);
        var placed = await ReceiveMarketAsync(socket, timeout.Token);
        Assert.Equal(initial.Hour, placed.Hour);
        Assert.Equal(initial.ServerTime, placed.ServerTime);
        Assert.True(placed.Revision > initial.Revision);
        Assert.Equal(order.LimitPrice, Grain(placed).Bid);
        AssertMarketSnapshot(await GetMarketAsync(client), placed);

        await CancelOrderAsync(client, placed, order.Id);
        var cancelled = await ReceiveMarketAsync(socket, timeout.Token);
        Assert.Equal(initial.Hour, cancelled.Hour);
        Assert.Equal(initial.ServerTime, cancelled.ServerTime);
        Assert.True(cancelled.Revision > placed.Revision);
        Assert.Null(Grain(cancelled).Bid);
        AssertMarketSnapshot(await GetMarketAsync(client), cancelled);

        var previous = cancelled;
        for (var step = 1; step <= 2; step++)
        {
            var slot = await factory.Time.AdvanceToNextScheduledHourAsync();
            var update = await ReceiveMarketAsync(socket, timeout.Token);
            Assert.Equal(initial.Hour + step, update.Hour);
            Assert.Equal(slot.ToUnixTimeMilliseconds(), update.ServerTime);
            Assert.True(update.Revision > previous.Revision);
            AssertMarketSnapshot(await GetMarketAsync(client), update);
            previous = update;
        }
    }

    [PostgresFact]
    public async Task CityBuyOrderAppearsInTheMarketAndFillsAgainstAPlayerAsk()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await environment.SeedPlayerAsync("Seller", Password,
            new TradingPortfolio(1_000_000, [new TradingHolding("ration", 50)]));
        await using var factory = environment.CreateFactory();
        using var seller = factory.CreateClient();
        await AuthenticateAsync(seller, "Seller", register: false);
        var market = await GetMarketAsync(seller);
        Assert.Equal("closed", market.Phase);
        var ask = await PlaceOrderAsync(seller, market, "sell", 10, 800, "ration");
        Assert.Equal("queued", ask.Status);

        await factory.Time.AdvanceToNextScheduledHourAsync();
        var auction = await GetMarketAsync(seller);
        Assert.Equal("auction", auction.Phase);
        Assert.Equal(800, Assert.Single(auction.Quotes, quote => quote.Category == "ration").Ask);

        // Hour 7 is the city settlement hour: the city buys the resting ask at once and
        // leaves the rest of its procurement as a visible bid.
        await factory.Time.AdvanceToNextScheduledHourAsync();
        var settled = await GetMarketAsync(seller);
        Assert.Equal("continuous", settled.Phase);
        var ration = Assert.Single(settled.Quotes, quote => quote.Category == "ration");
        Assert.Equal(800, ration.Price);
        Assert.Equal(880, ration.Bid);
        Assert.Null(ration.Ask);
        Assert.Empty(await GetOrdersAsync(seller));

        var fill = Assert.Single((await GetAsync<TradePage>(seller, "/portfolio/trades")).Trades);
        Assert.Equal((7L, "ration", "sell", 10, 800L), (fill.Hour, fill.Category, fill.Side, fill.Quantity, fill.Price));
        var portfolio = await GetPortfolioAsync(seller);
        Assert.Equal(1_000_000 + 10 * 800 - 50, portfolio.Cash);
        var holding = Assert.Single(portfolio.Holdings);
        Assert.Equal(("ration", 40), (holding.Category, holding.Quantity));
    }

    [PostgresFact]
    public async Task CityStateAndDayRecordsSurviveHostRestart()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await environment.SeedPlayerAsync("Seller", Password,
            new TradingPortfolio(1_000_000, [new TradingHolding("ration", 50)]));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        CitySnapshot before;
        await using (var factory = environment.CreateFactory())
        {
            using var seller = factory.CreateClient();
            await AuthenticateAsync(seller, "Seller", register: false);
            var market = await GetMarketAsync(seller);
            await PlaceOrderAsync(seller, market, "sell", 10, 800, "ration");
            await factory.Time.AdvanceToNextScheduledHourAsync();
            await factory.Time.AdvanceToNextScheduledHourAsync();
            before = await factory.Services.GetRequiredService<TradingHost>().GetCityStateAsync();
        }

        var day = Assert.Single(before.Days);
        Assert.Equal((0L, 10, 10_000L), (day.Day, day.Residents, day.TaxFen));
        var item = Assert.Single(day.Items, entry => entry.Item == "ration");
        Assert.Equal((10, 0, 10, 10), (item.Demand, item.Consumed, item.Shortfall, item.StockAfter));
        Assert.NotNull(item.BuyOrderId);
        Assert.Equal((11, 880), (item.BuyQuantity, item.BuyLimitPrice));
        Assert.Equal(10, Assert.Single(before.Portfolio.Holdings, holding => holding.Category == "ration").Quantity);
        Assert.Contains(before.Trades, trade => trade is { Side: "buy", Category: "ration", Quantity: 10, Price: 800 });

        await using (var restarted = environment.CreateFactory())
        {
            var after = await restarted.Services.GetRequiredService<TradingHost>().GetCityStateAsync();
            Assert.Equal(JsonSerializer.Serialize(before, json), JsonSerializer.Serialize(after, json));
        }
    }

    private static async Task<string> AuthenticateAsync(HttpClient client, string username, bool register)
    {
        using var response = await client.PostAsJsonAsync(register ? "/accounts" : "/sessions", new { username, password = Password });
        Assert.Equal(register ? HttpStatusCode.Created : HttpStatusCode.OK, response.StatusCode);
        var session = await ReadAsync<Session>(response);
        Assert.Equal(username, session.Username);
        Assert.False(string.IsNullOrWhiteSpace(session.Token));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        return session.Token;
    }

    private static async Task AssertSessionAsync(HttpClient client, string username)
    {
        using var response = await client.GetAsync("/session");
        Assert.Equal(username, (await ReadAsync<Session>(response)).Username);
    }

    private static async Task AssertHoldingsAsync(HttpClient client, long cash, int grainQuantity)
    {
        var portfolio = await GetPortfolioAsync(client);
        Assert.Equal(cash, portfolio.Cash);
        if (grainQuantity == 0)
            Assert.Empty(portfolio.Holdings);
        else
        {
            var holding = Assert.Single(portfolio.Holdings);
            Assert.Equal(("grain", grainQuantity), (holding.Category, holding.Quantity));
        }
    }

    private static async Task AssertOpeningChartAsync(HttpClient client, long price)
    {
        var chart = await GetAsync<Chart>(client, "/market/chart?category=grain");
        Assert.Equal(("grain", 0L, price), (chart.Category, chart.Day, chart.PreviousClose));
        var turnover = new Turnover(0, 0, 3 * (Int128)price);
        Assert.Equal(new IntradayPoint[] { new(6, price, new(0, 0, 0)), new(7, price, turnover) }, chart.Intraday);
        Assert.Equal(turnover, chart.Turnover);
        Assert.Equal(new Candle(0, price, price, price, price, turnover, price), Assert.Single(chart.Candles));
    }

    private static Task<Market> GetMarketAsync(HttpClient client) => GetAsync<Market>(client, "/market");
    private static Task<Portfolio> GetPortfolioAsync(HttpClient client) => GetAsync<Portfolio>(client, "/portfolio");
    private static Task<History> GetHistoryAsync(HttpClient client) => GetAsync<History>(client, "/market/history?category=grain");
    private static Task<Order[]> GetOrdersAsync(HttpClient client) => GetAsync<Order[]>(client, "/market/orders");
    private static Quote Grain(Market market) => Assert.Single(market.Quotes, quote => quote.Category == "grain");

    private static Task<HttpResponseMessage> PostOrderAsync(HttpClient client, Market market, string side, int quantity,
        long limitPrice, string category = "grain") =>
        client.PostAsJsonAsync("/market/orders", new
        {
            category, side, quantity, limitPrice, gameDay = market.Hour / 24, sentAt = market.ServerTime,
        });

    private static Task<HttpResponseMessage> PostCancelAsync(HttpClient client, Market market, long id) =>
        client.PostAsJsonAsync($"/market/orders/{id}/cancel", new { gameDay = market.Hour / 24, sentAt = market.ServerTime });

    private static async Task<Order> PlaceOrderAsync(HttpClient client, Market market, string side, int quantity,
        long limitPrice, string category = "grain")
    {
        using var response = await PostOrderAsync(client, market, side, quantity, limitPrice, category);
        var order = await ReadAsync<Order>(response);
        Assert.Equal((category, side, quantity, limitPrice), (order.Category, order.Side, order.Quantity, order.LimitPrice));
        Assert.True(order.Id > 0);
        return order;
    }

    private static async Task<Order> CancelOrderAsync(HttpClient client, Market market, long id)
    {
        using var response = await PostCancelAsync(client, market, id);
        var order = await ReadAsync<Order>(response);
        Assert.Equal(id, order.Id);
        return order;
    }

    private static void AssertMarketSnapshot(Market expected, Market actual)
    {
        Assert.Equal((expected.Hour, expected.ServerTime, expected.Phase, expected.Revision),
            (actual.Hour, actual.ServerTime, actual.Phase, actual.Revision));
        Assert.Equal(expected.Quotes, actual.Quotes);
    }

    private static async Task<Market> ReceiveMarketAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        ValueWebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(buffer.AsMemory(), cancellationToken);
            Assert.Equal(WebSocketMessageType.Text, frame.MessageType);
            message.Write(buffer, 0, frame.Count);
        } while (!frame.EndOfMessage);
        message.Position = 0;
        return Assert.IsType<Market>(await JsonSerializer.DeserializeAsync<Market>(message, JsonSerializerOptions.Web, cancellationToken));
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return await ReadAsync<T>(response);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("error").GetString());
    }

    private sealed record Session(string Username, string Token);
    private sealed record Market(long Hour, Quote[] Quotes, long ServerTime, string Phase, long Revision);
    private sealed record Quote(string Category, long Price, long? Bid, long? Ask, long PreviousClose,
        long LowerLimit, long UpperLimit, long? Open, long? Close);
    private sealed record History(string Category, Point[] Points);
    private sealed record Chart(string Category, long Day, long PreviousClose, IntradayPoint[] Intraday, Candle[] Candles, Turnover? Turnover);
    private sealed record IntradayPoint(int Hour, long Price, Turnover? Turnover);
    private sealed record Candle(long Day, long Open, long High, long Low, long Close, Turnover? Turnover, long? PreviousClose);
    private sealed record Turnover(Int128 Buy, Int128 Sell, Int128 Auction);
    private sealed record Point(long Hour, long Price);
    private sealed record Portfolio(long Cash, Holding[] Holdings, long AvailableCash);
    private sealed record Holding(string Category, int Quantity, int AvailableQuantity, decimal? TotalCost, decimal? AverageCost,
        long Bid, decimal MarketValue, decimal? UnrealizedPnl, decimal? UnrealizedPnlPercent, bool ValuationUsesLastPrice);
    private sealed record Order(long Id, string Category, string Side, int Quantity, long LimitPrice,
        int Remaining, string Status, long Hour);
    private sealed record Fill(long Hour, string Category, string Side, int Quantity, long Price,
        long Total, long Cash, decimal? RealizedPnl, long? Fee);
    private sealed record TradePage(Fill[] Trades, int? NextOffset);
}
