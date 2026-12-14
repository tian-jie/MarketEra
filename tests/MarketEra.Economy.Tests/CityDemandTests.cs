using System.Text.Json;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public sealed class CityDemandTests
{
    [Fact]
    public void CityCollectsTaxPerResidentOncePerGameDayAtHourSeven()
    {
        var world = new TradingWorld(LivingRules.Default);
        world.AddPlayer(); // one active player -> ten residents -> 10 x 1000 fen per day
        AdvanceTo(world, 7);
        var city = world.CaptureCityState();
        Assert.Equal(10_000, city.Portfolio.Cash);
        var first = Assert.Single(city.Days);
        Assert.Equal((0L, 10, 10_000L), (first.Day, first.Residents, first.TaxFen));

        AdvanceTo(world, 8);
        Assert.Single(world.CaptureCityState().Days); // the city settles once per game day

        AdvanceTo(world, 31);
        var second = world.CaptureCityState();
        Assert.Equal(20_000, second.Portfolio.Cash);
        Assert.Equal(2, second.Days.Length);
        Assert.Equal((1L, 10, 10_000L), (second.Days[1].Day, second.Days[1].Residents, second.Days[1].TaxFen));
    }

    [Fact]
    public void OnlyRecentlyActivePlayersCountTowardCityResidents()
    {
        var config = CityDemandConfig.Default with
        {
            ResidentsPerPlayer = 3, ActivePlayerWindowDays = 1,
            Consumption = [new("ration", CityDemandMode.Daily)],
        };
        var world = new TradingWorld(LivingRules.Default with { City = config });
        var touched = world.AddPlayer();
        world.AddPlayer();
        AdvanceTo(world, 7);
        Assert.Equal(6, Assert.Single(world.CaptureCityState().Days).Residents);

        AdvanceTo(world, 31); // both players have been idle for 31 hours, beyond the 24-hour window
        Assert.Equal(0, world.CaptureCityState().Days[^1].Residents);

        world.TouchPlayer(touched);
        AdvanceTo(world, 55); // 24 hours since the touch is still inside the window
        Assert.Equal(3, world.CaptureCityState().Days[^1].Residents);
    }

    [Fact]
    public void CityConsumesOneRationPerResidentEachDay()
    {
        var world = World(cityStock: [("ration", 400)]);
        world.AddPlayer();
        AdvanceTo(world, 7);
        var first = Assert.Single(Assert.Single(world.CaptureCityState().Days).Items, item => item.Item == "ration");
        Assert.Equal((10, 10, 0, 390), (first.Demand, first.Consumed, first.Shortfall, first.StockAfter));
        Assert.Null(first.BuyOrderId); // 39 days of cover is above the 30-day stock ceiling

        AdvanceTo(world, 31);
        var second = Assert.Single(world.CaptureCityState().Days[^1].Items, item => item.Item == "ration");
        Assert.Equal((10, 10, 0, 380), (second.Demand, second.Consumed, second.Shortfall, second.StockAfter));
    }

    [Fact]
    public void CityRecordsConsumptionShortfallWhenStockIsInsufficient()
    {
        var world = World(cityStock: [("ration", 5)]);
        world.AddPlayer();
        AdvanceTo(world, 7);
        var ration = Assert.Single(Assert.Single(world.CaptureCityState().Days).Items, item => item.Item == "ration");
        Assert.Equal((10, 5, 5, 0), (ration.Demand, ration.Consumed, ration.Shortfall, ration.StockAfter));
    }

    [Fact]
    public void RandomCityConsumptionDrawsPerResidentPerDayAndIsReproducible()
    {
        var config = CityDemandConfig.Default with { ActivePlayerWindowDays = 10_000 };
        CityDayRecord[] Run()
        {
            var world = World(config, cityStock:
                [("ration", 100_000), ("fine-ration", 100_000), ("clothes", 100_000), ("fine-clothes", 100_000)]);
            world.AddPlayer();
            AdvanceTo(world, 90 * 24); // settlements for days 0..89
            return world.CaptureCityState().Days;
        }

        var days = Run();
        Assert.Equal(90, days.Length);
        foreach (var day in days)
        {
            Assert.Equal(10, day.Residents);
            Assert.Equal(10, Assert.Single(day.Items, item => item.Item == "ration").Demand);
            foreach (var name in new[] { "fine-ration", "clothes", "fine-clothes" })
            {
                var item = Assert.Single(day.Items, entry => entry.Item == name);
                Assert.InRange(item.Demand, 0, 10); // one draw per resident per day
                Assert.Equal(item.Demand, item.Consumed);
                Assert.Equal(0, item.Shortfall);
                Assert.Null(item.BuyOrderId); // the seeded stock never triggers procurement
            }
        }

        int Total(string name) => days.Sum(day => day.Items.Single(item => item.Item == name).Demand);
        Assert.InRange(Total("fine-ration"), 20, 120); // expectation 90 x 10 / 15 = 60
        Assert.InRange(Total("clothes"), 5, 80); // expectation 90 x 10 / 30 = 30
        Assert.InRange(Total("fine-clothes"), 0, 20); // expectation 90 x 10 / 300 = 3
        Assert.Equal(JsonSerializer.Serialize(days), JsonSerializer.Serialize(Run())); // the hour-seeded RNG replays exactly
    }

    [Fact]
    public void CityBuysTheFullGapAtAPremiumWhenStockCoverIsLow()
    {
        var world = World(RationOnly());
        world.AddPlayer();
        AdvanceTo(world, 7);
        var ration = Assert.Single(Assert.Single(world.CaptureCityState().Days).Items);
        Assert.Equal((10, 0, 10, 0), (ration.Demand, ration.Consumed, ration.Shortfall, ration.StockAfter));
        Assert.NotNull(ration.BuyOrderId);
        Assert.Equal(300, ration.BuyQuantity); // the full gap to 30 days of stock at maximum urgency
        Assert.Equal(880, ration.BuyLimitPrice); // 800 x (1 + 1.0 x 1000 bps), clamped to the daily band
    }

    [Fact]
    public void CityBuysLittleAtASmallPremiumNearTheStockCeiling()
    {
        var world = World(RationOnly(), cityStock: [("ration", 290)]);
        world.AddPlayer();
        AdvanceTo(world, 7);
        var ration = Assert.Single(Assert.Single(world.CaptureCityState().Days).Items);
        Assert.Equal(280, ration.StockAfter);
        Assert.NotNull(ration.BuyOrderId);
        Assert.Equal(2, ration.BuyQuantity); // only the small remaining gap
        Assert.Equal(808, ration.BuyLimitPrice); // 800 x (1 + 0.1 x 1000 bps)
    }

    [Fact]
    public void CityPlacesNoOrderOnceStockCoverReachesTheMaximum()
    {
        var full = World(RationOnly(), cityStock: [("ration", 310)]);
        full.AddPlayer();
        AdvanceTo(full, 7);
        var ration = Assert.Single(Assert.Single(full.CaptureCityState().Days).Items);
        Assert.Equal(300, ration.StockAfter);
        Assert.Null(ration.BuyOrderId);
        Assert.Equal(0, ration.BuyQuantity);
        Assert.Equal(0, ration.BuyLimitPrice);

        var oneShort = World(RationOnly(), cityStock: [("ration", 309)]);
        oneShort.AddPlayer();
        AdvanceTo(oneShort, 7);
        var bought = Assert.Single(Assert.Single(oneShort.CaptureCityState().Days).Items);
        Assert.Equal((1, 800L), (bought.BuyQuantity, bought.BuyLimitPrice)); // one day short of the ceiling still orders
    }

    [Fact]
    public void MarketableCityBuyFillsAgainstAPlayerAskAndRaisesCityStock()
    {
        var seller = Player(("ration", 50));
        var world = World(RationOnly(), players: [seller]);
        world.PlaceOrder(seller.Id, "ration", "sell", 50, 850);
        AdvanceTo(world, 7);

        var city = world.CaptureCityState();
        var ration = Assert.Single(city.Days.Single().Items);
        Assert.Equal(50, ration.StockAfter);
        Assert.Equal(300, ration.BuyQuantity);
        Assert.NotNull(ration.BuyOrderId);
        Assert.Equal(50, city.Portfolio.Holdings.Single().Quantity);
        Assert.Equal(50, city.Batches.Sum(batch => batch.Quantity));
        Assert.Equal(850, Assert.Single(city.Trades).Price); // filled at the resting ask
        var sold = Assert.Single(world.TradeHistory(seller.Id, 0, 10).Trades);
        Assert.Equal(("sell", 50, 850L), (sold.Side, sold.Quantity, sold.Price));
    }

    [Fact]
    public void CityNeverPlacesSellOrdersEvenWhenOverstocked()
    {
        var config = new CityDemandConfig(Consumption:
        [
            new("ration", CityDemandMode.Daily), // heavily overstocked
            new("clothes", CityDemandMode.Daily), // starved, so the city keeps buying
        ]);
        var trader = Player(("ration", 500));
        var world = World(config, players: [trader], cityStock: [("ration", 10_000), ("grain", 500)]);
        while (world.Hour < 3 * 24)
        {
            world.AdvanceHour();
            if (world.Hour % 24 == 7)
            {
                // Aggressive bids all day tempt any city sale of the spare grain or rations.
                world.PlaceOrder(trader.Id, "grain", "buy", 100, 110);
                world.PlaceOrder(trader.Id, "ration", "buy", 100, 880);
            }
            Assert.All((world.Capture().Orders ?? []).Where(order => order.City),
                order => Assert.Equal("buy", order.Order.Side));
        }

        var city = world.CaptureCityState();
        Assert.Equal(3, city.Days.Length);
        Assert.All(city.Days, day =>
        {
            Assert.Null(day.Items.Single(item => item.Item == "ration").BuyOrderId); // overstocked only cuts buy intent
            Assert.NotNull(day.Items.Single(item => item.Item == "clothes").BuyOrderId);
        });
        Assert.Equal(9_970, city.Portfolio.Holdings.Single(holding => holding.Category == "ration").Quantity);
        Assert.Empty(city.Trades);
    }

    [Fact]
    public void CityDemandConfigValidationRejectsDuplicateAndMalformedRules()
    {
        static void Invalid(CityDemandConfig config) =>
            Assert.Equal("invalid_city_rules", Assert.Throws<TradingException>(config.Validate).Code);

        Invalid(new(Consumption: [new("ration", CityDemandMode.Daily), new("ration", CityDemandMode.Daily)]));
        Invalid(new(Consumption: [new("ration", CityDemandMode.Daily, MinStockDays: 0)]));
        Invalid(new(Consumption: [new("ration", CityDemandMode.Daily, MinStockDays: 30, MaxStockDays: 10)]));
        Invalid(new(Consumption: [new("ration", CityDemandMode.Daily, AmountPerResident: 0)]));
        Invalid(new(Consumption: [new("ration", CityDemandMode.Random, IntervalDays: 1)]));
        Invalid(new(Consumption: [new("ration", CityDemandMode.Random, IntervalDays: 15, AmountPerResident: -1)]));
        Invalid(new(ProcurementPremiumBps: -1, Consumption: [new("ration", CityDemandMode.Daily)]));
        Invalid(new(ProcurementPremiumBps: 10_001, Consumption: [new("ration", CityDemandMode.Daily)]));
        Invalid(new(ActivePlayerWindowDays: 0, Consumption: [new("ration", CityDemandMode.Daily)]));
        Invalid(new(Consumption: null));
        CityDemandConfig.Default.Validate();
    }

    [Fact]
    public void LivingRulesValidationRejectsCityRulesForUnknownOrHousingItems()
    {
        var defaults = LivingRules.Default;
        var unknown = defaults with
        {
            City = defaults.City! with { Consumption = [new("ghost", CityDemandMode.Daily)] },
        };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(unknown.Validate).Code);

        var housing = defaults with
        {
            Housing = HousingConfig.Defaults(32_500, 325_000),
            Catalog = [.. defaults.Catalog, new("loft", "Loft", LivingItemKind.Housing, 1_000, 100, 1)],
            Recipes = [.. defaults.Recipes, new("loft", 1, 4, 10, [new("wood", 3), new("grain", 1)])],
            City = defaults.City! with { Consumption = [new("loft", CityDemandMode.Daily)] },
        };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(housing.Validate).Code);

        var duplicates = defaults with
        {
            City = defaults.City! with
            {
                Consumption = [new("ration", CityDemandMode.Daily), new("ration", CityDemandMode.Daily)],
            },
        };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(duplicates.Validate).Code);
    }

    [Fact]
    public void CityStateSurvivesSnapshotRoundTrip()
    {
        var seller = Player(("ration", 50));
        var world = World(RationOnly(), players: [seller], cityStock: [("ration", 100)]);
        world.PlaceOrder(seller.Id, "ration", "sell", 50, 850);
        AdvanceTo(world, 31); // two settlements; the city takes the ask on the first day

        var before = world.CaptureCityState();
        Assert.Equal(2, before.Days.Length);
        Assert.NotEmpty(before.Trades);
        Assert.NotEmpty(before.Portfolio.Holdings);

        var restored = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(restored.CaptureCityState()));

        AdvanceTo(restored, 55);
        Assert.Equal(3, restored.CaptureCityState().Days.Length);
    }

    [Fact]
    public void CityRetainsAtMost365DayRecords()
    {
        var world = World(RationOnly());
        AdvanceTo(world, 365 * 24 + 7);
        var days = world.CaptureCityState().Days;
        Assert.Equal(365, days.Length);
        Assert.Equal(1, days[0].Day);
        Assert.Equal(365, days[^1].Day);
    }

    private static CityDemandConfig RationOnly() => new(Consumption:
        [new("ration", CityDemandMode.Daily, MinStockDays: 10, MaxStockDays: 30)]);

    private static TradingPlayerSnapshot Player(params (string Item, int Quantity)[] stock) =>
        new(Guid.NewGuid(), new(1_000_000, stock.Select(entry => new TradingHolding(entry.Item, entry.Quantity)).ToArray()));

    // Seed city cash/stock and player accounts through a snapshot: fills transfer whole batches,
    // so every holding is backed by a batch just like production would create.
    private static TradingWorld World(CityDemandConfig? city = null, long cityCash = 10_000_000,
        TradingPlayerSnapshot[]? players = null, (string Item, int Quantity)[]? cityStock = null)
    {
        cityStock ??= [];
        players ??= [];
        var batch = 0L;
        var livingPlayers = players.Select(player => new LivingPlayerSnapshot(player.Id, new LivingAccountSnapshot(
            player.Portfolio.Holdings.Select(holding => new LivingBatch(++batch, holding.Category, holding.Quantity,
                0, player.Id, "production", [])).ToArray(),
            null, [], null, [], new LivingStatus(55, 0, 0, 0, 1, 0, 0, 0, 0)))).ToArray();
        var cityBatches = cityStock.Select(entry => new LivingBatch(++batch, entry.Item, entry.Quantity,
            0, null, "production", [])).ToArray();
        var cityState = new CitySnapshot(new TradingPortfolio(cityCash,
            cityStock.Select(entry => new TradingHolding(entry.Item, entry.Quantity)).ToArray()), cityBatches, [], []);
        return new TradingWorld(new TradingSnapshot(0, [], players, [], Living: new LivingSnapshot(
            LivingRules.Default with { City = city ?? CityDemandConfig.Default }, livingPlayers, batch, 0, City: cityState)));
    }

    private static void AdvanceTo(TradingWorld world, long hour)
    {
        while (world.Hour < hour) world.AdvanceHour();
    }
}
