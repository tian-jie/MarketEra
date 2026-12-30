using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public sealed class LivingEconomyTests
{
    [Fact]
    public void CityWarehouseFlowsCountImmediateDistributionAndResetAtMidnight()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var seller = Guid.NewGuid();
        var living = seed.Living!;
        var world = new TradingWorld(seed with
        {
            Players = [.. seed.Players, new(seller, new(0, [new("ration", 200), new("clothes", 200)]))],
            Bots = [],
            Living = living with
            {
                Bots = [],
                Players = [.. living.Players, new(seller, new(
                    [LivingBatch.Legacy(living.LastBatchId + 1, "ration", 200, 0),
                     LivingBatch.Legacy(living.LastBatchId + 2, "clothes", 200, 0)], null, []))],
                LastBatchId = living.LastBatchId + 2,
            },
        });
        AdvanceTo(world, 7);
        var bought = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in new[] { "ration", "clothes" })
        {
            var bid = world.Quotes().Single(quote => quote.Category == item).Bid!.Value;
            var cityBid = world.Capture().Orders!.Single(order => order.Order.Category == item).Order;
            var available = Assert.Single(world.Capture().Players.Single(player => player.Id == seller).Portfolio.Holdings
                .Where(holding => holding.Category == item)).Quantity;
            bought[item] = Math.Min(cityBid.Remaining, available);
            Assert.Equal(0, world.PlaceOrder(seller, item, "sell", bought[item], bid).Remaining);
        }

        world = new TradingWorld(world.Capture());
        var firstClothes = TradingWorld.CityDailyClothingDemand(1);
        AdvanceTo(world, 24);
        Assert.Equal(new CityWarehouseFlows(bought["ration"], 160, bought["clothes"], firstClothes,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0), world.CompletedCityWarehouseFlows());
        Assert.Equal(40, world.CityOverview()!.Warehouse.Single(stock => stock.Item == "ration").Quantity);
        Assert.Equal(16, world.CityOverview()!.Warehouse.Single(stock => stock.Item == "clothes").Quantity);

        var secondClothes = TradingWorld.CityDailyClothingDemand(25);
        AdvanceTo(world, 48);
        Assert.Equal(new CityWarehouseFlows(0, 40, 0, Math.Min(16, secondClothes),
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0), world.CompletedCityWarehouseFlows());
    }

    [Fact]
    public void CityOverviewReportsResidentsAndWarehouseDemand()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var world = new TradingWorld(seed with
        {
            Players = [buyer with { Portfolio = buyer.Portfolio with
            {
                Holdings = [new("ration", 3_200), new("clothes", 240)],
            } }],
            Living = seed.Living! with
            {
                City = seed.Living.City! with { RationsNeeded = 40, ClothesNeeded = 120 },
            },
        });

        var overview = Assert.IsType<TradingCityOverview>(world.CityOverview());
        Assert.Equal((0, 160), (overview.Hour, overview.Population));
        Assert.Equal(7, overview.Warehouse.Length);
        Assert.Equal(new CityWarehouseStock("ration", 3_200, 160m, 40, 4_800), overview.Warehouse.Single(stock => stock.Item == "ration"));
        Assert.Equal(new CityWarehouseStock("clothes", 240, 16m, 120, 480), overview.Warehouse.Single(stock => stock.Item == "clothes"));
        Assert.Equal(0.16m, overview.Warehouse.Single(stock => stock.Item == "decoration").DailyDemand);
        Assert.Equal("00000000-0000-0000-0000-000000000001", overview.CityId);
        Assert.Null(new TradingWorld(LivingRules.Default).CityOverview());
    }

    [Fact]
    public void PopulationMixRescalesWarehouseStockWithoutChangingTheLockedCycle()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var world = new TradingWorld(seed with
        {
            Players = [buyer with { Portfolio = buyer.Portfolio with
            {
                Holdings = [new("ration", 3_200), new("clothes", 240), new("decoration", 16)],
            } }],
            Living = seed.Living! with
            {
                City = seed.Living.City! with { RationsNeeded = 40, ClothesNeeded = 12 },
            },
        });
        world.SetPopulationParameters(80, 10_000);
        var overview = world.CityOverview()!;
        Assert.Equal(160, overview.Population);
        Assert.Equal(40, overview.Warehouse.Single(stock => stock.Item == "ration").PendingDemand);
        Assert.Equal(1_600, overview.Warehouse.Single(stock => stock.Item == "ration").Quantity);
        Assert.Equal(120, overview.Warehouse.Single(stock => stock.Item == "clothes").Quantity);
        Assert.Equal(8, overview.Warehouse.Single(stock => stock.Item == "decoration").Quantity);
    }

    [Fact]
    public void ResidentCountLocksFromActivePlayersAndBotTargetAtEachRationHour()
    {
        var now = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var world = TradingWorld.CreateCityWorld();
        world.SetPopulationParameters(80, 10_000);
        world.NoteActivePlayers(now, [now.AddHours(-1), now.AddHours(-20)]);
        world.AdvanceHour();
        Assert.Equal(82, world.CityOverview()!.Population);

        world.NoteActivePlayers(now, [now.AddHours(-1), now.AddHours(-20), now]);
        world.AdvanceHour();
        Assert.Equal(82, world.CityOverview()!.Population);

        var half = TradingWorld.CreateCityWorld();
        half.SetPopulationParameters(0, 5_000);
        half.NoteActivePlayers(now, [now.AddHours(-1)]);
        half.AdvanceHour();
        Assert.Equal(1, half.CityOverview()!.Population);

        var defaults = TradingWorld.CreateCityWorld();
        defaults.AdvanceHour();
        Assert.Equal(160, defaults.CityOverview()!.Population);

        var stale = TradingWorld.CreateCityWorld();
        stale.SetPopulationParameters(80, 10_000);
        stale.NoteActivePlayers(now, [now.AddHours(-169)]);
        stale.AdvanceHour();
        Assert.Equal(80, stale.CityOverview()!.Population);
    }

    [Fact]
    public void ClothingAndRationBidsScaleWithLockedPopulation()
    {
        Assert.Equal(TradingWorld.CityDailyClothingDemand(1), TradingWorld.CityDailyClothingDemand(1, 160));
        Assert.Equal(TradingWorld.CityDailyClothingDemand(25), TradingWorld.CityDailyClothingDemand(25, 160));
        long scaledHour = 1;
        while (TradingWorld.CityDailyClothingDemand(scaledHour) != 16) scaledHour += 24;
        Assert.Equal(8, TradingWorld.CityDailyClothingDemand(scaledHour, 80));

        var seeded = TradingWorld.CreateCityWorld();
        seeded.SetPopulationParameters(80, 10_000);
        var seed = seeded.Capture();
        var world = new TradingWorld(seed with { Bots = [], Living = seed.Living! with { Bots = [] } });
        AdvanceTo(world, 7);
        var overview = world.CityOverview()!;
        Assert.Equal(80, overview.Population);
        Assert.Equal((8, 240), (
            overview.Warehouse.Single(stock => stock.Item == "clothes").DailyDemand,
            overview.Warehouse.Single(stock => stock.Item == "clothes").ReserveTarget));
        Assert.Equal(160, world.Capture().Orders!.Single(order => order.Order.Category == "ration").Order.Quantity);
    }

    [Fact]
    public void ExpandingAnExistingCityPreservesJobsAndOnlySeedsNewBotsOnce()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var world = new TradingWorld(seed with
        {
            Bots = seed.Bots[..100],
            Living = seed.Living! with { Bots = seed.Living!.Bots[..100] },
        });
        AdvanceTo(world, 7);
        var before = world.Capture();
        Assert.Contains(before.Living!.Bots, bot => bot.Job is not null);
        Assert.True(world.ExpandCityBots());
        var after = world.Capture();
        Assert.Equal(160, after.Bots.Length);
        Assert.Equal(160, after.Living!.Bots.Length);
        Assert.Equal(before.Bots.Select(bot => bot.Cash), after.Bots[..100].Select(bot => bot.Cash));
        Assert.Equal(before.Living.Bots.Select(bot => bot.Job?.Item), after.Living.Bots[..100].Select(bot => bot.Job?.Item));
        Assert.All(after.Bots[100..], bot => Assert.Equal(300_000, bot.Cash));
        Assert.False(new TradingWorld(after).ExpandCityBots());
    }

    [Fact]
    public void LoweringTheBotTargetSleepsBotsAndWakingThemKeepsTheirCash()
    {
        var world = TradingWorld.CreateCityWorld();
        AdvanceTo(world, 8);
        var before = world.Capture();
        var working = Array.FindIndex(before.Living!.Bots, bot => bot.Job is not null);
        Assert.InRange(working, 0, 159);
        var completes = before.Living.Bots[working].Job!.CompletesHour;
        var cash = before.Bots[90].Cash;
        var holdings = before.Bots[90].Holdings;

        world.SetPopulationParameters(80, 10_000);
        var sleeping = world.Capture();
        Assert.Equal(160, sleeping.Bots.Length);
        Assert.All(sleeping.Living!.Bots.Take(80), bot => Assert.False(bot.Dormant));
        Assert.All(sleeping.Living.Bots.Skip(80), bot => Assert.True(bot.Dormant));
        Assert.DoesNotContain(sleeping.Orders ?? [], order =>
            TradingParticipantIds.TryGetBotIndex(order.PlayerId, out var index) && index >= 80);
        Assert.Equal(cash, sleeping.Bots[90].Cash);
        Assert.Equal(holdings, sleeping.Bots[90].Holdings);

        world.SetPopulationParameters(100, 10_000);
        var woken = world.Capture();
        Assert.Equal(160, woken.Bots.Length);
        Assert.All(woken.Living!.Bots.Take(100), bot => Assert.False(bot.Dormant));
        Assert.All(woken.Living.Bots.Skip(100), bot => Assert.True(bot.Dormant));
        Assert.Equal(cash, woken.Bots[90].Cash);

        world.SetPopulationParameters(0, 10_000);
        AdvanceTo(world, completes);
        var finished = world.Capture().Living!.Bots[working];
        Assert.True(finished.Dormant);
        Assert.Null(finished.Job);
        Assert.DoesNotContain(finished.Batches, batch => batch.Status == LivingProductionStatus.Queued);
    }

    [Fact]
    public void CityAndBotsTradeBothResidentGoodsWithoutPlayerOrders()
    {
        var world = TradingWorld.CreateCityWorld();
        AdvanceTo(world, 7 * 24);
        var state = world.Capture();
        var city = state.Living!.City!;
        Assert.InRange(city.RationsConsumed, 1, 7 * 160);
        Assert.InRange(city.ClothesConsumed, 1, 2 * 160);
        Assert.Equal(0, Assert.Single(state.Players).Portfolio.Cash);
    }

    [Fact]
    public void CityFundsTheShortfallOnFillsAndKeepsBuyingAfterRestoreWithZeroCash()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        Assert.Equal(160, seed.Bots.Length);
        Assert.All(seed.Bots, bot => Assert.Equal(300_000, bot.Cash));
        Assert.Null(seed.Living!.Rules.Housing);
        var buyer = Assert.Single(seed.Players);
        Assert.Equal(0, buyer.Portfolio.Cash);
        var world = new TradingWorld(seed with { Bots = [], Living = seed.Living with { Bots = [] } });
        var seller = world.AddPlayer();
        world = new TradingWorld(world.Capture() with
        {
            Players = [buyer with { Portfolio = buyer.Portfolio with { Cash = 3_460 } },
                new(seller, new(0, [new("ration", 3)]), [])],
            Living = seed.Living with
            {
                Bots = [],
                Players = [.. seed.Living.Players, new(seller, new(
                    [LivingBatch.Legacy(1_000, "ration", 3, 0)], null, []))]
            }
        });
        Assert.Empty(world.GetLiving(seller).Houses);
        Assert.Equal("housing_disabled", Assert.Throws<TradingException>(() =>
            world.ActLiving(seller, "rent-house", null, "1", 1, 1)).Code);
        AdvanceTo(world, 7);
        var cityBid = world.Capture().Orders!.Single(order => order.Order.Category == "ration").Order;
        Assert.Equal((320, 3_410L), (cityBid.Quantity, cityBid.LimitPrice));
        Assert.Equal(3_460, world.Capture().Players.Single(player => player.Id == buyer.Id).Portfolio.Cash);
        var order = world.PlaceOrder(seller, "ration", "sell", 2, 3_410);
        Assert.Equal(0, order.Remaining);
        Assert.Equal(6_770, world.Portfolio(seller).Cash);
        var saved = world.Capture();
        Assert.Equal(2, saved.Living!.City!.RationsConsumed);
        Assert.Equal(158, saved.Living.City.RationsNeeded);
        Assert.Empty(saved.Players.Single(player => player.Id == buyer.Id).Portfolio.Holdings);
        Assert.Equal(0, saved.Players.Single(player => player.Id == buyer.Id).Portfolio.Cash);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(saved))!);
        Assert.Equal(0, world.PlaceOrder(seller, "ration", "sell", 1, 3_410).Remaining);
        AdvanceTo(world, 24);
        var dayOne = world.Capture().Living!.City!;
        Assert.Equal((160, 157, TradingWorld.CityDailyClothingDemand(1), 3L, 0L),
            (dayOne.Population, dayOne.RationsNeeded, dayOne.ClothesNeeded, dayOne.RationsConsumed, dayOne.ClothesConsumed));
        AdvanceTo(world, 25);
        var dayTwo = world.Capture().Living!.City!;
        Assert.Equal((160, 160, TradingWorld.CityDailyClothingDemand(25), 3L, 0L),
            (dayTwo.Population, dayTwo.RationsNeeded, dayTwo.ClothesNeeded, dayTwo.RationsConsumed, dayTwo.ClothesConsumed));
        Assert.Equal(0, world.Capture().Players.Single(player => player.Id == buyer.Id).Portfolio.Cash);
    }

    [Theory]
    [InlineData("ration", 1_600, 3_100, 3_410L, 160)]
    [InlineData("ration", 2_400, 6_200, 6_355L, 160)]
    [InlineData("ration", 3_200, 3_100, 3_100L, 160)]
    [InlineData("ration", 4_000, 3_100, 2_945L, 160)]
    [InlineData("ration", 4_640, 3_100, 2_821L, 160)]
    [InlineData("ration", 4_800, 3_100, null, 0)]
    [InlineData("ration", 1_600, 6_200, 6_510L, 160)]
    [InlineData("ration", 1_600, 9_300, 9_300L, 160)]
    [InlineData("ration", 1_600, 10_000, 10_000L, 160)]
    [InlineData("ration", 4_000, 2_015, 1_965L, 160)]
    [InlineData("ration", 4_000, 930, 930L, 160)]
    [InlineData("ration", 4_000, 900, 900L, 160)]
    [InlineData("ration", 1_600, 900, 990L, 160)]
    [InlineData("ration", 4_000, 9_300, 8_835L, 160)]
    [InlineData("clothes", 320, 30_808, 30_808L, 16)]
    [InlineData("clothes", 480, 30_808, null, 0)]
    public void CityBidDampensPriceMovesAwayFromValueBasedOnStock(string item, int stock, long previousClose,
        long? expectedPrice, int expectedQuantity)
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var city = Assert.Single(seed.Living!.Players);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [],
            Markets = seed.Markets.Select(market => market.Category == item
                ? market with { PreviousClose = previousClose, DayPreviousClose = previousClose } : market).ToArray(),
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new(item, stock)] } }],
            Living = seed.Living with
            {
                Bots = [],
                Players = [city with { State = city.State with
                    { Batches = [LivingBatch.Legacy(1_000, item, stock, 0)] } }]
            }
        });

        world.AdvanceHour();

        var bid = world.Capture().Orders!.SingleOrDefault(order => order.Order.Category == item)?.Order;
        Assert.Equal(expectedPrice, bid?.LimitPrice);
        Assert.Equal(expectedQuantity, bid?.Remaining ?? 0);
    }

    [Fact]
    public void CityProcurementUsesOneDayReserveSliceAndAuctionLifecycle()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var city = Assert.Single(seed.Living!.Players);
        var empty = new TradingWorld(seed with
        {
            Hour = 5,
            Bots = [],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [] } }],
            Living = seed.Living with
            {
                Bots = [],
                Players = [city with { State = city.State with { Batches = [] } }],
                City = seed.Living.City! with { RationsNeeded = 160 },
            },
        });
        AdvanceTo(empty, 6);
        var auctionBid = empty.Capture().Orders!.Single(order => order.Order.Category == "ration").Order;
        Assert.Equal(320, auctionBid.Remaining);
        AdvanceTo(empty, 7);
        var afterUncross = empty.Capture().Orders!.Single(order => order.Order.Category == "ration").Order;
        Assert.Equal(auctionBid.Id, afterUncross.Id);
        Assert.True(afterUncross.Remaining > 0);

        var full = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new("ration", 4_800)] } }],
            Living = seed.Living with
            {
                Bots = [],
                Players = [city with { State = city.State with
                    { Batches = [LivingBatch.Legacy(1_000, "ration", 4_800, 0)] } }],
            },
        });
        full.AdvanceHour();
        Assert.Null(full.Capture().Orders!.SingleOrDefault(order => order.Order.Category == "ration"));

        var partialGap = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new("ration", 4_760)] } }],
            Living = seed.Living with
            {
                Bots = [],
                Players = [city with { State = city.State with
                    { Batches = [LivingBatch.Legacy(1_000, "ration", 4_760, 0)] } }],
            },
        });
        partialGap.AdvanceHour();
        Assert.Equal(40, partialGap.Capture().Orders!.Single(order => order.Order.Category == "ration").Order.Remaining);

        AdvanceTo(empty, 22);
        Assert.DoesNotContain(empty.Capture().Orders!, order => order.Order.Category == "ration");
    }

    [Fact]
    public void CityBuysAtTheRestingAskAndConsumesSurplusInLaterWindowsAfterRestore()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var seller = Guid.NewGuid();
        var world = new TradingWorld(seed with
        {
            Bots = [],
            Players = [buyer, new(seller, new(0, [new("ration", 350)]), [])],
            Living = seed.Living! with
            {
                Bots = [],
                Players = [.. seed.Living.Players, new(seller, new(
                    [LivingBatch.Legacy(1_000, "ration", 350, 0)], null, []))]
            }
        });
        AdvanceTo(world, 6);
        world.PlaceOrder(seller, "ration", "sell", 350, 3_100);
        AdvanceTo(world, 7);
        Assert.Equal(3_100, world.Quotes().Single(quote => quote.Category == "ration").Price);

        var saved = world.Capture();
        var fills = saved.Players.Single(player => player.Id == seller).Trades!.OrderBy(fill => fill.Hour).ToArray();
        Assert.Equal(350, fills.Sum(fill => fill.Quantity));
        Assert.All(fills, fill => Assert.Equal(3_100L, fill.Price));
        Assert.Equal(190, Assert.Single(saved.Players.Single(player => player.Id == buyer.Id).Portfolio.Holdings).Quantity);
        Assert.Equal((0, 160L), (saved.Living!.City!.RationsNeeded, saved.Living.City.RationsConsumed));
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(saved))!);
        AdvanceTo(world, 25);
        Assert.Equal(30, Assert.Single(world.Capture().Players.Single(player => player.Id == buyer.Id).Portfolio.Holdings).Quantity);
        Assert.Equal(320, world.Capture().Living!.City!.RationsConsumed);
        AdvanceTo(world, 49);
        Assert.Empty(world.Capture().Players.Single(player => player.Id == buyer.Id).Portfolio.Holdings);
        Assert.Equal(130, world.Capture().Living!.City!.RationsNeeded);
        AdvanceTo(world, 73);
        Assert.Equal(160, world.Capture().Living!.City!.RationsNeeded);
        Assert.Equal(350, world.Capture().Living!.City!.RationsConsumed);
    }

    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 169, 97)]
    public void CityClothesDemandIsDailyAndDoesNotRefillOnUpgrade(bool legacy, int nextRefresh, int alreadyConsumed)
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var city = Assert.Single(seed.Living!.Players);
        var stock = LivingBatch.Completed(1, "clothes", 190, 0);
        var rules = seed.Living.Rules;
        if (legacy)
            rules = rules with { Catalog = rules.Catalog.Select(item => item.Kind == LivingItemKind.Clothing
                ? item with { DurabilityHours = 100 } : item).ToArray() };
        var world = new TradingWorld(seed with
        {
            Hour = legacy ? 155 : 0,
            Bots = [],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new("clothes", stock.Quantity)] } }],
            Living = seed.Living with
            {
                Rules = rules,
                Players = [city with { State = city.State with { Batches = [stock] } }],
                Bots = [],
                City = legacy ? new(160, 0, 30, 0, alreadyConsumed) : seed.Living.City
            }
        });

        Assert.All(world.LivingRules.Catalog.Where(item => item.Kind == LivingItemKind.Clothing),
            item => Assert.Equal(240, item.DurabilityHours));
        if (legacy) Assert.Equal(30, world.Capture().Living!.City!.ClothesNeeded);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        AdvanceTo(world, nextRefresh - 1);
        Assert.Equal(alreadyConsumed, world.Capture().Living!.City!.ClothesConsumed);
        if (legacy) Assert.Equal(30, world.Capture().Living!.City!.ClothesNeeded);

        world.AdvanceHour();
        var demand = TradingWorld.CityDailyClothingDemand(nextRefresh);
        Assert.InRange(demand, 8, 24);
        var saved = world.Capture();
        Assert.Equal(alreadyConsumed + demand, saved.Living!.City!.ClothesConsumed);
        Assert.Equal(0, saved.Living.City.ClothesNeeded);
        Assert.NotEqual(TradingWorld.CityDailyClothingDemand(1), TradingWorld.CityDailyClothingDemand(25));
    }

    [Fact]
    public void LegacyCityKeepsItsPopulationUntilTheNextDemandHour()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var world = new TradingWorld(seed with
        {
            Hour = 155,
            Bots = [],
            Living = seed.Living! with
            {
                Bots = [],
                City = new(160, 12, 30, 4, 7),
                BotTarget = 80,
            },
        });

        AdvanceTo(world, 168);
        var before = world.Capture().Living!.City!;
        Assert.Equal((160, 12, 30, 4L, 7L), (before.Population, before.RationsNeeded, before.ClothesNeeded,
            before.RationsConsumed, before.ClothesConsumed));

        world.AdvanceHour();
        var after = world.Capture().Living!.City!;
        var clothes = TradingWorld.CityDailyClothingDemand(169, 80);
        Assert.Equal((80, 80, clothes), (after.Population, after.RationsNeeded, after.ClothesNeeded));
        Assert.NotEqual(160, clothes);
        Assert.Equal((4L, 7L), (after.RationsConsumed, after.ClothesConsumed));
    }

    [Fact]
    public void BotFundsTheSameGoalByGatheringAndWaitsForAnActualSale()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var world = new TradingWorld(seed with
        {
            Hour = 6,
            Bots = [new(0, [])],
            Living = seed.Living! with { Bots = [new([], null, [], BotProductionTarget: "ration")] }
        });
        var customer = world.AddPlayer();
        AdvanceTo(world, 7);
        var saving = Assert.Single(world.Capture().Living!.Bots);
        Assert.True(saving.BotFunding);
        Assert.Equal("ration", saving.BotProductionTarget);
        Assert.Equal("grain", saving.Job!.Item);
        Assert.Equal(0, Assert.Single(world.Capture().Bots).Cash);
        world = new TradingWorld(world.Capture());
        while (Assert.Single(world.Capture().Bots).Cash < 1_000 && world.Hour < 22)
        {
            foreach (var category in new[] { "grain", "wood", "iron", "cloth" })
            {
                var ask = world.Quotes().Single(quote => quote.Category == category).Asks.FirstOrDefault();
                if (ask is not null) world.PlaceOrder(customer, category, "buy", (int)ask.Quantity, ask.Price);
            }
            world.AdvanceHour();
        }
        var resumed = Assert.Single(world.Capture().Living!.Bots);
        Assert.False(resumed.BotFunding);
        Assert.Equal("ration", resumed.BotProductionTarget);
        Assert.Equal("grain", resumed.Job!.Item);
    }

    [Fact]
    public void LaunchBotsHaveTwoDistinctQuoteThresholdsAndResetWhenTheBidDisappears()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [seed.Bots[0], seed.Bots[1]],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = [new("ration", 4_800)] } }],
            Living = seed.Living! with
            {
                Bots = [seed.Living.Bots[0], seed.Living.Bots[1]],
                Players = [new(buyer.Id, new([LivingBatch.Legacy(1_000, "ration", 4_800, 0)], null, []))]
            },
            Markets = seed.Markets.Select(market => market.Category == "ration"
                ? market with { PreviousClose = 3_300, DayPreviousClose = 3_300 } : market).ToArray()
        });
        var customer = world.AddPlayer();
        TradingOrder? order = null;
        for (var target = 8; target <= 9; target++)
        {
            AdvanceTo(world, target - 1);
            order = world.PlaceOrder(customer, "ration", "buy", 100, 3_564);
            AdvanceTo(world, target);
        }
        var bots = world.Capture().Living!.Bots;
        Assert.Contains(new BotQuoteStreak("ration", 2), bots[0].BotQuoteStreaks!);
        Assert.DoesNotContain(bots[1].BotQuoteStreaks!, streak => streak.Item == "ration");
        foreach (var resting in world.Orders(customer)) world.CancelOrder(customer, resting.Id);
        AdvanceTo(world, world.Hour + 2);
        Assert.All(world.Capture().Living!.Bots, bot =>
            Assert.DoesNotContain(bot.BotQuoteStreaks!, streak => streak.Item == "ration"));
        world.PlaceOrder(customer, "ration", "buy", 100, 3_630);
        AdvanceTo(world, 16);
        bots = world.Capture().Living!.Bots;
        Assert.Contains(new BotQuoteStreak("ration", 2), bots[0].BotQuoteStreaks!);
        Assert.DoesNotContain(bots[1].BotQuoteStreaks!, streak => streak.Item == "ration");
    }

    [Fact]
    public void BotIgnoresItsOwnDiscountedAskButOtherBotsObserveIt()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var quote = new TradingOrder(1, "grain", "sell", 5, 92, 5, "open", 7);
        var seller = seed.Living!.Bots[0] with { Batches = [LivingBatch.Legacy(1_000, "grain", 5, 0)] };
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [new(300_000, [new("grain", 5)]), seed.Bots[1], seed.Bots[2]],
            Orders = [new(quote, TradingParticipantIds.BotPlayerId(0), 0)],
            Living = seed.Living with { Bots = [seller, seed.Living.Bots[1], seed.Living.Bots[2]] },
        });
        world.AdvanceHour();
        var bots = world.Capture().Living!.Bots;
        Assert.DoesNotContain(bots[0].BotQuoteStreaks!, streak => streak.Item == "grain");
        Assert.DoesNotContain(bots[1].BotQuoteStreaks!, streak => streak.Item == "grain");
        Assert.Contains(new BotQuoteStreak("grain", -1), bots[2].BotQuoteStreaks!);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(92)]
    public void RationBotGathersInsteadOfBuyingAnExistingGrainAskWithoutASustainedDiscount(int grainAsk)
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [seed.Bots[0], new(300_000, [new("grain", 12)])],
            Orders = [new(new(1, "grain", "sell", 12, grainAsk, 12, "open", 7), TradingParticipantIds.BotPlayerId(1), 0)],
            Living = seed.Living! with
            {
                Bots = [seed.Living.Bots[0] with { BotProductionTarget = "ration", BotQuoteStreaks = [new("grain", -1)] },
                    seed.Living.Bots[1] with { Batches = [LivingBatch.Legacy(1_000, "grain", 12, 0)] }]
            }
        });

        world.AdvanceHour();

        var bot = world.Capture().Living!.Bots[0];
        Assert.Equal("grain", bot.Job!.Item);
        Assert.Equal("ration", bot.BotProductionTarget);
    }

    [Fact]
    public void HighCityRationBidDoesNotInterruptJobsOrReleaseRationsReservedForClothes()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var job = new LivingJob("cloth", 4, 7, 9, 0, null, 0);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [new(300_000, [new("ration", 2)]), new(300_000, [new("ration", 2)])],
            Markets = seed.Markets.Select(market => market.Category == "ration"
                ? market with { PreviousClose = 8_904, DayPreviousClose = 8_904 } : market).ToArray(),
            Living = seed.Living! with
            {
                City = seed.Living.City! with { RationsNeeded = 160 },
                Bots = [new([LivingBatch.Legacy(1_000, "ration", 2, 0)], job, [],
                            BotProductionTarget: "clothes", BotQuoteStreaks: [new("ration", 1)]),
                        new([LivingBatch.Legacy(1_001, "ration", 2, 0)], job, [],
                            BotQuoteStreaks: [new("ration", 3)])]
            }
        });

        world.AdvanceHour();

        var state = world.Capture().Living!;
        Assert.All(state.Bots, bot => Assert.Equal("cloth", bot.Job!.Item));
        Assert.Equal("clothes", state.Bots[0].BotProductionTarget);
        Assert.True(state.Bots[0].Batches.Sum(batch => batch.Quantity) >= 1);
        Assert.DoesNotContain(world.Capture().Orders!,
            order => order.PlayerId == TradingParticipantIds.BotPlayerId(0) && order.Order.Category == "ration" && order.Order.Side == "sell");
        Assert.InRange(world.Capture().Bots[1].Holdings.Single(holding => holding.Category == "ration").Quantity, 1, 2);
        Assert.InRange(state.City!.RationsConsumed, 1, 2);
    }

    [Fact]
    public void BotRanksSellCandidatesByBidTimesPlacedQuantity()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [new(300_000, [new("ration", 20), new("grain", 50)])],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = FullCityWarehouseHoldings() } }],
            Orders = [],
            Markets = seed.Markets.Select(market => market.Category switch
            {
                "ration" => market with { PreviousClose = 3_100, DayPreviousClose = 3_100 },
                "grain" => market with { PreviousClose = 700, DayPreviousClose = 700 },
                _ => market,
            }).ToArray(),
            Living = seed.Living! with
            {
                Bots = [new(
                    [LivingBatch.Legacy(1_000, "ration", 20, 0),
                     LivingBatch.Legacy(1_001, "grain", 50, 0)], null, [])]
            }
        });
        var customer = world.AddPlayer();
        world.PlaceOrder(customer, "ration", "buy", 100, 3_100);
        world.PlaceOrder(customer, "grain", "buy", 100, 770);

        world.AdvanceHour();

        var snapshot = world.Capture();
        Assert.Equal(20, snapshot.Bots[0].Holdings.Single(holding => holding.Category == "ration").Quantity);
        Assert.Equal(45, snapshot.Bots[0].Holdings.Single(holding => holding.Category == "grain").Quantity);
        var grainBid = snapshot.Orders!.Single(order => order.Order.Category == "grain" && order.Order.Side == "buy");
        Assert.Equal(95, grainBid.Order.Remaining);
    }

    [Fact]
    public void CommittedShortageUsesRaisedWillingPriceBeforeSignalThreshold()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var cityPlayer = Assert.Single(seed.Living!.Players);
        var seller = Guid.NewGuid();
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [seed.Bots[0]],
            Orders = [],
            Players = [buyer, new(seller, new(0, [new("grain", 12)]), [])],
            Markets = seed.Markets.Select(market => market.Category == "grain"
                ? market with { PreviousClose = 100, DayPreviousClose = 100 } : market).ToArray(),
            Living = seed.Living with
            {
                Players =
                [
                    cityPlayer,
                    new(seller, new([LivingBatch.Legacy(1_002, "grain", 12, 0)], null, []))
                ],
                Bots = [seed.Living.Bots[0] with { BotProductionTarget = "ration", BotQuoteStreaks = [] }]
            }
        });
        world.PlaceOrder(seller, "grain", "sell", 12, 105);

        world.AdvanceHour();

        var snapshot = world.Capture();
        var grainAsk = snapshot.Orders!.Single(order => order.Order.Category == "grain" && order.Order.Side == "sell");
        Assert.Equal(105, grainAsk.Order.LimitPrice);
        Assert.Equal(7, grainAsk.Order.Quantity - grainAsk.Order.Remaining);
        Assert.Equal(7, snapshot.Bots[0].Holdings.Single(holding => holding.Category == "grain").Quantity);
        Assert.DoesNotContain(snapshot.Living!.Bots[0].BotQuoteStreaks!, streak => streak.Item == "grain");
    }

    [Fact]
    public void FundingBotSellsSurplusRationsIntoTheCityBid()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [new(300_000, [new("ration", 5)])],
            Living = seed.Living! with
            {
                City = seed.Living.City! with { RationsNeeded = 160 },
                Bots = [new([LivingBatch.Legacy(1_000, "ration", 5, 0)], null, [],
                    BotProductionTarget: "clothes", BotFunding: true, BotFundingStockMark: 5)]
            }
        });

        world.AdvanceHour();

        Assert.Equal(4, world.Capture().Bots[0].Holdings.Single(holding => holding.Category == "ration").Quantity);
    }

    [Fact]
    public void FundingClearsTargetAfterSixQuietTradingHours()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var city = Assert.Single(seed.Living!.Players);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Bots = [new(0, [])],
            Orders = [],
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = FullCityWarehouseHoldings() } }],
            Markets = seed.Markets.Select(market => market with { PreviousClose = 100, DayPreviousClose = 100 }).ToArray(),
            Living = seed.Living with
            {
                Players = [city with { State = city.State with
                    { Batches = [
                        LivingBatch.Legacy(1_000, "ration", 4_800, 0),
                        LivingBatch.Legacy(1_001, "clothes", 480, 0)] } }],
                Bots = [new([], null, [], BotProductionTarget: "ration", BotFunding: true, BotFundingIdleHours: 5,
                    BotFundingStockMark: 0)]
            }
        });

        world.AdvanceHour();

        var bot = Assert.Single(world.Capture().Living!.Bots);
        Assert.False(bot.BotFunding);
        Assert.Null(bot.BotProductionTarget);
        Assert.Equal(0, bot.BotFundingIdleHours);
        Assert.Null(bot.BotFundingStockMark);
    }

    [Fact]
    public void CurrentRationChainCapacityForOneHundredBotsAndTwentyFourHoursIsDocumented()
    {
        var recipes = LivingRules.Default.Recipes.ToDictionary(recipe => recipe.Item);
        var grain = recipes["grain"];
        var ration = recipes["ration"];
        var farmTool = recipes["farm-tool"];
        var wood = recipes["wood"];
        var iron = recipes["iron"];
        var farmToolItem = LivingRules.Default.Catalog.Single(item => item.Id == "farm-tool");
        const int botHours = 100 * Constants.TicksPerDay;

        var conversionOnly = botHours / ration.Hours;
        var grainPerRation = ration.Inputs.Single(input => input.Item == "grain").Quantity;
        var toolDurabilityPerRation = ration.ToolHours!.Value;
        var completeChain = Enumerable.Range(1, conversionOnly)
            .Select(rations =>
            {
                var tools = (int)Math.Ceiling((double)rations * toolDurabilityPerRation /
                                              farmToolItem.DurabilityHours);
                var grainBatches = (int)Math.Ceiling((double)rations * grainPerRation / grain.Quantity);
                var woodBatches = (int)Math.Ceiling((double)tools *
                    farmTool.Inputs.Single(input => input.Item == "wood").Quantity / wood.Quantity);
                var ironBatches = (int)Math.Ceiling((double)tools *
                    farmTool.Inputs.Single(input => input.Item == "iron").Quantity / iron.Quantity);
                var hours = grainBatches * grain.Hours + rations * ration.Hours +
                            woodBatches * wood.Hours + ironBatches * iron.Hours +
                            tools * farmTool.Hours;
                return (rations, tools, grainBatches, hours);
            })
            .Last(result => result.hours <= botHours);

        Assert.Equal(1_200, conversionOnly);
        Assert.Equal((525, 11, 1_260, 2_398), completeChain);
        Assert.Equal(1_050, completeChain.rations * toolDurabilityPerRation);
        Assert.Equal(14_400, conversionOnly * grainPerRation);
    }

    [Fact]
    public void SnapshotsWithoutLivingEconomyAreRejected()
    {
        var snapshot = TradingWorld.CreateCityWorld().Capture() with { Living = null };
        var failure = Assert.Throws<InvalidOperationException>(() => new TradingWorld(snapshot));
        Assert.Contains("legacy world", failure.Message);
    }

    [Fact]
    public void LivingCatalogHasReferencePricesAndNoRetroactiveHistory()
    {
        var world = new TradingWorld(LivingRules.DefaultWithHousing);
        Assert.Equal(100, world.BotPopulation);
        foreach (var (item, price) in new (string, long)[] {
            ("grain", 100), ("wood", 125), ("cloth", 125), ("iron", 250),
            ("ration", 3_100), ("fine-ration", 33_050), ("farm-tool", 5_400), ("work-tool", 5_400),
            ("clothes", 30_808), ("fine-clothes", 116_116), ("jewelry", 148_100), ("decoration", 174_516),
            ("fine-furnishing", 401_048), ("house-plain", 5_428_480), ("house-luxury", 16_285_440)
        })
        {
            Assert.Equal(price, world.LivingRules!.Catalog.Single(product => product.Id == item).InitialPrice);
            Assert.Equal(price, world.Quotes().Single(quote => quote.Category == item).Price);
            Assert.Empty(world.History(item));
        }
        Assert.All(world.Capture().Bots, bot => Assert.InRange(bot.Cash, 10_000, 28_000));
        Assert.Equal(100, new TradingWorld(world.Capture()).BotPopulation);
    }

    [Fact]
    public void RawWorkIsUngatedAndEditsDoNotChangeExistingMarketsOrInFlightJobs()
    {
        var (world, player) = QuietWorld(LivingRules.Default, cash: 0);
        var job = Assert.IsType<LivingJob>(Act(world, player, "produce", "grain").Job);
        Assert.Equal(5, job.Quantity);
        Assert.Equal(1, job.CompletesHour);
        Assert.Equal(0, Stock(world, player, "grain"));
        var queued = Assert.Single(Act(world, player, "produce", "iron", 2).QueuedBatches());
        Act(world, player, "cancel-work", reference: queued.WorkId.ToString(CultureInfo.InvariantCulture));
        var quote = world.Quotes()[0];
        var rules = world.LivingRules!;
        rules.Catalog[0] = rules.Catalog[0] with { InitialPrice = 999 };
        rules.Recipes[0] = rules.Recipes[0] with { Quantity = 9, Hours = 2 };
        world.UpdateLivingRules(rules with { Catalog = [.. rules.Catalog, new("salt", "Salt", LivingItemKind.Raw, 250)],
            Recipes = [.. rules.Recipes, new("salt", 5, 1, 0, [])] });
        rules.Recipes[0] = rules.Recipes[0] with { Quantity = 100 };
        Assert.Equal(9, world.LivingRules!.Recipes[0].Quantity);
        Assert.Equal(quote.Price, world.Quotes()[0].Price);
        Assert.Equal(quote.PreviousClose, world.Quotes()[0].PreviousClose);
        Assert.Empty(world.History("salt"));
        Assert.Throws<TradingException>(() => world.UpdateLivingRules(LivingRules.Default));
        AdvanceTo(world, 1);
        Assert.Equal(5, Stock(world, player, "grain"));
        var nextJob = Assert.IsType<LivingJob>(Act(world, player, "produce", "grain").Job);
        Assert.Equal((9, 3L), (nextJob.Quantity, nextJob.CompletesHour));
    }

    [Fact]
    public void QueuedWorkExecutesInOrderPerBatchAndRestoresWithoutPreconsumingInputs()
    {
        var (world, player) = QuietWorld();
        Act(world, player, "produce", "wood", 6);
        var queuedWood = Assert.Single(Act(world, player, "produce", "wood", 6).QueuedBatches());
        Assert.Equal("wood", queuedWood.Item);
        Act(world, player, "produce", "iron", 3);
        var queued = Act(world, player, "craft", "farm-tool", 2);
        Assert.Equal(new[] { "wood", "iron", "farm-tool" }, queued.QueuedBatches().Select(work => work.Item));
        Assert.Equal(1_000_000, queued.Cash);

        var json = JsonSerializer.Serialize(world.Capture());
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(json)!);
        AdvanceTo(world, 1);
        Assert.Equal(6, Stock(world, player, "wood"));
        Assert.Equal("wood", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 2);
        Assert.Equal(12, Stock(world, player, "wood"));
        Assert.Equal("iron", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 3);
        Assert.Equal("farm-tool", world.GetLiving(player).Job!.Item);
        Assert.Equal(998_000, world.GetLiving(player).Cash);
        AdvanceTo(world, 7);
        Assert.Equal(2, Stock(world, player, "farm-tool"));
        Assert.Equal(998_000, world.GetLiving(player).Cash);
        var done = world.GetLiving(player);
        Assert.Null(done.Job);
        Assert.Empty(done.QueuedBatches());
        Assert.Empty(done.WorkFailures!);
        Assert.Equal(2, Stock(world, player, "farm-tool"));
    }

    [Fact]
    public void QueueSkipsFailedTasksAndCanCancelOnlyWaitingTasks()
    {
        var (world, player) = QuietWorld();
        var start = Act(world, player, "produce", "wood", 6);
        Act(world, player, "craft", "ration", 5);
        var view = Act(world, player, "produce", "iron", 3);
        var cancelled = Act(world, player, "produce", "cloth", 4).QueuedBatches().Last();
        Assert.Equal("work_not_queued", Assert.Throws<TradingException>(() =>
            Act(world, player, "cancel-work", reference: start.RunningBatch()!.WorkId.ToString(CultureInfo.InvariantCulture))).Code);
        Act(world, player, "cancel-work", reference: cancelled.WorkId.ToString(CultureInfo.InvariantCulture));
        AdvanceTo(world, 1);
        view = world.GetLiving(player);
        Assert.Equal("iron", view.Job!.Item);
        var failure = Assert.Single(view.WorkFailures!);
        Assert.Equal(("ration", 5, "insufficient_inventory"), (failure.Item, failure.RemainingBatches, failure.Reason));
        Assert.Empty(view.QueuedBatches());
        AdvanceTo(world, 2);
        Assert.Equal(3, Stock(world, player, "iron"));
        Assert.Equal(0, Stock(world, player, "cloth"));
        Assert.Empty(Act(world, player, "clear-work-failures").WorkFailures!);
    }

    [Fact]
    public void FailedQueuedBatchDoesNotBlockFollowingQueuedBatch()
    {
        var (world, player) = QuietWorld();
        Act(world, player, "produce", "cloth", 4);
        Act(world, player, "craft", "clothes", 3);
        Act(world, player, "produce", "grain", 8);
        AdvanceTo(world, 1);
        var view = world.GetLiving(player);
        Assert.Equal("grain", view.Job!.Item);
        Assert.Equal(("clothes", 3, "insufficient_inventory"),
            (Assert.Single(view.WorkFailures!).Item, view.WorkFailures![0].RemainingBatches, view.WorkFailures[0].Reason));
        Assert.Empty(view.QueuedBatches());
    }

    [Fact]
    public void QueueLimitCountsWaitingBatchesNotEntriesOrTheRunningBatch()
    {
        var (world, player) = QuietWorld();
        Act(world, player, "produce", "grain", 8);
        for (var i = 0; i < 1000; i++)
            Act(world, player, "produce", "grain", 8);
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(world, player, "produce", "wood", 6)).Code);
        world.AdvanceHour();
        Assert.Equal(1000, Act(world, player, "produce", "wood", 6).QueuedBatches().Count());
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(world, player, "produce", "grain", 8)).Code);
    }

    [Fact]
    public void LegacyRunningJobCompletesBeforeNewQueue()
    {
        var (world, player) = QuietWorld();
        Act(world, player, "produce", "grain");
        var snapshot = world.Capture();
        var living = snapshot.Living!;
        var saved = Assert.Single(living.Players);
        var legacy = saved.State with { Job = saved.State.Job! with { Quantity = 16, CompletesHour = 2 } };
        world = new TradingWorld(snapshot with { Living = living with { Players = [saved with { State = legacy }] } });
        Act(world, player, "produce", "wood");
        AdvanceTo(world, 1);
        Assert.Equal(0, Stock(world, player, "grain"));
        AdvanceTo(world, 2);
        Assert.Equal(16, Stock(world, player, "grain"));
        Assert.Equal("wood", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 3);
        Assert.Equal(6, Stock(world, player, "wood"));
    }

    [Fact]
    public void ValidationRejectsRawGatesAndCyclicDependencies()
    {
        var rules = LivingRules.Default;
        rules.Recipes[0] = rules.Recipes[0] with { Fee = 1 };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
        rules = LivingRules.Default;
        var tool = Array.FindIndex(rules.Recipes, r => r.Item == "farm-tool");
        rules.Recipes[tool] = rules.Recipes[tool] with { Inputs = [new("ration", 1)] };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
    }

    [Fact]
    public void PartialTradeWritesMatchingLedgerBatchesWithoutProvenance()
    {
        var (world, seller) = QuietWorld();
        var buyer = world.AddPlayer();
        Work(world, seller, "produce", "grain");
        AdvanceTo(world, 7);
        var ask = world.PlaceOrder(seller, "grain", "sell", 5, 100);
        world.PlaceOrder(buyer, "grain", "buy", 2, 100);
        Assert.Equal(3, Assert.Single(world.Orders(seller)).Remaining);
        var sellerBatch = Assert.Single(world.GetLiving(seller).Batches, batch => batch.Item == "grain" && batch.Quantity == 2);
        var buyerBatch = Assert.Single(world.GetLiving(buyer).Batches);
        Assert.Equal((2, sellerBatch.FinishedHour, buyerBatch.FinishedHour), (buyerBatch.Quantity, sellerBatch.FinishedHour, buyerBatch.FinishedHour));
        Assert.Null(Assert.Single(world.TradeHistory(buyer, 0, 1).Trades).Batches);
        world.CancelOrder(seller, ask.Id);
        Work(world, buyer, "produce", "wood");
        Work(world, buyer, "produce", "iron");
        Work(world, buyer, "craft", "farm-tool");
        var job = Assert.IsType<LivingJob>(Act(world, buyer, "craft", "ration").Job);
        Assert.Equal(99, Assert.Single(world.GetLiving(buyer).Assets).RemainingHours);
        var restored = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        Assert.Equal(job.CompletesHour, restored.GetLiving(buyer).Job!.CompletesHour);
        AdvanceTo(restored, job.CompletesHour);
        Assert.Contains(restored.GetLiving(buyer).Batches, batch => batch.Item == "ration" && batch.Quantity == 1 && batch.FinishedHour is not null);
    }

    [Fact]
    public void FoodAndClothingAreNotConsumedAndMealOrdersAreNotCreated()
    {
        var (world, owner) = QuietWorld(CompactTestRules());
        var other = world.AddPlayer();
        MakeRations(world, owner, 2);
        Work(world, owner, "produce", "cloth");
        Work(world, owner, "craft", "clothes");
        AdvanceTo(world, 30);
        var before = world.GetLiving(owner);
        var otherCash = world.GetLiving(other).Cash;
        world.PlaceOrder(owner, "ration", "sell", 1, 800);

        foreach (var action in new[] { "eat", "equip", "unequip", "use-luxury", "stop-luxury" })
            Assert.Equal("invalid_input", Assert.Throws<TradingException>(() => Act(world, owner, action)).Code);
        AdvanceTo(world, world.Hour + 72);

        var after = world.GetLiving(owner);
        Assert.Equal(before.Inventory.Select(item => item.Quantity), after.Inventory.Select(item => item.Quantity));
        Assert.Equal(before.Batches.Select(batch => batch.Id), after.Batches.Select(batch => batch.Id));
        Assert.Equal(before.Cash, after.Cash);
        Assert.Equal(otherCash, world.GetLiving(other).Cash);
        Assert.Empty(world.TradeHistory(other, 0, 10).Trades);
        var response = JsonSerializer.SerializeToElement(after, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        foreach (var removed in new[] { "status", "skills", "foodPolicy", "equippedClothingId", "lastMealBatches", "lastLuxuryUse" })
            Assert.False(response.TryGetProperty(removed, out _), removed);
    }

    [Fact]
    public void RobotDoesNotEquipClothingOrUseItsFoodForItself()
    {
        var seed = new TradingWorld(LivingRules.Default).Capture();
        var worn = new LivingAsset(1, "clothes", 100, 240);
        var world = new TradingWorld(seed with
        {
            Bots = [new(0, [new("fine-ration", 1)])],
            Living = seed.Living! with { Bots = [seed.Living.Bots[0] with { Assets = [worn] }] }
        });

        AdvanceTo(world, 72);

        var bot = Assert.Single(world.Capture().Living!.Bots);
        Assert.Equal(100, Assert.Single(bot.Assets).RemainingHours);
        Assert.DoesNotContain(bot.Batches, batch => batch.Item == "clothes");
    }

    [Fact]
    public void ManufacturingDoesNotRequireOrIncreaseLegacySkills()
    {
        var (world, player) = QuietWorld(CompactTestRules());
        var saved = world.Capture();
        var state = Assert.Single(saved.Living!.Players);
        LivingSkill[] historical = [new("wood", 7)];
        world = new TradingWorld(saved with { Living = saved.Living with
        {
            Players = [state with { State = state.State with { Skills = historical } }]
        } });

        Work(world, player, "produce", "cloth", 2);
        Work(world, player, "produce", "iron");
        Work(world, player, "craft", "fine-clothes");

        Assert.Equal(1, Stock(world, player, "fine-clothes"));
        Assert.Equal(historical, Assert.Single(world.Capture().Living!.Players).State.Skills);
    }

    [Fact]
    public void NewRulesFieldsAreAdditiveForOlderLivingSnapshots()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var olderBotJson = """{"Batches":[],"Job":null,"Assets":[],"BotProductionTarget":"ration","BotFunding":true}""";
        var olderBot = JsonSerializer.Deserialize<LivingAccountSnapshot>(olderBotJson)!;
        var restored = new TradingWorld(seed with
        {
            Living = seed.Living! with { Bots = [olderBot] },
            Bots = [new(3_000_000, [])],
        });
        var bot = Assert.Single(restored.Capture().Living!.Bots);
        Assert.Equal(0, bot.BotFundingIdleHours);
        Assert.Null(bot.BotFundingStockMark);
        Assert.True(bot.BotFunding);
        Assert.Equal("ration", bot.BotProductionTarget);
        Assert.False(bot.Dormant);

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var olderLiving = JsonNode.Parse(JsonSerializer.Serialize(seed.Living, web))!.AsObject();
        olderLiving.Remove("botTarget");
        olderLiving.Remove("residentRatioTenThousandths");
        olderLiving["bots"]![0]!.AsObject().Remove("dormant");
        var living = JsonSerializer.Deserialize<LivingSnapshot>(olderLiving.ToJsonString(), web)!;
        Assert.Equal((160, 10_000, false), (living.BotTarget, living.ResidentRatioTenThousandths, living.Bots[0].Dormant));
        var roundTrip = new TradingWorld(seed with { Living = living }).Capture().Living!;
        Assert.Equal((160, 10_000), (roundTrip.BotTarget, roundTrip.ResidentRatioTenThousandths));
        Assert.All(roundTrip.Bots, item => Assert.False(item.Dormant));

        var (world, player) = QuietWorld();
        var snapshot = world.Capture();
        var defaults = world.LivingRules!;
        var luxuries = defaults.Catalog.Where(item => item.Kind == LivingItemKind.Luxury).Select(item => item.Id).ToHashSet();
        var olderRules = defaults with { Catalog = defaults.Catalog.Where(item => !luxuries.Contains(item.Id)).ToArray(),
            Recipes = defaults.Recipes.Where(recipe => !luxuries.Contains(recipe.Item)).ToArray() };
        var restoredRules = olderRules;
        world = new TradingWorld(snapshot with { Markets = snapshot.Markets.Where(market => !luxuries.Contains(market.Category)).ToArray(),
            Living = snapshot.Living! with { Rules = restoredRules } });
        Assert.DoesNotContain(world.GetLiving(player).Catalog, item => item.Kind == LivingItemKind.Luxury);
        world.UpdateLivingRules(defaults);
        Assert.Equal(3, world.GetLiving(player).Catalog.Count(item => item.Kind == LivingItemKind.Luxury));
        Assert.All(luxuries, item => Assert.Empty(world.History(item)));
    }

    [Fact]
    public void ExpiringLuxuryCancelsSellOrdersBeforeMatchingAndKeepsUnexpiredBatches()
    {
        var (world, player) = QuietWorld();
        var buyer = world.AddPlayer();
        Work(world, player, "produce", "wood", 2);
        Work(world, player, "produce", "cloth", 2);
        Work(world, player, "craft", "clothes");
        Work(world, player, "craft", "decoration", 2);
        Assert.Equal(2, Stock(world, player, "decoration"));
        AdvanceTo(world, 3_250 * 24 + 10);
        world.PlaceOrder(player, "decoration", "sell", 2, 6_000);
        world.PlaceOrder(buyer, "decoration", "buy", 2, 6_000);
        AdvanceTo(world, world.Hour + 1);
        Assert.Empty(world.Orders(player));
        Assert.Equal(2, Stock(world, buyer, "decoration"));
        Assert.Equal(0, Stock(world, player, "decoration"));
    }

    [Fact]
    public void ConfiguredHousingSettlesAgainstPlayerAccountsAndPersistsWithTheWorld()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(365_000, 730_000) });
        var house = world.AddSystemHouse(HousingKind.Plain);
        var view = Act(world, player, "rent-house", reference: house.Id.ToString(CultureInfo.InvariantCulture), price: 6_000);
        Assert.Equal(994_000, view.Cash);
        Assert.Equal(player, Assert.Single(view.Houses).Unit.Lease!.TenantId);
        world = new TradingWorld(world.Capture());
    }

    [Fact]
    public void HousingProductsUseWorkQueueAndPreserveOriginalRecipeForHourlyRepair()
    {
        var defaults = CompactTestRules();
        var rules = defaults with
        {
            Housing = HousingConfig.Defaults(32_500, 325_000),
            Catalog = [.. defaults.Catalog, new("loft", "Loft", LivingItemKind.Housing, 1_000, 100, 1)],
            Recipes = [.. defaults.Recipes, new("loft", 1, 4, 10, [new("wood", 3), new("grain", 1)])],
        };
        var (world, player) = QuietWorld(rules);
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "grain");
        var started = Act(world, player, "craft", "loft");
        Assert.Equal(4, started.Job!.CompletesHour - started.Hour);
        var changed = world.LivingRules!;
        world.UpdateLivingRules(changed with { Recipes = changed.Recipes.Select(recipe => recipe.Item == "loft"
            ? recipe with { Hours = 8, Inputs = [new("wood", 5)] } : recipe).ToArray() });
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        AdvanceTo(world, started.Job.CompletesHour);
        var house = Assert.Single(world.GetLiving(player).Houses).Unit;
        Assert.Equal("loft", house.Item);
        Assert.Equal(100, house.RemainingDurabilityHours);
        Assert.Equal(new[] { new LivingIngredient("wood", 3), new("grain", 1) }, house.Recipe.Inputs);
        Assert.Equal("housing_instance_required", Assert.Throws<TradingException>(() =>
            world.PlaceOrder(player, "loft", "buy", 1, 1_000)).Code);
        var invalid = world.LivingRules!;
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(() => world.UpdateLivingRules(invalid with
        {
            Recipes = invalid.Recipes.Select(recipe => recipe.Item == "clothes"
                ? recipe with { Inputs = [new("loft", 1)] } : recipe).ToArray(),
        })).Code);
        AdvanceTo(world, started.Job.CompletesHour + 50);
        Assert.Null(Assert.Single(world.GetLiving(player).Houses).Repair);
        Assert.Equal("housing_repair_threshold", Assert.Throws<TradingException>(() =>
            Act(world, player, "repair-house", reference: house.Id.ToString(CultureInfo.InvariantCulture))).Code);
        world.AdvanceHour();
        var quote = Assert.Single(world.GetLiving(player).Houses).Repair!.Value;
        Assert.Equal(2, quote.DurationHours);
        Assert.Equal(new[] { new LivingIngredient("wood", 2), new("grain", 1) }, quote.Inputs);
        var repaired = Act(world, player, "repair-house", reference: house.Id.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(world.Hour + 2, Assert.Single(repaired.Houses).Unit.Work!.CompletesAtHour);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        world.AdvanceHour();
        Assert.NotNull(Assert.Single(world.GetLiving(player).Houses).Unit.Work);
        world.AdvanceHour();
        Assert.Equal(100, Assert.Single(world.GetLiving(player).Houses).Unit.RemainingDurabilityHours);
    }

    [Fact]
    public void BatchOutputLimitsApplyToHousingAndOtherProducts()
    {
        var defaults = LivingRules.Default;
        var rules = defaults with
        {
            Housing = HousingConfig.Defaults(32_500, 325_000),
            Catalog = [.. defaults.Catalog, new("duplex", "Duplex", LivingItemKind.Housing, 1_000, 100, 1)],
            Recipes = [.. defaults.Recipes, new("duplex", 2, 4, 0, [new("wood", 3)])],
        };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
        var valid = defaults with { Recipes = defaults.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 100 } : recipe).ToArray() };
        valid.Validate();
        var invalid = valid with { Recipes = valid.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 101 } : recipe).ToArray() };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(invalid.Validate).Code);

        var (world, player) = QuietWorld();
        var snapshot = world.Capture();
        var oldRules = snapshot.Living!.Rules with { Recipes = snapshot.Living.Rules.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 101 } : recipe).ToArray() };
        world = new TradingWorld(snapshot with { Living = snapshot.Living with { Rules = oldRules } });
        Assert.Equal("batch_output_limit", Assert.Throws<TradingException>(() => Act(world, player, "produce", "grain")).Code);
        var corrected = world.LivingRules!;
        world.UpdateLivingRules(corrected with { Recipes = corrected.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 100 } : recipe).ToArray() });
        Assert.Equal(100, Act(world, player, "produce", "grain").Job!.Quantity);
    }

    [Fact]
    public void LegacyHousingAndLuxurySnapshotsUpgradeWithoutLosingExistingPropertyOrWork()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(32_500, 325_000) });
        var listed = world.AddSystemHouse(HousingKind.Plain, 1_000, askingPriceFen: 1_000);
        Act(world, player, "buy-house", reference: listed.Id.ToString(CultureInfo.InvariantCulture), price: 1_000);
        var snapshot = world.Capture();
        var living = snapshot.Living!;
        var oldRules = living.Rules with
        {
            Catalog = living.Rules.Catalog.Where(item => item.Kind != LivingItemKind.Housing)
                .Select(item => item.Kind == LivingItemKind.Luxury ? item with { DurabilityHours = 0 } : item).ToArray(),
            Recipes = living.Rules.Recipes.Where(recipe => !recipe.Item.StartsWith("house-", StringComparison.Ordinal)).ToArray(),
        };
        var oldHouse = Assert.Single(living.Housing!.Houses) with
        {
            RemainingDurabilityHours = null,
            Work = new HousingWork(HousingWorkKind.Repair, 5),
        };
        var old = snapshot with
        {
            Markets = snapshot.Markets.Where(market => !market.Category.StartsWith("house-", StringComparison.Ordinal)).ToArray(),
            Living = living with { Rules = oldRules, Housing = new HousingSnapshot(0, [oldHouse]) },
        };
        var json = JsonSerializer.SerializeToNode(old)!;
        var savedHousing = json["Living"]!["Housing"]!;
        savedHousing.AsObject().Remove("Hour");
        var savedHouse = savedHousing["Houses"]![0]!;
        savedHouse.AsObject().Remove("RemainingDurabilityHours");
        savedHouse["Recipe"]!.AsObject().Remove("OutputQuantity");
        savedHouse["Work"]!.AsObject().Remove("CompletesAtHour");
        world = new TradingWorld(json.Deserialize<TradingSnapshot>()!);
        Assert.Equal(LivingRules.DefaultLuxuryDurabilityHours,
            world.LivingRules!.Catalog.Single(item => item.Id == "decoration").DurabilityHours);
        Assert.Equal(2, world.LivingRules.Catalog.Count(item => item.Kind == LivingItemKind.Housing));
        Assert.Equal(player, Assert.Single(world.GetLiving(player).Houses).Unit.Owner.PlayerId);
        Assert.Contains(world.Quotes(), quote => quote.Category == "house-plain");
        AdvanceTo(world, 5 * 24);
        var completed = Assert.Single(world.GetLiving(player).Houses).Unit;
        Assert.Null(completed.Work);
        Assert.Equal(3_650L * 24, completed.RemainingDurabilityHours);
    }

    [Fact]
    public void BotsProduceCraftAndTradeWithoutEatingMeals()
    {
        var world = TradingWorld.CreateCityWorld();
        AdvanceTo(world, 120);
        var snapshot = world.Capture();
        Assert.Equal(160, snapshot.Bots.Length);
        var bots = snapshot.Living!.Bots;
        Assert.Contains(bots, bot => bot.Batches.Any(batch => batch.Item == "ration"));
        Assert.All(bots, bot => Assert.Empty(bot.Skills ?? []));
        Assert.Contains(world.Chart("grain").Candles, candle => candle.Turnover is { } turnover &&
            turnover.Auction + turnover.Buy + turnover.Sell > 0);
        Assert.Contains(bots, bot => bot.Batches.Any(batch =>
            batch.StartedHour > 81 && batch.Item is "grain" or "wood" or "cloth" or "iron"));
        Assert.All(snapshot.Bots, bot => Assert.True(bot.Cash >= 0));
    }

    [Fact]
    public void BotFollowsRationDependenciesFromEmptyInventoryAndResumesAfterRestore()
    {
        var seed = new TradingWorld(LivingRules.Default).Capture();
        var world = new TradingWorld(seed with
        {
            Bots = [new(10_000, [])],
            Living = seed.Living! with
            {
                Bots = [seed.Living.Bots[0] with { Batches = [], BotProductionTarget = "ration" }]
            }
        });

        foreach (var item in new[] { "grain", "grain", "grain", "iron", "iron", "wood", "wood", "farm-tool", "ration" })
        {
            world.AdvanceHour();
            var snapshot = world.Capture();
            var state = Assert.Single(snapshot.Living!.Bots);
            var job = Assert.IsType<LivingJob>(state.Job);
            Assert.Equal(item, job.Item);
            if (item == "ration")
            {
                Assert.Equal(98, Assert.Single(state.Assets).RemainingHours);
                Assert.Null(state.BotProductionTarget);
            }
            else
            {
                Assert.Equal("ration", state.BotProductionTarget);
                Assert.DoesNotContain(snapshot.Orders ?? [], order => order.PlayerId == TradingParticipantIds.BotPlayerId(0) &&
                    order.Order.Side == "sell" && order.Order.Category is "grain" or "wood" or "iron" or "farm-tool");
            }
            if (item == "iron") world = new TradingWorld(snapshot);
            AdvanceTo(world, job.CompletesHour - 1);
        }

        world.AdvanceHour();
        var ration = Assert.Single(world.Capture().Living!.Bots[0].Batches, batch => batch.Item == "ration");
        Assert.NotNull(ration.FinishedHour);
    }

    [Fact]
    public void DefaultRationChainConsumesMaterialsAndWearsTheTool()
    {
        var (world, player) = QuietWorld(LivingRules.Default);
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "iron");
        Assert.Equal(4, Stock(world, player, "wood"));
        Assert.Equal(2, Stock(world, player, "iron"));
        Assert.Equal("insufficient_inventory", Assert.Throws<TradingException>(
            () => Act(world, player, "craft", "farm-tool")).Code);
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "iron");
        var toolJob = Assert.IsType<LivingJob>(Act(world, player, "craft", "farm-tool").Job);
        Assert.Equal((1, 4L, 1_000L), (toolJob.Quantity, toolJob.CompletesHour - world.Hour, toolJob.Fee));
        Assert.Equal(0, Stock(world, player, "wood"));
        Assert.Equal(0, Stock(world, player, "iron"));
        AdvanceTo(world, toolJob.CompletesHour);

        Work(world, player, "produce", "grain", 3);
        Assert.Equal(15, Stock(world, player, "grain"));
        var rationJob = Assert.IsType<LivingJob>(Act(world, player, "craft", "ration").Job);
        Assert.Equal((1, 2L, 500L), (rationJob.Quantity, rationJob.CompletesHour - world.Hour, rationJob.Fee));
        Assert.Equal(3, Stock(world, player, "grain"));
        AdvanceTo(world, rationJob.CompletesHour);
        Assert.Equal(1, Stock(world, player, "ration"));
        Assert.Equal(98, Assert.Single(world.GetLiving(player).Assets, asset => asset.Item == "farm-tool").RemainingHours);
    }

    [Fact]
    public void FreshWorldLuxuryReferencePricesStayOnTheCsvValues()
    {
        var catalog = LivingRules.Default.Catalog.ToDictionary(item => item.Id);
        Assert.Equal(148_100L, catalog["jewelry"].InitialPrice);
        Assert.Equal(174_516L, catalog["decoration"].InitialPrice);
        Assert.Equal(401_048L, catalog["fine-furnishing"].InitialPrice);
        var housing = LivingRules.DefaultWithHousing;
        foreach (var id in new[] { "house-plain", "house-luxury" })
        {
            var recipe = housing.Recipes.Single(r => r.Item == id);
            Assert.DoesNotContain(recipe.Inputs, input => input.Item == "clothes");
        }
    }

    [Fact]
    public void SavedJewelryRecipeStaysWhenDefaultCatalogAddsClothesInput()
    {
        var custom = LivingRules.Default with
        {
            Recipes = LivingRules.Default.Recipes.Select(recipe => recipe.Item == "jewelry"
                ? recipe with { Inputs = [new("iron", 3), new("cloth", 1)] }
                : recipe).ToArray(),
        };
        var seed = new TradingWorld(custom).Capture();
        var world = new TradingWorld(seed);
        var jewelry = world.LivingRules!.Recipes.Single(recipe => recipe.Item == "jewelry");
        Assert.Equal([new("iron", 3), new("cloth", 1)], jewelry.Inputs);
        Assert.Equal(custom.Recipes.Single(r => r.Item == "jewelry").Fee, jewelry.Fee);
    }

    [Theory]
    [InlineData(160, "fine-ration", 8_000, 24_000)]
    [InlineData(160, "fine-clothes", 800, 2_400)]
    [InlineData(160, "jewelry", 800, 2_400)]
    [InlineData(160, "decoration", 80, 240)]
    [InlineData(160, "fine-furnishing", 80, 240)]
  public void FloatingDemandIncrementsStayInsideDailyBand(int population, string item, int low, int high)
    {
        const long hour = 49;
        var first = TradingWorld.CityFloatingMilliIncrement(hour, item, population);
        var again = TradingWorld.CityFloatingMilliIncrement(hour, item, population);
        Assert.InRange(first, low, high);
        Assert.Equal(first, again);
        Assert.NotEqual(
            TradingWorld.CityFloatingMilliIncrement(hour, "fine-ration", population),
            TradingWorld.CityFloatingMilliIncrement(hour, "jewelry", population));
    }

    [Fact]
    public void FloatingDemandAccumulatorIssuesWholeItems()
    {
        Assert.Equal(1, TradingWorld.CityFloatingDemandIssue(900, 160, out var remainder));
        Assert.Equal(60, remainder);
    }

    [Fact]
    public void LegacyCityDoesNotBackfillFloatingDemandsOnStartupHour()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var legacyCity = new CityConsumptionSnapshot(160, 10, 8, 1, 2, ClothesCycleAnchorHour: 1);
        var snapshot = JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(seed with
        {
            Hour = 24,
            Living = seed.Living! with { City = legacyCity },
        }))!;
        var world = new TradingWorld(snapshot);
        Assert.All(world.Capture().Living!.City!.FloatingGoods!, entry => Assert.Equal(0, entry.Needed));
        AdvanceTo(world, 25);
        var next = world.Capture().Living!.City!;
        Assert.Contains(next.FloatingGoods!, entry => entry.Item == "fine-ration" && entry.Needed > 0);
    }

    [Fact]
    public void ZeroResidentsKeepRemaindersAndIssueNoDemand()
    {
        var now = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var world = TradingWorld.CreateCityWorld();
        world.SetPopulationParameters(0, 0);
        world.NoteActivePlayers(now, []);
        AdvanceTo(world, 25);
        var prior = world.Capture().Living!.City!.FloatingGoods!.ToDictionary(entry => entry.Item, entry => entry.RemainderMilli);
        world.SetPopulationParameters(0, 0);
        world.NoteActivePlayers(now, []);
        world.AdvanceHour();
        var next = world.Capture().Living!.City!;
        Assert.Equal(0, next.Population);
        Assert.Equal(0, next.RationsNeeded);
        Assert.Equal(0, next.ClothesNeeded);
        Assert.All(next.FloatingGoods!, entry => Assert.Equal(0, entry.Needed));
        Assert.Equal(prior, next.FloatingGoods!.ToDictionary(entry => entry.Item, entry => entry.RemainderMilli));
    }

    [Fact]
    public void DecorationBidUsesLongRunAverageAtOneSixtyResidents()
    {
        var world = TradingWorld.CreateCityWorld();
        AdvanceTo(world, 7);
        var decoration = world.CityOverview()!.Warehouse.Single(stock => stock.Item == "decoration");
        Assert.Equal(0.16m, decoration.DailyDemand);
        Assert.Equal(5, decoration.ReserveTarget);
        var bid = world.Capture().Orders!.Single(order => order.Order.Category == "decoration").Order;
        Assert.Equal(1, bid.Quantity);
    }

    [Fact]
    public void FullReserveStopsCityBids()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        var world = new TradingWorld(seed with
        {
            Hour = 7,
            Players = [buyer with { Portfolio = buyer.Portfolio with { Holdings = FullCityWarehouseHoldings() } }],
            Living = seed.Living! with { City = seed.Living.City! with { RationsNeeded = 0, ClothesNeeded = 0 } },
        });
        world.AdvanceHour();
        Assert.DoesNotContain(world.Capture().Orders ?? [],
            order => order.PlayerId == buyer.Id && order.Order.Side == "buy");
    }

    [Theory]
    [InlineData("fine-ration", 6, 5_000, "farm-tool", 6, "ration:6")]
    [InlineData("work-tool", 4, 1_000, null, null, "iron:5,wood:6")]
    [InlineData("clothes", 12, 10_000, "work-tool", 2, "cloth:36,iron:10,ration:2")]
    [InlineData("fine-clothes", 24, 50_000, "work-tool", 4, "cloth:70,iron:30,ration:4,wood:10")]
    [InlineData("jewelry", 24, 50_000, "work-tool", 4, "cloth:10,clothes:24,iron:30,ration:4,wood:30")]
    [InlineData("decoration", 24, 70_000, "work-tool", 4, "cloth:30,clothes:24,iron:40,ration:4,wood:30")]
    [InlineData("fine-furnishing", 72, 100_000, "work-tool", 12, "cloth:100,clothes:72,decoration:2,iron:50,ration:12,wood:120")]
    [InlineData("house-plain", 720, 1_000_000, "work-tool", 120, "cloth:800,iron:800,ration:120,wood:1200")]
    [InlineData("house-luxury", 2_160, 3_000_000, "work-tool", 360, "cloth:2400,iron:2400,ration:360,wood:3600")]
    public void NewWorldPublishesTheCsvProductionTerms(string item, int hours, long fee, string? tool, int? toolHours,
        string inputs)
    {
        var (world, player) = QuietWorld(LivingRules.DefaultWithHousing);
        var recipe = world.GetLiving(player).Recipes.Single(recipe => recipe.Item == item);
        Assert.Equal((1, hours, fee, tool, toolHours), (recipe.Quantity, recipe.Hours, recipe.Fee, recipe.Tool, recipe.ToolHours));
        Assert.Equal(inputs, string.Join(",", recipe.Inputs.OrderBy(input => input.Item, StringComparer.Ordinal)
            .Select(input => $"{input.Item}:{input.Quantity}")));
    }

    [Fact]
    public void ExplicitToolHoursRequireEnoughUnreservedDurabilityBeforeStartingAndLockTheRemainingTool()
    {
        var rules = CompactTestRules();
        rules.Recipes[Array.FindIndex(rules.Recipes, recipe => recipe.Item == "clothes")] =
            new("clothes", 1, 12, 1_000, [new("cloth", 2)], "work-tool", ToolHours: 120);
        var (world, player) = QuietWorld(rules);
        Work(world, player, "produce", "cloth");
        Work(world, player, "produce", "wood", 2);
        Work(world, player, "produce", "iron", 4);
        Work(world, player, "craft", "work-tool", 2);
        var order = world.PlaceOrder(player, "work-tool", "sell", 1, 5_400);
        var cash = world.GetLiving(player).Cash;

        Assert.Equal("tool_required", Assert.Throws<TradingException>(() => Act(world, player, "craft", "clothes")).Code);
        Assert.Equal(cash, world.GetLiving(player).Cash);
        Assert.Equal(4, Stock(world, player, "cloth"));
        Assert.Equal(2, Stock(world, player, "work-tool"));
        Assert.Empty(world.GetLiving(player).Assets);

        world.CancelOrder(player, order.Id);
        var started = Act(world, player, "craft", "clothes");
        var job = Assert.IsType<LivingJob>(started.Job);
        Assert.Equal(12, job.CompletesHour - started.Hour);
        Assert.Equal(cash - 1_000, started.Cash);
        Assert.Equal(2, Stock(world, player, "cloth"));
        Assert.Equal(0, Stock(world, player, "work-tool"));
        var tool = Assert.Single(started.Assets);
        Assert.Equal(("work-tool", 80), (tool.Item, tool.RemainingHours));

        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        Assert.Equal("asset_unavailable", Assert.Throws<TradingException>(() =>
            Act(world, player, "list-used", reference: tool.Id.ToString(), price: 100)).Code);
        AdvanceTo(world, job.CompletesHour);
        Assert.Equal(1, Stock(world, player, "clothes"));
        var wornTool = Assert.Single(world.GetLiving(player).Assets);
        Assert.Equal("insufficient_inventory", Assert.Throws<TradingException>(() =>
            Act(world, player, "list-used", reference: wornTool.Id.ToString(), price: 100)).Code);
    }

    private static readonly Guid CityBuyerId = new("00000000-0000-0000-0000-000000000001");

    [Fact]
    public void AdminStockWriteSetsAbsoluteAvailableQuantityAndLeavesTheCityCycleAlone()
    {
        var other = Guid.NewGuid();
        var world = CityStockWorld(other, sellRation: 2);
        var before = ProbeStock(world);
        var changed = world.SetCityStock(CityBuyerId, [("ration", 9), ("clothes", 0), ("fine-ration", 4)]);

        Assert.Equal([
            new TradingWorld.CityStockChange("ration", 9, 9),
            new("clothes", 33, 0),
            new("fine-ration", 22, 4),
        ], changed);
        var overview = world.CityOverview()!;
        Assert.Equal(7, overview.Warehouse.Length);
        Assert.Equal(9, overview.Warehouse.Single(stock => stock.Item == "ration").Quantity);
        Assert.Equal(0, overview.Warehouse.Single(stock => stock.Item == "clothes").Quantity);
        Assert.Equal(4, overview.Warehouse.Single(stock => stock.Item == "fine-ration").Quantity);
        Assert.Equal(44, overview.Warehouse.Single(stock => stock.Item == "fine-clothes").Quantity);
        Assert.Equal(55, overview.Warehouse.Single(stock => stock.Item == "jewelry").Quantity);
        Assert.Equal(66, overview.Warehouse.Single(stock => stock.Item == "decoration").Quantity);
        Assert.Equal(77, overview.Warehouse.Single(stock => stock.Item == "fine-furnishing").Quantity);
        Assert.Equal((before.Population, before.RationsNeeded, before.ClothesNeeded, before.Orders, before.Bots, before.Other),
            (overview.Population, ProbeStock(world).RationsNeeded, ProbeStock(world).ClothesNeeded,
                ProbeStock(world).Orders, ProbeStock(world).Bots, ProbeStock(world).Other));

        var after = ProbeStock(world);
        Assert.Equal(CityBatch(before, "ration"), CityBatch(after, "ration"));
        Assert.DoesNotContain(after.BatchesJoined.Split('|'), batch => batch.Contains(":clothes:", StringComparison.Ordinal));
        Assert.Contains(":fine-ration:4:", CityBatch(after, "fine-ration")!, StringComparison.Ordinal);
        Assert.Equal(before.LastBatchId + 1, after.LastBatchId);

        var replaced = world.SetCityStock(CityBuyerId, [("decoration", int.MaxValue)]);
        Assert.Equal(new TradingWorld.CityStockChange("decoration", 66, int.MaxValue), Assert.Single(replaced));
        Assert.Equal(int.MaxValue, world.CityOverview()!.Warehouse.Single(stock => stock.Item == "decoration").Quantity);
        Assert.Equal(before.RationsNeeded, ProbeStock(world).RationsNeeded);
    }

    [Fact]
    public void AdminStockWriteRejectsTheWholeBatchBeforeChangingAnything()
    {
        var other = Guid.NewGuid();
        void Reject(Func<TradingWorld> create, Guid city, IReadOnlyList<(string Item, int Quantity)>? lines)
        {
            var world = create();
            var before = ProbeStock(world);
            var error = Assert.Throws<TradingException>(() => world.SetCityStock(city, lines!));
            Assert.Equal("invalid_input", error.Code);
            Assert.Equal(before, ProbeStock(world));
        }

        TradingWorld Valid() => CityStockWorld(other, sellRation: 2);
        Reject(Valid, Guid.NewGuid(), [("ration", 1)]);
        Reject(() => CityStockWorld(other, city: false), CityBuyerId, [("ration", 1)]);
        Reject(Valid, CityBuyerId, [("grain", 1), ("ration", 3)]);
        Reject(Valid, CityBuyerId, [("ration", -1)]);
        Reject(Valid, CityBuyerId, []);
        Reject(Valid, CityBuyerId, null);
        Reject(Valid, CityBuyerId, [("ration", 1), ("ration", 2)]);
        Reject(Valid, CityBuyerId, [("ration ", 1)]);
        Reject(Valid, CityBuyerId, [("Ration", 1)]);
        Reject(Valid, CityBuyerId, [(null!, 1)]);
        Reject(Valid, CityBuyerId, [("ration", int.MaxValue)]);
    }

    private static TradingWorld CityStockWorld(Guid other, bool city = true, int sellRation = 0)
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        Assert.Equal(CityBuyerId, buyer.Id);
        (string Item, int Quantity)[] stocks =
        [
            ("ration", 11), ("fine-ration", 22), ("clothes", 33), ("fine-clothes", 44),
            ("jewelry", 55), ("decoration", 66), ("fine-furnishing", 77),
        ];
        var living = seed.Living!;
        var nextBatch = living.LastBatchId;
        var batches = stocks.Select(stock => LivingBatch.Legacy(++nextBatch, stock.Item, stock.Quantity, 0, null, null, "startup", [])).ToArray();
        var otherBatch = LivingBatch.Completed(++nextBatch, "grain", 4, 0);
        var orders = new List<TradingOrderSnapshot>
        {
            new(new TradingOrder(8, "ration", "buy", 5, 100, 5, "open", 0), CityBuyerId, 0),
        };
        if (sellRation > 0)
            orders.Add(new(new TradingOrder(9, "ration", "sell", sellRation, 120, sellRation, "open", 0), CityBuyerId, 0));
        return new TradingWorld(seed with
        {
            Players =
            [
                buyer with { Portfolio = buyer.Portfolio with { Holdings = stocks.Select(stock => new TradingHolding(stock.Item, stock.Quantity)).ToArray() } },
                new(other, new(25_000, [new("grain", 4)])),
            ],
            Orders = orders.ToArray(),
            LastOrderId = 9,
            Living = living with
            {
                Players =
                [
                    living.Players.Single(player => player.PlayerId == buyer.Id) with
                    {
                        State = living.Players.Single(player => player.PlayerId == buyer.Id).State with { Batches = batches },
                    },
                    new(other, new([otherBatch], null, [])),
                ],
                LastBatchId = nextBatch,
                City = city ? living.City! with { RationsNeeded = 40, ClothesNeeded = 12 } : null,
            },
        });
    }

    private static string? CityBatch(StockProbe probe, string item) =>
        probe.BatchesJoined.Split('|', StringSplitOptions.RemoveEmptyEntries).SingleOrDefault(batch =>
            batch.StartsWith(CityBuyerId.ToString(), StringComparison.Ordinal) &&
            batch.Contains($":{item}:", StringComparison.Ordinal));

    private sealed record StockProbe(string Holdings, string BatchesJoined, string Orders, string Bots, string Other,
        int Population, int RationsNeeded, int ClothesNeeded, long LastBatchId);

    private static StockProbe ProbeStock(TradingWorld world)
    {
        var snapshot = world.Capture();
        var overview = world.CityOverview();
        var holdings = string.Join(";", snapshot.Players.OrderBy(player => player.Id).Select(player =>
            player.Id + "=" + string.Join(",", player.Portfolio.Holdings.Select(holding =>
                $"{holding.Category}:{holding.Quantity}:{holding.CostBasis}"))));
        var batches = snapshot.Living!.Players.SelectMany(player => player.State.Batches.Select(batch =>
            $"{player.PlayerId}:{batch.Id}:{batch.Item}:{batch.Quantity}:{batch.FinishedHour}")).Order(StringComparer.Ordinal).ToArray();
        var orders = string.Join(";", (snapshot.Orders ?? []).OrderBy(order => order.Order.Id).Select(order =>
            $"{order.Order.Id}:{order.Order.Category}:{order.Order.Side}:{order.Order.LimitPrice}:{order.Order.Remaining}:{order.PlayerId}"));
        var bots = string.Join(";", snapshot.Bots.Select((bot, index) =>
            index + ":" + bot.Cash + ":" + string.Join(",", bot.Holdings.Select(holding => holding.Category + holding.Quantity))));
        var other = string.Join(";", snapshot.Players.Where(player => player.Id != CityBuyerId).OrderBy(player => player.Id)
            .Select(player => player.Portfolio.Cash + ":" + string.Join(",", player.Portfolio.Holdings.Select(holding =>
                holding.Category + holding.Quantity))));
        return new(holdings, string.Join("|", batches), orders, bots, other,
            overview?.Population ?? -1, snapshot.Living.City?.RationsNeeded ?? -1, snapshot.Living.City?.ClothesNeeded ?? -1,
            snapshot.Living.LastBatchId);
    }

    // Keep unrelated order-book and queue fixtures small and independent of economic tuning.
    private static LivingRules CompactTestRules()
    {
        var rules = LivingRules.Default;
        return rules with
        {
            Catalog = rules.Catalog.Select(item => item.Id switch
            {
                "ration" => item with { InitialPrice = 800 },
                "decoration" => item with { InitialPrice = 6_000 },
                _ => item,
            }).ToArray(),
            Recipes = rules.Recipes.Select(recipe => recipe.Item switch
            {
                "grain" => recipe with { Quantity = 8 },
                "wood" => recipe with { Quantity = 6 },
                "iron" => recipe with { Quantity = 3 },
                "farm-tool" => recipe with { Hours = 2, Inputs = [new("iron", 1), new("wood", 1)] },
                "ration" => recipe with { Hours = 1, Inputs = [new("grain", 2)], ToolHours = null },
                "clothes" => new("clothes", 1, 1, 1_000, [new("cloth", 2)]),
                "fine-clothes" => new("fine-clothes", 1, 2, 10_000, [new("cloth", 5), new("iron", 1)]),
                "jewelry" => new("jewelry", 1, 3, 4_000, [new("iron", 3), new("cloth", 1)]),
                "decoration" => new("decoration", 1, 2, 3_000, [new("wood", 3), new("cloth", 3)]),
                "fine-furnishing" => new("fine-furnishing", 1, 4, 5_000, [new("wood", 8), new("iron", 2), new("cloth", 2)]),
                _ => recipe
            }).ToArray()
        };
    }

    [Fact]
    public void DecorationCraftSpendsClothingHoursAndLeavesWornGarmentUntradable()
    {
        var (world, player) = QuietWorld(LivingRules.Default);
        MakeRations(world, player, 6);
        Work(world, player, "produce", "wood", 12);
        Work(world, player, "produce", "cloth", 12);
        Work(world, player, "produce", "iron", 23);
        Work(world, player, "craft", "work-tool");
        Work(world, player, "craft", "clothes");
        var cash = world.GetLiving(player).Cash;
        Work(world, player, "craft", "jewelry");
        var view = world.GetLiving(player);
        Assert.True(view.Cash < cash);
        Assert.Equal(216, view.Inventory.Single(item => item.Item == "clothes").RemainingDurabilityHours);
        Assert.Equal(0, view.Inventory.Single(item => item.Item == "clothes").AvailableQuantity);
    }

    [Fact]
    public void PartialFillCreatesTwoCompletedLedgerBatchesOfFive()
    {
        var (world, seller) = QuietWorld();
        var buyer = world.AddPlayer();
        MakeRations(world, seller, 10);
        AdvanceTo(world, 7);
        var rationQuote = world.Quotes().Single(quote => quote.Category == "ration");
        var price = rationQuote.Bid ?? rationQuote.PreviousClose;
        world.PlaceOrder(seller, "ration", "sell", 10, price);
        world.PlaceOrder(buyer, "ration", "buy", 5, price);
        Assert.Single(world.GetLiving(seller).Batches, batch => batch.Item == "ration" && batch.Quantity == 5);
        Assert.Single(world.GetLiving(buyer).Batches, batch => batch.Item == "ration" && batch.Quantity == 5);
    }

    [Fact]
    public void PartialClothingIsNotListedWhileFullPieceTradesFirst()
    {
        var (world, seller) = QuietWorld(LivingRules.Default);
        var buyer = world.AddPlayer();
        var snapshot = world.Capture();
        var living = snapshot.Living!;
        world = new TradingWorld(snapshot with
        {
            Players = snapshot.Players.Select(player => player.Id == seller
                ? player with { Portfolio = player.Portfolio with { Holdings = [new("clothes", 1)] } }
                : player).ToArray(),
            Living = living with
            {
                Players = living.Players.Select(player => player.PlayerId == seller
                    ? player with
                    {
                        State = player.State with
                        {
                            Assets =
                            [
                                new LivingAsset(49, "clothes", 240, 240),
                                new LivingAsset(50, "clothes", 216, 240),
                            ],
                        }
                    }
                    : player).ToArray(),
            },
        });
        AdvanceTo(world, 7);
        world.PlaceOrder(seller, "clothes", "sell", 1, 30_808);
        world.PlaceOrder(buyer, "clothes", "buy", 1, 30_808);
        Assert.Equal(1, Stock(world, buyer, "clothes"));
        Assert.Contains(world.GetLiving(seller).Assets, asset => asset.RemainingHours == 216);
    }

    private static TradingHolding[] FullCityWarehouseHoldings() =>
    [
        new("ration", 4_800), new("fine-ration", 480), new("clothes", 480),
        new("fine-clothes", 48), new("jewelry", 48), new("decoration", 5), new("fine-furnishing", 5),
    ];

    private static (TradingWorld World, Guid Player) QuietWorld(LivingRules? rules = null, long cash = 1_000_000)
    {
        var world = new TradingWorld(rules ?? CompactTestRules());
        var player = world.AddPlayer();
        var snapshot = world.Capture();
        return (new TradingWorld(snapshot with { Bots = [], Living = snapshot.Living! with { Bots = [] },
            Players = [snapshot.Players[0] with { Portfolio = new(cash, []) }] }), player);
    }

    private static LivingView Act(TradingWorld world, Guid player, string action, string? item = null,
        int? quantity = null, string? reference = null, long? price = null)
    {
        var outputQuantity = quantity;
        if (outputQuantity is null && item is not null && action is "produce" or "craft")
            outputQuantity = world.GetLiving(player).Recipes.Single(recipe => recipe.Item == item).Quantity;
        return world.ActLiving(player, action, item, reference, outputQuantity ?? 1, price);
    }

    private static int Stock(TradingWorld world, Guid player, string item) =>
        world.GetLiving(player).Inventory.Single(inventory => inventory.Item == item).Quantity;

    private static void MakeRations(TradingWorld world, Guid player, int quantity)
    {
        var recipes = world.GetLiving(player).Recipes;
        var ration = recipes.Single(recipe => recipe.Item == "ration");
        var grainNeed = (long)ration.Inputs.Single(input => input.Item == "grain").Quantity * quantity;
        var grainBatch = recipes.Single(recipe => recipe.Item == "grain").Quantity;
        Work(world, player, "produce", "grain", checked((int)((grainNeed + grainBatch - 1) / grainBatch)));
        var farmTool = recipes.Single(recipe => recipe.Item == "farm-tool");
        foreach (var input in farmTool.Inputs)
        {
            var output = recipes.Single(recipe => recipe.Item == input.Item).Quantity;
            Work(world, player, "produce", input.Item, checked((int)((input.Quantity + output - 1) / output)));
        }
        Work(world, player, "craft", "farm-tool");
        Work(world, player, "craft", "ration", quantity);
    }

    private static void Work(TradingWorld world, Guid player, string action, string item, int recipeBatches = 1)
    {
        var recipe = world.GetLiving(player).Recipes.Single(r => r.Item == item);
        var view = Act(world, player, action, item, checked(recipe.Quantity * recipeBatches));
        while (view.Job is { } job)
        {
            AdvanceTo(world, job.CompletesHour);
            view = world.GetLiving(player);
        }
        Assert.Empty(view.WorkFailures!);
    }

    private static void AdvanceTo(TradingWorld world, long hour)
    {
        while (world.Hour < hour) world.AdvanceHour();
    }

    [Fact]
    public void LegacyInventorySlicesAtHourZeroDoNotPopulateLedgerBatches()
    {
        var player = Guid.NewGuid();
        var batches = Enumerable.Range(1, 40).Select(index => LivingBatch.Legacy(index, "ration", 10, 0)).ToArray();
        var world = new TradingWorld(new TradingSnapshot(0,
        [
            new("grain", 10_000, 0, 0, 0, [new(0, 10_000)]),
            new("ration", 10_000, 0, 0, 0, [new(0, 10_000)]),
        ],
        [new(player, new(0, [new("ration", 400)]))], [],
            Living: new(LivingRules.Default, [new(player, new(batches, null, []))], [], batches.Length, 0)));
        Assert.Equal(400, Stock(world, player, "ration"));
        Assert.Equal(40, world.GetLiving(player).Batches.Count(batch => batch.Item == "ration"));
    }

    [Fact]
    public void JewelryTargetBotDoesNotStartClothesWhenTwentyFourUnfrozenHoursExist()
    {
        var seed = TradingWorld.CreateCityWorld().Capture();
        var living = seed.Living!;
        var bots = living.Bots.ToArray();
        bots[0] = bots[0] with
        {
            BotProductionTarget = "jewelry",
            Assets = [new LivingAsset(1, "clothes", 216, 240)],
        };
        var world = new TradingWorld(seed with { Living = living with { Bots = bots } });
        for (var hour = world.Hour; hour < 30; hour++)
        {
            world.AdvanceHour();
            var job = world.Capture().Living!.Bots[0].Job;
            Assert.NotEqual("clothes", job?.Item);
        }
    }

    [Fact]
    public void BotDoesNotSellWornFarmToolOrWornClothes()
    {
        var world = new TradingWorld(TradingWorld.CreateCityWorld().Capture());
        var buyer = world.AddPlayer();
        world.PlaceOrder(buyer, "farm-tool", "buy", 1, 5_400);
        world.PlaceOrder(buyer, "clothes", "buy", 1, 30_808);
        var snapshot = world.Capture();
        var bots = snapshot.Living!.Bots.ToArray();
        bots[0] = bots[0] with
        {
            Assets =
            [
                new LivingAsset(1, "farm-tool", 99, 100),
                new LivingAsset(2, "clothes", 216, 240),
            ],
        };
        world = new TradingWorld(snapshot with { Living = snapshot.Living with { Bots = bots } });
        AdvanceTo(world, 7);
        var orders = world.Capture().Orders ?? [];
        Assert.DoesNotContain(orders, order => order.PlayerId == TradingParticipantIds.BotPlayerId(0) && order.Order.Side == "sell" &&
            order.Order.Category is "farm-tool" or "clothes");
    }
}
