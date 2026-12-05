using System.Text.Json;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public class TradingWorldTests
{
    [Fact]
    public void ContinuousIncomingBuyUsesLowestAskThenFifoAtRestingPrices()
    {
        var buyer = Player();
        var expensive = Player(stock: 2);
        var early = Player(stock: 2);
        var late = Player(stock: 2);
        var world = World(buyer, expensive, early, late);
        AdvanceTo(world, 7);

        var high = world.PlaceOrder(expensive.Id, "grain", "sell", 2, 10_000);
        var first = world.PlaceOrder(early.Id, "grain", "sell", 2, 9_900);
        var second = world.PlaceOrder(late.Id, "grain", "sell", 2, 9_900);
        Assert.Equal("filled", world.PlaceOrder(buyer.Id, "grain", "buy", 3, 10_100).Status);
        Assert.Empty(world.Orders(buyer.Id));
        Assert.Empty(world.Orders(early.Id));
        Assert.Equal("order_not_found", Assert.Throws<TradingException>(() => world.CancelOrder(early.Id, first.Id)).Code);
        Assert.Equal(second with { Remaining = 1, Status = "partial" }, Assert.Single(world.Orders(late.Id)));
        Assert.Equal(high, Assert.Single(world.Orders(expensive.Id)));
        Assert.Equal(new[] { 1, 2 }, Trades(world, buyer).Select(trade => trade.Quantity));
        Assert.Equal(new long?[] { 0, 50 }, Trades(world, buyer).Select(trade => trade.Fee));
        Assert.All(Trades(world, buyer), trade => Assert.Equal(9_900, trade.Price));
        Assert.Equal(9_900, Quote(world).Price);
        Assert.Equal(9_900, Quote(world).Open);
        Assert.Null(Quote(world).Bid);
        Assert.Equal(9_900, Quote(world).Ask);
    }

    [Fact]
    public void QuoteDepthAggregatesUnfilledQuantitiesAtTheBestFiveDistinctPrices()
    {
        var buyer = Player();
        var seller = Player(stock: 20);
        var world = World(buyer, seller);
        Assert.Empty(Quote(world).Bids);
        Assert.Empty(Quote(world).Asks);
        AdvanceTo(world, 7);

        for (var i = 0; i < 6; i++)
        {
            world.PlaceOrder(buyer.Id, "grain", "buy", 1, 9_900 - i);
            world.PlaceOrder(seller.Id, "grain", "sell", 2, 10_100 + i);
        }
        var bid = world.PlaceOrder(buyer.Id, "grain", "buy", 3, 9_900);
        world.PlaceOrder(seller.Id, "grain", "sell", 2, 10_104);

        Assert.Equal(Enumerable.Range(0, 5).Select(i => new TradingDepthLevel(9_900 - i, i == 0 ? 4 : 1)), Quote(world).Bids);
        Assert.Equal(Enumerable.Range(0, 5).Select(i => new TradingDepthLevel(10_100 + i, i == 4 ? 4 : 2)), Quote(world).Asks);
        world.PlaceOrder(seller.Id, "grain", "sell", 2, 9_900);
        Assert.Equal(new TradingDepthLevel(9_900, 2), Quote(world).Bids[0]);
        world.CancelOrder(buyer.Id, bid.Id);
        Assert.Equal(Enumerable.Range(1, 5).Select(i => new TradingDepthLevel(9_900 - i, 1)), Quote(world).Bids);
    }

    [Fact]
    public void ContinuousIncomingSellUsesHighestBidThenFifoAndLastFillPrice()
    {
        var seller = Player(stock: 5);
        var low = Player();
        var early = Player();
        var late = Player();
        var world = World(seller, low, early, late);
        AdvanceTo(world, 7);
        world.PlaceOrder(low.Id, "grain", "buy", 2, 9_900);
        world.PlaceOrder(early.Id, "grain", "buy", 2, 10_100);
        world.PlaceOrder(late.Id, "grain", "buy", 2, 10_100);
        world.PlaceOrder(seller.Id, "grain", "sell", 3, 9_000);
        Assert.Empty(world.Orders(early.Id));
        Assert.Equal(1, Assert.Single(world.Orders(late.Id)).Remaining);
        Assert.Equal(2, Assert.Single(world.Orders(low.Id)).Remaining);
        world.PlaceOrder(seller.Id, "grain", "sell", 2, 9_000);
        Assert.Equal(new long[] { 9_900, 10_100, 10_100, 10_100 }, Trades(world, seller).Select(trade => trade.Price));
        Assert.Equal(9_900, Quote(world).Price);
        Assert.Equal(10_100, Quote(world).Open);
        AdvanceTo(world, 8);
        Assert.Equal(new TradingHistoryPoint(8, 9_900), world.History("grain")[^1]);
    }

    [Fact]
    public void ReservesLimitAndCumulativeCommissionAcrossPartialFillsRestartAndCancel()
    {
        var buyer = Player();
        var cheap = Player(stock: 1);
        var other = Player(stock: 10);
        var world = World(buyer, cheap, other);
        AdvanceTo(world, 7);
        world.PlaceOrder(cheap.Id, "grain", "sell", 1, 9_000);
        var bid = world.PlaceOrder(buyer.Id, "grain", "buy", 20, 11_000);
        Assert.Equal("partial", bid.Status);
        Assert.Equal(19, bid.Remaining);
        Assert.Equal(990_950, world.Portfolio(buyer.Id).Cash);
        Assert.Equal(781_891, world.Portfolio(buyer.Id).AvailableCash);
        Assert.Equal(50L, Assert.Single(Trades(world, buyer)).Fee);
        Assert.Equal(1_008_950, world.Portfolio(cheap.Id).Cash);

        world = RoundTrip(world);
        Assert.Equal(bid, Assert.Single(world.Orders(buyer.Id)));
        Assert.Equal(781_891, world.Portfolio(buyer.Id).AvailableCash);
        world.PlaceOrder(other.Id, "grain", "sell", 9, 10_000); // Executes at the resting bid.
        var fills = Trades(world, buyer);
        Assert.Equal(4L, fills[0].Fee); // 108,000 cumulative notional -> 54 fen.
        Assert.Equal(50L, fills[1].Fee);
        Assert.Equal(50L, Assert.Single(Trades(world, other)).Fee);
        Assert.Equal(108_054, Assert.Single(world.Portfolio(buyer.Id).Holdings).TotalCost);
        AssertCode("order_not_found", () => world.CancelOrder(other.Id, bid.Id));
        Assert.Equal(bid with { Remaining = 10, Status = "cancelled" }, world.CancelOrder(buyer.Id, bid.Id));
        Assert.Equal(891_946, world.Portfolio(buyer.Id).AvailableCash);
        Assert.Empty(world.Orders(buyer.Id));
        Assert.Null(Quote(world).Bid);
        Assert.True(Assert.Single(world.Portfolio(buyer.Id).Holdings).ValuationUsesLastPrice);
    }

    [Fact]
    public void SellReservesInventoryAndFeeUsesCumulativeHalfUpRounding()
    {
        var seller = Player(stock: 11, cost: 88_000);
        var smallBuyer = Player();
        var bigBuyer = Player();
        var world = World(seller, smallBuyer, bigBuyer);
        AdvanceTo(world, 7);
        var ask = world.PlaceOrder(seller.Id, "grain", "sell", 11, 11_000);
        Assert.Equal(0, Assert.Single(world.Portfolio(seller.Id).Holdings).AvailableQuantity);
        AssertCode("insufficient_inventory", () => world.PlaceOrder(seller.Id, "grain", "sell", 1, 11_000));
        world.PlaceOrder(smallBuyer.Id, "grain", "buy", 1, 11_000);
        Assert.Equal(8_000m, Assert.Single(world.Portfolio(seller.Id).Holdings).AverageCost);
        world.PlaceOrder(bigBuyer.Id, "grain", "buy", 10, 11_000);
        var fills = world.TradeHistory(seller.Id, 0, 1);
        Assert.Equal(1, fills.NextOffset);
        Assert.Equal(11L, Assert.Single(fills.Trades).Fee); // 121,000 / 2,000 -> 61 fen.
        Assert.Equal(55L, Assert.Single(Trades(world, bigBuyer)).Fee);
        Assert.Equal(32_939, Trades(world, seller).Sum(fill => (long)fill.RealizedPnl!));
        Assert.Null(world.TradeHistory(seller.Id, 1, 1).NextOffset);
        Assert.Empty(world.Portfolio(seller.Id).Holdings);
        AssertCode("order_not_found", () => world.CancelOrder(seller.Id, ask.Id));

        var next = world.PlaceOrder(smallBuyer.Id, "grain", "sell", 1, 11_000);
        Assert.Equal(0, Assert.Single(world.Portfolio(smallBuyer.Id).Holdings).AvailableQuantity);
        world.CancelOrder(smallBuyer.Id, next.Id);
        Assert.Equal(1, Assert.Single(world.Portfolio(smallBuyer.Id).Holdings).AvailableQuantity);
    }

    [Fact]
    public void AuctionChoosesMaxVolumeBeforeClosenessAndExecutesUniformly()
    {
        var low = Player(stock: 2);
        var high = Player(stock: 2);
        var buyer = Player();
        var world = World(low, high, buyer);
        Assert.Equal((0L, "closed"), (world.Hour, world.Phase));
        var initial = Quote(world);
        Assert.Equal(new TradingQuote("grain", 10_000, null, null, 10_000, 9_000, 11_000, null, null, initial.Bids, initial.Asks), initial);
        Assert.Equal("queued", world.PlaceOrder(low.Id, "grain", "sell", 2, 9_900).Status);
        world.PlaceOrder(buyer.Id, "grain", "buy", 4, 10_300);
        Assert.Equal(10_000, Quote(world).Price);
        AdvanceTo(world, 6);
        Assert.Equal("auction", world.Phase);
        Assert.Equal("open", Assert.Single(world.Orders(low.Id)).Status);
        world.PlaceOrder(high.Id, "grain", "sell", 2, 10_100);
        Assert.Empty(Trades(world, buyer));
        Assert.Null(Quote(world).Open);

        AdvanceTo(world, 7);
        Assert.Equal("continuous", world.Phase);
        Assert.Equal(10_100, Quote(world).Open);
        Assert.Equal(10_100, Quote(world).Price);
        Assert.Equal(2, Trades(world, buyer).Length);
        Assert.All(Trades(world, buyer), fill => Assert.Equal((7L, 10_100L), (fill.Hour, fill.Price)));
        Assert.Equal(10_100, Assert.Single(Trades(world, low)).Price);
        Assert.Equal(10_100, Assert.Single(Trades(world, high)).Price);
        Assert.Null(Quote(world).Bid);
        Assert.Null(Quote(world).Ask);
    }

    [Fact]
    public void AuctionMinimizesImbalanceBeforeClosenessAndConsidersUnquotedTicks()
    {
        var seller = Player(stock: 2);
        var high = Player();
        var low = Player();
        var world = World(seller, high, low);
        world.PlaceOrder(seller.Id, "grain", "sell", 2, 9_900);
        world.PlaceOrder(high.Id, "grain", "buy", 2, 10_300);
        var remaining = world.PlaceOrder(low.Id, "grain", "buy", 2, 10_000);
        AdvanceTo(world, 7);
        Assert.Equal(10_001, Quote(world).Open);
        Assert.Equal(remaining with { Status = "open" }, Assert.Single(world.Orders(low.Id)));
        Assert.Empty(Trades(world, low));
    }

    [Fact]
    public void AuctionUsesPreviousCloseInsideEquivalentIntervalAndAllocatesPriceTime()
    {
        var first = Player();
        var second = Player();
        var best = Player();
        var seller = Player(stock: 4);
        var world = World(first, second, best, seller);
        world.PlaceOrder(first.Id, "grain", "buy", 2, 10_100);
        world.PlaceOrder(second.Id, "grain", "buy", 2, 10_100);
        world.PlaceOrder(best.Id, "grain", "buy", 1, 10_200);
        world.PlaceOrder(seller.Id, "grain", "sell", 4, 9_900);
        AdvanceTo(world, 7);
        Assert.Equal(10_000, Quote(world).Open);
        Assert.Empty(world.Orders(best.Id));
        Assert.Empty(world.Orders(first.Id));
        Assert.Equal(1, Assert.Single(world.Orders(second.Id)).Remaining);
    }

    [Fact]
    public void ClosingCancelsDayOrdersAndNightOrdersWaitForNextAuctionWithNewBand()
    {
        var buyer = Player();
        var seller = Player(stock: 5);
        var world = World(buyer, seller);
        AdvanceTo(world, 7);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_505);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_505);
        var dayBid = world.PlaceOrder(buyer.Id, "grain", "buy", 1, 9_000);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 11_000);
        AdvanceTo(world, 21);
        Assert.NotEmpty(world.Orders(buyer.Id));
        Assert.Null(Quote(world).Close);
        AdvanceTo(world, 22);
        Assert.Equal("closed", world.Phase);
        Assert.Empty(world.Orders(buyer.Id));
        Assert.Empty(world.Orders(seller.Id));
        Assert.Equal(4, Assert.Single(world.Portfolio(seller.Id).Holdings).AvailableQuantity);
        Assert.Equal(world.Portfolio(buyer.Id).Cash, world.Portfolio(buyer.Id).AvailableCash);
        var closing = Quote(world);
        Assert.Equal(new TradingQuote("grain", 10_505, null, null, 10_505, 9_455, 11_556, 10_505, 10_505, closing.Bids, closing.Asks), closing);
        AssertCode("price_out_of_band", () => world.PlaceOrder(buyer.Id, "grain", "buy", 1, 9_454));
        var nightBid = world.PlaceOrder(buyer.Id, "grain", "buy", 1, 11_556);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 9_455);
        Assert.Equal("queued", nightBid.Status);
        Assert.True(nightBid.Id > dayBid.Id);
        world = RoundTrip(world);
        Assert.Equal(10_505, Quote(world).Close);
        AdvanceTo(world, 30);
        Assert.Equal("auction", world.Phase);
        Assert.Null(Quote(world).Open);
        Assert.Null(Quote(world).Close);
        Assert.Single(Trades(world, buyer));
        AdvanceTo(world, 31);
        Assert.Equal(2, Trades(world, buyer).Length);
        Assert.Equal(10_505, Quote(world).Open);
        Assert.Equal(31, Trades(world, buyer)[0].Hour);
    }

    [Fact]
    public void RejectsOwnCrossBeforeOpenAndCancelsIncomingRemainderAtOwnRestingOrder()
    {
        var trader = Player(stock: 2);
        var other = Player(stock: 1);
        var world = World(trader, other);
        var own = world.PlaceOrder(trader.Id, "grain", "sell", 2, 10_100);
        AssertCode("self_trade", () => world.PlaceOrder(trader.Id, "grain", "buy", 1, 10_100));
        AdvanceTo(world, 7);
        world.PlaceOrder(other.Id, "grain", "sell", 1, 10_000);
        var incoming = world.PlaceOrder(trader.Id, "grain", "buy", 2, 10_200);
        Assert.Equal("cancelled", incoming.Status);
        Assert.Equal(1, incoming.Remaining);
        Assert.Equal(own with { Status = "open" }, Assert.Single(world.Orders(trader.Id)));
        Assert.Equal(10_000, Assert.Single(Trades(world, trader)).Price);
        Assert.Equal(989_950, world.Portfolio(trader.Id).AvailableCash);
    }

    [Fact]
    public void RejectedOrdersLeaveSnapshotUnchanged()
    {
        var buyer = Player(cash: 10_050);
        var world = World(buyer);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_000);
        var before = JsonSerializer.Serialize(world.Capture());
        AssertCode("insufficient_cash", () => world.PlaceOrder(buyer.Id, "grain", "buy", 1, 9_000));
        AssertCode("insufficient_inventory", () => world.PlaceOrder(buyer.Id, "grain", "sell", 1, 10_000));
        AssertCode("invalid_input", () => world.PlaceOrder(buyer.Id, "grain", "buy", 0, 10_000));
        AssertCode("invalid_input", () => world.PlaceOrder(buyer.Id, "grain", "hold", 1, 10_000));
        AssertCode("invalid_input", () => world.PlaceOrder(buyer.Id, "wood", "buy", 1, 10_000));
        AssertCode("player_not_found", () => world.Portfolio(Guid.Empty));
        Assert.Equal(before, JsonSerializer.Serialize(world.Capture()));
    }

    [Fact]
    public void LegacySnapshotPreservesPlayerStateAndGivesAllBotsStartingInventory()
    {
        var player = Guid.NewGuid();
        var snapshot = JsonSerializer.Deserialize<TradingSnapshot>($$$"""
            {
              "Hour": 8,
              "Markets": [
                {"Category":"grain","MidFen":10000,"MidFractionNanofen":500000000,"Bought":500,"Sold":1,"History":[{"Hour":8,"Price":10001}]},
                {"Category":"cloth","MidFen":15000,"History":[]},
                {"Category":"iron","MidFen":20000,"History":[]}
              ],
              "Players": [{"Id":"{{{player}}}","Portfolio":{"Cash":100000,"Holdings":[{"Category":"grain","Quantity":2}]},
                           "Trades":[{"Hour":5,"Category":"grain","Side":"buy","Quantity":2,"Price":10000,"Total":20000,"Cash":100000}]}],
              "Bots": [{"Cash":100000,"Holdings":[{"Category":"cloth","Quantity":3}]}]
            }
            """)!;
        var world = new TradingWorld(snapshot, replenishBots: true);
        Assert.Equal("continuous", world.Phase);
        Assert.Equal(10_001, Quote(world).PreviousClose);
        Assert.Equal(10_001, Quote(world).Price);
        Assert.Equal(100_000, world.Portfolio(player).AvailableCash);
        var position = Assert.Single(world.Portfolio(player).Holdings);
        Assert.Equal(2, position.AvailableQuantity);
        Assert.True(position.ValuationUsesLastPrice);
        Assert.Null(position.TotalCost);
        Assert.Null(Assert.Single(world.TradeHistory(player, 0, 10).Trades).Fee);
        Assert.Equal(10_001, Assert.Single(world.History("grain")).Price);
        var bots = world.Capture().Bots;
        Assert.Equal(10_000, bots.Length);
        Assert.Equal(snapshot.Bots[0].Cash, bots[0].Cash);
        Assert.All(bots, bot => Assert.Equal(StartingBotHoldings, bot.Holdings));
    }

    [Fact]
    public void BotInventoryMigrationResetsStockOnceAndKeepsActiveOrders()
    {
        var buyer = Player();
        var order = new TradingOrder(1, "grain", "sell", 4, 10_000, 4, "open", 7);
        var legacy = World(buyer).Capture() with
        {
            Hour = 7, BotStartingInventoryApplied = false,
            Bots = [new TradingPortfolio(100_000, [new("grain", 2_000), new("cloth", 3)])],
            Orders = [new(order, null, 0, 0)], LastOrderId = 1
        };
        var world = new TradingWorld(legacy);
        var migrated = world.Capture();
        Assert.True(migrated.BotStartingInventoryApplied);
        Assert.Equal(StartingBotHoldings, Assert.Single(migrated.Bots).Holdings);
        Assert.Equal(Assert.Single(legacy.Bots).Cash, Assert.Single(migrated.Bots).Cash);
        Assert.Equal(legacy.Orders, migrated.Orders);
        Assert.Equal(new TradingDepthLevel(10_000, 4), Assert.Single(Quote(world).Asks));

        Assert.Equal("filled", world.PlaceOrder(buyer.Id, "grain", "buy", 4, 10_000).Status);
        var restored = RoundTrip(world).Capture();
        TradingHolding[] afterSale = [new("grain", 996), new("cloth", 1_000), new("iron", 1_000)];
        Assert.Equal(afterSale, Assert.Single(restored.Bots).Holdings);
        Assert.Empty(restored.Orders!);
        Assert.Equal(4, Assert.Single(Assert.Single(restored.Players).Portfolio.Holdings).Quantity);
    }

    [Fact]
    public void ValuesAndAllocatesLargePositionsWithoutOverflow()
    {
        var unitCost = long.MaxValue - 10_000;
        var seller = Player(stock: int.MaxValue, cash: 0, cost: (decimal)unitCost * int.MaxValue);
        var buyer = Player(cash: long.MaxValue);
        var snapshot = World(seller, buyer).Capture();
        var price = long.MaxValue / 2;
        snapshot.Markets[0] = snapshot.Markets[0] with { MidFen = price, PreviousClose = price };
        var world = new TradingWorld(snapshot);
        var position = Assert.Single(world.Portfolio(seller.Id).Holdings);
        Assert.Equal((Int128)price * int.MaxValue, position.MarketValue);
        Assert.Equal(unitCost, position.AverageCost);
        AdvanceTo(world, 7);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, price);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, price);
        Assert.Equal((Int128)unitCost * (int.MaxValue - 1), Assert.Single(world.Portfolio(seller.Id).Holdings).TotalCost);
        var fill = Assert.Single(Trades(world, seller));
        Assert.Equal((Int128)price - fill.Fee - unitCost, fill.RealizedPnl);
    }

    [Fact]
    public void MinimumFenPriceCanTradeWithoutOverdrawingSellerOnFirstFee()
    {
        var seller = Player(stock: 2, cash: 49);
        var buyer = Player();
        var snapshot = World(seller, buyer).Capture();
        snapshot.Markets[0] = snapshot.Markets[0] with { MidFen = 1, PreviousClose = 1 };
        var world = new TradingWorld(snapshot);
        Assert.Equal((1L, 1L), (Quote(world).LowerLimit, Quote(world).UpperLimit));
        world.PlaceOrder(seller.Id, "grain", "sell", 2, 1);
        Assert.Equal(0, world.Portfolio(seller.Id).AvailableCash);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 1);
        AdvanceTo(world, 7);
        Assert.Equal(0, world.Portfolio(seller.Id).Cash);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 1);
        Assert.Equal(1, world.Portfolio(seller.Id).AvailableCash);
        Assert.Equal(new long?[] { 0, 50 }, Trades(world, seller).Select(trade => trade.Fee));
    }

    [Fact]
    public void FreshBotsTradeThroughOpeningBookAndContinueDeterministicallyFromSnapshot()
    {
        var world = new TradingWorld();
        var player = world.AddPlayer();
        var initial = world.Capture();
        Assert.Equal(1_000_000, world.Portfolio(player).Cash);
        Assert.Equal(10_000, world.BotPopulation);
        Assert.All(initial.Bots, bot => Assert.Equal(999_999_900L, bot.Cash));
        Assert.True(initial.BotStartingInventoryApplied);
        Assert.Empty(world.Portfolio(player).Holdings);
        Assert.All(initial.Bots, bot => Assert.Equal(StartingBotHoldings, bot.Holdings));
        AdvanceTo(world, 6);
        var waiting = world.Capture();
        Assert.NotEmpty(waiting.Orders!);
        Assert.All(waiting.Orders!, order => Assert.Equal(0, order.FilledNotional));
        Assert.All(waiting.Bots, bot => Assert.Equal(999_999_900L, bot.Cash));
        var restored = RoundTrip(world);
        AdvanceTo(world, 8);
        AdvanceTo(restored, 8);
        var after = world.Capture();
        Assert.All(world.Quotes(), quote => Assert.NotNull(quote.Open));
        Assert.Contains(after.Bots, bot => bot.Cash != 999_999_900L);
        Assert.All(after.Bots, bot => Assert.True(bot.Cash >= 0));
        foreach (var quote in world.Quotes())
        {
            Assert.Equal(Stock(initial, quote.Category), Stock(after, quote.Category));
            var chart = world.Chart(quote.Category);
            var turnover = Assert.IsType<TradingTurnover>(chart.Turnover);
            Assert.Equal(new[] { 6, 7, 8 }, chart.Intraday.Select(point => point.Hour));
            Assert.Equal(default(TradingTurnover), chart.Intraday[0].Turnover);
            var opening = Assert.IsType<TradingTurnover>(chart.Intraday[1].Turnover);
            var next = Assert.IsType<TradingTurnover>(chart.Intraday[2].Turnover);
            Assert.True(opening.Auction > 0);
            Assert.Equal(0, next.Auction);
            Assert.True(next.Buy + next.Sell > 0);
            Assert.Equal(new TradingTurnover(opening.Buy + next.Buy, opening.Sell + next.Sell, opening.Auction), turnover);
        }
        Assert.Equal(JsonSerializer.Serialize(after), JsonSerializer.Serialize(restored.Capture()));
    }

    [Fact]
    public void RetainsOnlyTheLatest720HourlyPointsAndNeverMovesPriceWithoutFills()
    {
        var world = World();
        AdvanceTo(world, 725);
        foreach (var quote in world.Quotes())
        {
            var history = world.History(quote.Category);
            Assert.Equal(720, history.Count);
            Assert.Equal(Enumerable.Range(6, 720).Select(hour => (long)hour), history.Select(point => point.Hour));
            Assert.All(history, point => Assert.Equal(quote.Price, point.Price));
        }
    }

    [Fact]
    public void ChartAggregatesAuctionAndContinuousFillsAndUpdatesTheCurrentHour()
    {
        var buyer = Player();
        var seller = Player(stock: 7);
        var zero = default(TradingTurnover);
        var world = World(buyer, seller);
        AdvanceTo(world, 5);
        Assert.Empty(world.Chart("grain").Intraday);
        Assert.Equal(default(TradingTurnover), world.Chart("grain").Turnover);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_100);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_100);
        world.PlaceOrder(buyer.Id, "grain", "buy", 2, 10_200);
        AdvanceTo(world, 6);
        var auction = world.Chart("grain");
        Assert.Equal(new TradingIntradayPoint(6, 10_000, zero), Assert.Single(auction.Intraday));
        Assert.Empty(auction.Candles);
        Assert.Equal(default(TradingTurnover), auction.Turnover);

        AdvanceTo(world, 7);
        var uncrossed = world.Chart("grain");
        var opening = new TradingTurnover(0, 0, 20_200);
        Assert.Equal(opening, uncrossed.Turnover);
        Assert.Equal(new TradingIntradayPoint(7, 10_100, opening), uncrossed.Intraday[^1]);
        Assert.Equal(new TradingCandle(0, 10_100, 10_100, 10_100, 10_100, opening, 10_000), Assert.Single(uncrossed.Candles));
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 9_800);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_600);
        Assert.Equal(opening, world.Chart("grain").Turnover);
        var buy = world.PlaceOrder(buyer.Id, "grain", "buy", 3, 10_700);
        Assert.Equal(("partial", 1), (buy.Status, buy.Remaining));
        Assert.Equal(new TradingTurnover(20_400, 0, 20_200), world.Chart("grain").Turnover);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_200);
        var chart = world.Chart("grain");
        var turnover = new TradingTurnover(20_400, 10_700, 20_200);
        Assert.Equal(turnover, chart.Turnover);
        Assert.Equal(new TradingIntradayPoint[] { new(6, 10_000, zero), new(7, 10_700, turnover) }, chart.Intraday);
        Assert.Equal(new TradingCandle(0, 10_100, 10_700, 9_800, 10_700, turnover, 10_000), Assert.Single(chart.Candles));
        Assert.Equal(new TradingHistoryPoint(7, 10_100), world.History("grain")[^1]);
        var cloth = world.Chart("cloth");
        Assert.Empty(cloth.Candles);
        Assert.Equal(default(TradingTurnover), cloth.Turnover);

        world = RoundTrip(world);
        Assert.Equal(chart.Intraday, world.Chart("grain").Intraday);
        Assert.Equal(chart.Candles, world.Chart("grain").Candles);
        Assert.Equal(chart.Turnover, world.Chart("grain").Turnover);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_700);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_700);
        var hourSeven = turnover with { Buy = 31_100 };
        Assert.Equal(new TradingIntradayPoint(7, 10_700, hourSeven), world.Chart("grain").Intraday[^1]);
        AdvanceTo(world, 8);
        Assert.Equal(new TradingIntradayPoint(8, 10_700, zero), world.Chart("grain").Intraday[^1]);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_300);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_300);
        AdvanceTo(world, 9);
        chart = world.Chart("grain");
        Assert.Equal(new TradingIntradayPoint[]
        {
            new(6, 10_000, zero), new(7, 10_700, hourSeven), new(8, 10_300, new(10_300, 0, 0)), new(9, 10_300, zero)
        }, chart.Intraday);
        Assert.Equal(new TradingTurnover(41_400, 10_700, 20_200), chart.Turnover);
        Assert.Equal(new TradingCandle(0, 10_100, 10_700, 9_800, 10_300, chart.Turnover, 10_000), Assert.Single(chart.Candles));
    }

    [Fact]
    public void ChartKeepsTodaysBaselineThroughCloseAndExpiresCandlesByGameDay()
    {
        var buyer = Player();
        var seller = Player(stock: 3);
        var world = World(buyer, seller);
        void Trade(long price)
        {
            world.PlaceOrder(seller.Id, "grain", "sell", 1, price);
            world.PlaceOrder(buyer.Id, "grain", "buy", 1, price);
        }

        AdvanceTo(world, 7);
        Trade(10_500);
        AdvanceTo(world, 23);
        Assert.Equal(10_500, Quote(world).PreviousClose);
        world = RoundTrip(world);
        var closed = world.Chart("grain");
        Assert.Equal(0, closed.Day);
        Assert.Equal(10_000, closed.PreviousClose);
        Assert.Equal(Enumerable.Range(6, 17), closed.Intraday.Select(point => point.Hour));
        Assert.Equal(new TradingIntradayPoint(22, 10_500, default(TradingTurnover)), closed.Intraday[^1]);
        Assert.Equal(new TradingTurnover(10_500, 0, 0), closed.Turnover);

        AdvanceTo(world, 24);
        var next = world.Chart("grain");
        Assert.Equal(1, next.Day);
        Assert.Equal(10_500, next.PreviousClose);
        Assert.Empty(next.Intraday);
        Assert.Equal(default(TradingTurnover), next.Turnover);
        Assert.Equal(closed.Candles, next.Candles);
        AdvanceTo(world, 24 + 7);
        Trade(10_600);
        AdvanceTo(world, 2 * 24 + 23);
        var quiet = world.Chart("grain");
        Assert.Equal(10_600, quiet.PreviousClose);
        Assert.Equal(Enumerable.Range(6, 17), quiet.Intraday.Select(point => point.Hour));
        Assert.All(quiet.Intraday, point =>
        {
            Assert.Equal(10_600, point.Price);
            Assert.Equal(default(TradingTurnover), point.Turnover);
        });
        Assert.Equal(new long[] { 0, 1 }, quiet.Candles.Select(candle => candle.Day));
        Assert.Equal(new long?[] { 10_000, 10_500 }, quiet.Candles.Select(candle => candle.PreviousClose));
        Assert.Equal(new TradingTurnover(10_600, 0, 0), quiet.Candles[^1].Turnover);
        Assert.Equal(default(TradingTurnover), quiet.Turnover);

        AdvanceTo(world, 29 * 24 + 7);
        Trade(10_700);
        Assert.Equal(new long[] { 0, 1, 29 }, world.Chart("grain").Candles.Select(candle => candle.Day));
        AdvanceTo(world, 30 * 24);
        var retained = RoundTrip(world).Chart("grain").Candles;
        Assert.Equal(new long[] { 1, 29 }, retained.Select(candle => candle.Day));
        Assert.Equal(new long?[] { 10_500, 10_600 }, retained.Select(candle => candle.PreviousClose));
    }

    [Fact]
    public void LegacyCandleReferencesUseThePreAuctionPriceWithoutInventingMissingHistory()
    {
        var snapshot = World().Capture();
        snapshot.Markets[0] = snapshot.Markets[0] with
        {
            MidFen = 10_500, PreviousClose = 10_500, DayPreviousClose = null,
            History = [new(24 + 6, 10_000), new(24 + 7, 10_400), new(48 + 7, 10_500)],
            Candles = [new(0, 10_000, 10_000, 10_000, 10_000), new(1, 10_400, 10_400, 10_400, 10_400),
                new(2, 10_500, 10_500, 10_500, 10_500)]
        };
        var world = new TradingWorld(snapshot with { Hour = 48 + 22 });
        Assert.Equal(new long?[] { null, 10_000, null }, world.Chart("grain").Candles.Select(candle => candle.PreviousClose));
        Assert.Equal(world.Chart("grain").Candles, RoundTrip(world).Chart("grain").Candles);
    }

    [Fact]
    public void ChartDoesNotInventCandlesForLegacyFillsOrLoseTheLegacyCloseBaseline()
    {
        var buyer = Player();
        var seller = Player(stock: 2);
        var original = World(buyer, seller);
        AdvanceTo(original, 7);
        original.PlaceOrder(seller.Id, "grain", "sell", 1, 10_400);
        original.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_400);

        var midSession = RestoreAsLegacy();
        Assert.Empty(midSession.Chart("grain").Intraday);
        Assert.Null(midSession.Chart("grain").Turnover);
        midSession.PlaceOrder(seller.Id, "grain", "sell", 1, 10_500);
        midSession.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_500);
        Assert.Equal(new TradingIntradayPoint(7, 10_500), Assert.Single(midSession.Chart("grain").Intraday));
        Assert.Empty(midSession.Chart("grain").Candles);
        Assert.Null(RoundTrip(midSession).Chart("grain").Turnover);

        AdvanceTo(original, 22);
        var closed = RestoreAsLegacy().Chart("grain");
        Assert.Equal(10_000, closed.PreviousClose);
        Assert.Empty(closed.Intraday);
        Assert.Empty(closed.Candles);
        Assert.Null(closed.Turnover);

        TradingWorld RestoreAsLegacy()
        {
            var snapshot = original.Capture();
            return new(snapshot with
            {
                Markets = snapshot.Markets.Select(market => market with
                {
                    DayPreviousClose = null, Intraday = null, Candles = null, Turnover = null
                }).ToArray()
            });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyIntradayTurnoverStaysUnknownEvenWhenTheDayTotalIsKnown(bool hasDailyTurnover)
    {
        var buyer = Player();
        var seller = Player(stock: 3);
        var world = World(buyer, seller);
        void Trade(long price)
        {
            world.PlaceOrder(seller.Id, "grain", "sell", 1, price);
            world.PlaceOrder(buyer.Id, "grain", "buy", 1, price);
        }

        AdvanceTo(world, 7);
        Trade(10_100);
        var snapshot = world.Capture();
        var grain = snapshot.Markets[0];
        snapshot.Markets[0] = grain with
        {
            Intraday = grain.Intraday!.Select(point => point with { Turnover = null }).ToArray(),
            Turnover = hasDailyTurnover ? grain.Turnover : null,
            Candles = grain.Candles!.Select(candle => candle with { Turnover = hasDailyTurnover ? candle.Turnover : null }).ToArray()
        };
        world = new(snapshot);
        Assert.All(world.Chart("grain").Intraday, point => Assert.Null(point.Turnover));
        Trade(10_200);
        world = RoundTrip(world);
        Assert.Equal(new TradingIntradayPoint[] { new(6, 10_000), new(7, 10_200) }, world.Chart("grain").Intraday);

        AdvanceTo(world, 8);
        Assert.Equal(default(TradingTurnover), world.Chart("grain").Intraday[^1].Turnover);
        Trade(10_300);
        var chart = RoundTrip(world).Chart("grain");
        Assert.Equal(new TradingIntradayPoint[] { new(6, 10_000), new(7, 10_200), new(8, 10_300, new(10_300, 0, 0)) }, chart.Intraday);
        TradingTurnover? daily = hasDailyTurnover ? new(30_600, 0, 0) : null;
        Assert.Equal(daily, chart.Turnover);
        Assert.Equal(daily, Assert.Single(chart.Candles).Turnover);
    }

    [Fact]
    public void LegacyCurrentCandleStaysUnknownThroughMoreFillsAndReloadUntilMidnight()
    {
        var buyer = Player();
        var seller = Player(stock: 2);
        var snapshot = World(buyer, seller).Capture();
        var yesterday = new TradingCandle(0, 10_000, 10_000, 10_000, 10_000);
        var today = new TradingCandle(1, 10_000, 10_000, 10_000, 10_000);
        // The current candle marks earlier fills even if the quote has no Open.
        snapshot.Markets[0] = snapshot.Markets[0] with { Candles = [yesterday, today], Turnover = null };
        var world = new TradingWorld(snapshot with { Hour = 24 + 7 });
        Assert.Null(world.Chart("grain").Turnover);
        Assert.Equal(default(TradingTurnover), world.Chart("cloth").Turnover);

        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_100);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_100);
        world = RoundTrip(world);
        var incomplete = world.Chart("grain");
        Assert.Null(incomplete.Turnover);
        Assert.Equal(new[] { yesterday, today with { High = 10_100, Close = 10_100, PreviousClose = 10_000 } }, incomplete.Candles);

        AdvanceTo(world, 48);
        Assert.Equal(default(TradingTurnover), world.Chart("grain").Turnover);
        AdvanceTo(world, 48 + 7);
        world.PlaceOrder(seller.Id, "grain", "sell", 1, 10_200);
        world.PlaceOrder(buyer.Id, "grain", "buy", 1, 10_200);
        var complete = RoundTrip(world).Chart("grain");
        Assert.Equal(new TradingTurnover(10_200, 0, 0), complete.Turnover);
        Assert.Equal(incomplete.Candles, complete.Candles[..2]);
        Assert.Equal(complete.Turnover, complete.Candles[^1].Turnover);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(6)]
    public void LegacyNewDayWithoutCurrentCandleStartsAtZeroEvenWithStaleOpen(int hourOfDay)
    {
        var snapshot = World().Capture();
        snapshot.Markets[0] = snapshot.Markets[0] with
        {
            Open = 10_000, Candles = [new TradingCandle(0, 10_000, 10_000, 10_000, 10_000)], Turnover = null
        };
        var chart = new TradingWorld(snapshot with { Hour = 24 + hourOfDay }).Chart("grain");
        Assert.Equal(default(TradingTurnover), chart.Turnover);
        Assert.Null(Assert.Single(chart.Candles).Turnover);
    }

    [Fact]
    public void MarketWideTurnoverCanExceedInt64EvenWhenIndividualFillsDoNot()
    {
        const long price = 5_000_000_000_000_000_000;
        var firstSeller = Player(stock: 1);
        var secondSeller = Player(stock: 1);
        var firstBuyer = Player(cash: long.MaxValue);
        var secondBuyer = Player(cash: long.MaxValue);
        var snapshot = World(firstSeller, secondSeller, firstBuyer, secondBuyer).Capture();
        snapshot.Markets[0] = snapshot.Markets[0] with { MidFen = price, PreviousClose = price };
        var world = new TradingWorld(snapshot with { Hour = 7 });
        world.PlaceOrder(firstSeller.Id, "grain", "sell", 1, price);
        world.PlaceOrder(secondSeller.Id, "grain", "sell", 1, price);
        world.PlaceOrder(firstBuyer.Id, "grain", "buy", 1, price);
        world.PlaceOrder(secondBuyer.Id, "grain", "buy", 1, price);

        var chart = RoundTrip(world).Chart("grain");
        Assert.Equal(new TradingTurnover((Int128)price * 2, 0, 0), chart.Turnover);
        Assert.Equal(chart.Turnover, Assert.Single(chart.Candles).Turnover);
        Assert.Equal(chart.Turnover, Assert.Single(chart.Intraday).Turnover);
    }

    private static TradingPlayerSnapshot Player(int stock = 0, long cash = 1_000_000, decimal? cost = null) =>
        new(Guid.NewGuid(), new(cash, stock == 0 ? [] : [new("grain", stock, cost)]));

    private static TradingWorld World(params TradingPlayerSnapshot[] players) => new(new TradingSnapshot(0,
        [new("grain", 10_000, 0, 0, 0, [new(0, 10_000)]), new("cloth", 15_000, 0, 0, 0, [new(0, 15_000)]),
         new("iron", 20_000, 0, 0, 0, [new(0, 20_000)])], players, []));

    private static TradingFill[] Trades(TradingWorld world, TradingPlayerSnapshot player) =>
        world.TradeHistory(player.Id, 0, int.MaxValue).Trades;

    private static TradingQuote Quote(TradingWorld world) => world.Quotes()[0];

    private static TradingWorld RoundTrip(TradingWorld world) =>
        new(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);

    private static readonly TradingHolding[] StartingBotHoldings = [new("grain", 1_000), new("cloth", 1_000), new("iron", 1_000)];

    private static int Stock(TradingSnapshot snapshot, string category) => snapshot.Bots
        .Sum(bot => bot.Holdings.FirstOrDefault(holding => holding.Category == category)?.Quantity ?? 0);

    private static void AdvanceTo(TradingWorld world, long hour)
    {
        while (world.Hour < hour) world.AdvanceHour();
    }

    private static void AssertCode(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<TradingException>(action).Code);
}
