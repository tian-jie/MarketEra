using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MarketEra.Api.Tests;

public sealed class TradingPersistenceTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed class MutableClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
    private static readonly Int128 WideValue = (Int128)decimal.MaxValue + 12_345;

    [PostgresFact]
    public async Task EmptyDatabaseCreatesSchemaAndRoundTripsNormalizedState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        Assert.Null(await persistence.LoadAsync());
        Assert.Equal(0L, await postgres.CountAsync("trading_worlds"));
        Assert.False(await postgres.TableExistsAsync("\"__EFMigrationsHistory\""));
        foreach (var table in new[]
                 {
                     "trading_worlds", "trading_markets", "trading_price_history", "trading_intraday_points",
                     "trading_daily_candles", "trading_players", "trading_accounts", "trading_bots",
                     "trading_player_holdings", "trading_bot_holdings", "trading_fills", "trading_orders", "trading_bot_work_days",
                     "trading_city_warehouse_days", "trading_city_stock_adjustments",
                     "living_settings", "living_catalog", "living_recipes", "living_recipe_inputs",
                     "living_housing_settings", "living_housing_plans",
                 })
            Assert.True(await postgres.TableExistsAsync(table), $"Missing table {table}.");

        var initial = CreateSave();
        await persistence.SaveAsync(initial, previous: null);

        var loaded = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        AssertSave(initial, loaded);
        await AssertNormalizedRowsAsync(postgres, initial);

        var player = Assert.Single(loaded.World.Players);
        Assert.Equal(-WideValue, player.Trades![0].RealizedPnl);
        var grain = loaded.World.Markets.Single(market => market.Category == "grain");
        Assert.Equal(WideValue, grain.Turnover!.Value.Buy);
        Assert.Equal(WideValue + 1, grain.Intraday![0].Turnover!.Value.Sell);
        Assert.Equal(WideValue + 2, grain.Candles![0].Turnover!.Value.Auction);

        var restored = new TradingWorld(loaded.World);
        var playerOrder = Assert.Single(restored.Orders(player.Id));
        Assert.Equal("partial", playerOrder.Status);
        Assert.Equal(2, playerOrder.Remaining);
        Assert.Equal(player.Portfolio.Cash - 20_000, restored.Portfolio(player.Id).AvailableCash);
        Assert.Equal(10_500L, restored.Quotes().Single(quote => quote.Category == "grain").Ask);

        var next = Advance(loaded);
        await persistence.SaveAsync(next, loaded);
        AssertSave(next, await postgres.CreatePersistence().LoadAsync());
        await AssertNormalizedRowsAsync(postgres, next);

        Assert.Equal(0L, await postgres.CountAsync("trading_price_history", "WHERE \"Category\" = 'grain' AND \"Hour\" = 29"));

        // Verify the loader reads a typed child row, not just a parallel copy of a serialized save.
        await postgres.ExecuteAsync("""
            UPDATE trading_price_history SET "Price" = 10030 WHERE "Category" = 'grain' AND "Hour" = 32;
            """);
        var afterRelationalEdit = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        var editedHistory = afterRelationalEdit.World.Markets.Single(market => market.Category == "grain").History;
        Assert.Equal(new TradingHistoryPoint(32, 10_030), editedHistory[^1]);
    }

    [PostgresFact]
    public async Task InitializationSeedsDefaultCatalogRecipesAndWorldState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await WorldDatabase.InitializeAsync(postgres.Services);

        var expected = LivingRules.Default;
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds"));
        Assert.Equal(160L, await postgres.CountAsync("trading_bots"));
        Assert.Equal(1L, await postgres.CountAsync("living_settings"));
        Assert.Equal((long)expected.Catalog.Length, await postgres.CountAsync("living_catalog"));
        Assert.Equal((long)expected.Recipes.Length, await postgres.CountAsync("living_recipes"));
        Assert.Equal(0L, await postgres.CountAsync("living_housing_plans"));

        var loaded = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(expected.Catalog.Select(item => item.Id),
            loaded.World.Living!.Rules.Catalog.Select(item => item.Id));
        var recipes = loaded.World.Living.Rules.Recipes.ToDictionary(recipe => recipe.Item);
        Assert.Equal((5, 1), (recipes["grain"].Quantity, recipes["grain"].Hours));
        Assert.Equal((4, 1), (recipes["wood"].Quantity, recipes["wood"].Hours));
        Assert.Equal((2, 1), (recipes["iron"].Quantity, recipes["iron"].Hours));
        Assert.Equal((1, 2, "farm-tool", (int?)2), (recipes["ration"].Quantity, recipes["ration"].Hours, recipes["ration"].Tool, recipes["ration"].ToolHours));
        Assert.Equal(new LivingIngredient("grain", 12), Assert.Single(recipes["ration"].Inputs));
        Assert.Equal((1, 4), (recipes["farm-tool"].Quantity, recipes["farm-tool"].Hours));
        Assert.Equal(new LivingIngredient[] { new("iron", 4), new("wood", 8) }, recipes["farm-tool"].Inputs);
        Assert.Equal((100L, 125L, 125L, 250L, 3_100L, 5_400L),
            (loaded.World.Living.Rules.Catalog.Single(item => item.Id == "grain").InitialPrice,
             loaded.World.Living.Rules.Catalog.Single(item => item.Id == "wood").InitialPrice,
             loaded.World.Living.Rules.Catalog.Single(item => item.Id == "cloth").InitialPrice,
             loaded.World.Living.Rules.Catalog.Single(item => item.Id == "iron").InitialPrice,
             loaded.World.Living.Rules.Catalog.Single(item => item.Id == "ration").InitialPrice,
             loaded.World.Living.Rules.Catalog.Single(item => item.Id == "farm-tool").InitialPrice));
        Assert.Equal(160, loaded.World.Bots.Length);
        var city = loaded.World.Living.City!;
        Assert.Equal((160, 0, 0, 0L, 0L, 1L), (city.Population, city.RationsNeeded, city.ClothesNeeded,
            city.RationsConsumed, city.ClothesConsumed, city.ClothesCycleAnchorHour));
        Assert.NotNull(city.FloatingGoods);
        var buyer = Assert.Single(loaded.World.Players);
        Assert.Empty(loaded.Accounts);
        Assert.Equal(0, buyer.Portfolio.Cash);
        var restored = new TradingWorld(loaded.World);
        for (var hour = 0; hour < 7; hour++) restored.AdvanceHour();
        await postgres.CreatePersistence().SaveAsync(loaded with { World = restored.Capture() }, loaded);
        var reopened = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Contains(reopened.World.Orders!, order => order.PlayerId == buyer.Id && order.Order.Category == "ration");
        Assert.Equal(restored.Capture().Living!.City, reopened.World.Living!.City);

        // Re-running the initializer keeps the committed world instead of reseeding it.
        await WorldDatabase.InitializeAsync(postgres.Services);
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds"));
    }

    [PostgresFact]
    public async Task StartupPersistsClothingUpgradeAndRemovesTheOldCityBidOnlyOnce()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        await persistence.LoadAsync();
        var world = TradingWorld.CreateCityWorld();
        for (var hour = 0; hour < 103; hour++) world.AdvanceHour();
        var seed = world.Capture();
        var living = seed.Living!;
        var rules = living.Rules with { Catalog = living.Rules.Catalog.Select(item => item.Kind == LivingItemKind.Clothing
            ? item with { DurabilityHours = 100 } : item).ToArray() };
        var legacy = seed with { Living = living with { Rules = rules, City = living.City! with { ClothesCycleAnchorHour = null } } };
        var buyer = Assert.Single(legacy.Players).Id;
        Assert.Contains(legacy.Orders!, order => order.PlayerId == buyer && order.Order.Category == "clothes");
        await persistence.SaveAsync(new(legacy, []), previous: null);

        var settings = new ConfigurationBuilder().Build();
        await new TradingHost(persistence, TimeProvider.System, settings).InitializeAsync();

        var upgraded = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        Assert.Equal(legacy.Hour, upgraded.World.Hour);
        Assert.Equal(living.City! with { ClothesCycleAnchorHour = 101 }, upgraded.World.Living!.City);
        Assert.All(upgraded.World.Living.Rules.Catalog.Where(item => item.Kind == LivingItemKind.Clothing),
            item => Assert.Equal(240, item.DurabilityHours));
        Assert.DoesNotContain(upgraded.World.Orders!, order => order.PlayerId == buyer && order.Order.Category == "clothes");
        Assert.Contains(upgraded.World.Orders!, order => order.PlayerId == buyer && order.Order.Category == "ration");
        await new TradingHost(persistence, TimeProvider.System, settings).InitializeAsync();
        AssertSave(upgraded, await persistence.LoadAsync());
    }

    [PostgresFact]
    public async Task StartupPersistsMissingCityBotsWithoutReseedingExistingState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await WorldDatabase.InitializeAsync(postgres.Services);
        var persistence = postgres.CreatePersistence();
        var seeded = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        var shortened = seeded.World with
        {
            Bots = seeded.World.Bots[..100],
            Living = seeded.World.Living! with { Bots = seeded.World.Living!.Bots[..100] },
        };
        var world = new TradingWorld(shortened);
        world.AdvanceHour();
        var original = seeded with { World = world.Capture() };
        await persistence.SaveAsync(original, seeded);

        var settings = new ConfigurationBuilder().Build();
        await new TradingHost(persistence, TimeProvider.System, settings).InitializeAsync();
        var upgraded = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        Assert.Equal(160L, await postgres.CountAsync("trading_bots"));
        Assert.Equal(160, upgraded.World.Living!.Bots.Length);
        Assert.All(upgraded.World.Bots[100..], bot => Assert.Equal(300_000, bot.Cash));
        AssertSave(original, upgraded with
        {
            World = upgraded.World with
            {
                Bots = upgraded.World.Bots[..100],
                Living = upgraded.World.Living with
                {
                    Bots = upgraded.World.Living.Bots[..100],
                    LastBatchId = original.World.Living!.LastBatchId,
                },
            },
        });

        await new TradingHost(persistence, TimeProvider.System, settings).InitializeAsync();
        AssertSave(upgraded, await persistence.LoadAsync());
    }

    [PostgresFact]
    public async Task LastAuthenticatedAtUpdatesOnRegisterAndLoginButNotOnFailure()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var clock = new MutableClock(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero));
        var first = new TradingHost(postgres.CreatePersistence(), clock, new ConfigurationBuilder().Build());
        await first.InitializeAsync();
        var registered = await first.RegisterAsync("OldTrader", "existing-password");

        var created = Assert.Single((await postgres.CreatePersistence().LoadAsync())!.Accounts);
        Assert.Equal(clock.UtcNow, created.LastAuthenticatedAt);

        var restarted = new TradingHost(postgres.CreatePersistence(), clock, new ConfigurationBuilder().Build());
        await restarted.InitializeAsync();
        var unauthorized = await Assert.ThrowsAsync<TradingException>(() => restarted.GetPortfolioAsync(registered.Token));
        Assert.Equal("unauthorized", unauthorized.Code);
        await Assert.ThrowsAsync<TradingException>(() => restarted.LoginAsync("OldTrader", "wrong-password"));
        Assert.Equal(clock.UtcNow, Assert.Single((await postgres.CreatePersistence().LoadAsync())!.Accounts).LastAuthenticatedAt);

        clock.UtcNow = clock.UtcNow.AddHours(2);
        await restarted.LoginAsync("OldTrader", "existing-password");
        Assert.Equal(clock.UtcNow, Assert.Single((await postgres.CreatePersistence().LoadAsync())!.Accounts).LastAuthenticatedAt);
    }

    [PostgresFact]
    public async Task ExistingAccountGetsNullableLastAuthenticatedAtWithoutChangingItsPassword()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var host = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, new ConfigurationBuilder().Build());
        await host.InitializeAsync();
        await host.RegisterAsync("OldTrader", "existing-password");
        var before = Assert.Single((await postgres.CreatePersistence().LoadAsync())!.Accounts);

        await postgres.ExecuteAsync("""ALTER TABLE trading_accounts DROP COLUMN "LastAuthenticatedAt";""");
        await WorldDatabase.InitializeAsync(postgres.Services);

        var after = Assert.Single((await postgres.CreatePersistence().LoadAsync())!.Accounts);
        Assert.Equal(before.PasswordHash, after.PasswordHash);
        Assert.Null(after.LastAuthenticatedAt);
    }

    [PostgresFact]
    public async Task ExistingRelationalWorldGetsNullableToolHoursWithoutReseedingItsRules()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await WorldDatabase.InitializeAsync(postgres.Services);
        await postgres.ExecuteAsync("""
            UPDATE living_catalog SET "InitialPrice" = 3016 WHERE "Item" = 'ration';
            UPDATE living_recipes SET "Hours" = 3 WHERE "Item" = 'ration';
            UPDATE living_recipes SET "Tool" = NULL WHERE "Item" IN ('house-plain', 'house-luxury');
            ALTER TABLE living_recipes DROP COLUMN "ToolHours";
            """);

        await WorldDatabase.InitializeAsync(postgres.Services);

        var saved = (await postgres.CreatePersistence().LoadAsync())!.World;
        var world = new TradingWorld(saved);
        var rules = world.LivingRules!;
        Assert.Equal(3_016, rules.Catalog.Single(item => item.Id == "ration").InitialPrice);
        Assert.Equal(3_100, world.Quotes().Single(quote => quote.Category == "ration").Price);
        var ration = rules.Recipes.Single(recipe => recipe.Item == "ration");
        Assert.Equal(3, ration.Hours);
        Assert.Equal("farm-tool", ration.Tool);
        Assert.Null(ration.ToolHours);
    }

    [PostgresFact]
    public async Task ExistingRelationalWorldKeepsDailyCandlesWithUnknownVolume()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await WorldDatabase.InitializeAsync(postgres.Services);
        var persistence = postgres.CreatePersistence();
        var saved = (await persistence.LoadAsync())!;
        var index = Array.FindIndex(saved.World.Markets, market => market.Category == "grain");
        var candle = new TradingCandle(0, 100, 110, 100, 110, Volume: 2);
        var markets = saved.World.Markets.ToArray();
        markets[index] = markets[index] with { Candles = [candle] };
        await persistence.SaveAsync(saved with { World = saved.World with { Markets = markets } }, saved);
        await postgres.ExecuteAsync("""ALTER TABLE trading_daily_candles DROP COLUMN "Volume";""");

        await WorldDatabase.InitializeAsync(postgres.Services);

        var restored = (await persistence.LoadAsync())!;
        Assert.Equal(candle with { Volume = null }, Assert.Single(restored.World.Markets[index].Candles!));
    }

    [PostgresFact]
    public async Task BotWorkHistoryStartsWithoutBackfillAndPersistsAcrossRestartAndMidnight()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        await persistence.LoadAsync();
        var seed = TradingWorld.CreateCityWorld().Capture();
        seed.Living!.Bots[0] = seed.Living.Bots[0] with { Job = new("ration", 1, 237, 240, 0, [], null, 0) };
        await persistence.SaveAsync(new(seed with { Hour = 238 }, []), previous: null);
        await postgres.ExecuteAsync("DROP TABLE trading_bot_work_days");
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        var host = new TradingHost(persistence, TimeProvider.System, settings);
        await host.InitializeAsync();
        Assert.Empty(await persistence.ReadBotWorkHistoryAsync(1));

        await host.AdvanceHourAsync();
        var restarted = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await restarted.InitializeAsync();
        await restarted.RegisterAsync("HistoryObserver", "test-password");
        await restarted.AdvanceHourAsync();
        var lastDay = Assert.Single(await persistence.ReadBotWorkHistoryAsync(1));
        Assert.Equal((9L, 2), (lastDay.Day, lastDay.HoursObserved));
        Assert.Equal(2, lastDay.WorkHours["ration"]);
        Assert.Equal(320, lastDay.IdleHours + lastDay.WorkHours.Values.Sum());

        await restarted.AdvanceHourAsync();
        Assert.Collection(await persistence.ReadBotWorkHistoryAsync(1),
            today => Assert.Equal((10L, 1, 160), (today.Day, today.HoursObserved, today.IdleHours + today.WorkHours.Values.Sum())),
            yesterday => Assert.Equal((9L, 2), (yesterday.Day, yesterday.HoursObserved)));
        await postgres.ExecuteAsync("""
            INSERT INTO trading_bot_work_days ("Day", "HoursObserved", "IdleHours", "WorkHours")
            SELECT day, 24, 3840, '{}' FROM generate_series(11, 40) AS day;
            """);
        Assert.Equal(10, (await persistence.ReadBotWorkHistoryAsync(1))[^1].Day); // One extra row signals another page.
        Assert.Equal(new long[] { 10, 9 }, (await persistence.ReadBotWorkHistoryAsync(2)).Select(day => day.Day));
        await postgres.ResetLivingAsync(settings);
        Assert.Empty(await persistence.ReadBotWorkHistoryAsync(1));
    }

    [PostgresFact]
    public async Task CityHistoryRecordsOnlyCommittedDayEndsAndSurvivesRestartUntilReset()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        await persistence.LoadAsync();
        var seed = TradingWorld.CreateCityWorld().Capture();
        var buyer = Assert.Single(seed.Players);
        seed.Players[0] = buyer with { Portfolio = new(0, [new("ration", 17), new("clothes", 3)]) };
        var living = seed.Living!;
        living.Players[0] = new(buyer.Id, new(
            [new(living.LastBatchId + 1, "ration", 17, 0, null, null, "startup", []),
             new(living.LastBatchId + 2, "clothes", 3, 0, null, null, "startup", [])], null, []));
        await persistence.SaveAsync(new(seed with
        {
            Hour = 46,
            Living = living with
            {
                LastBatchId = living.LastBatchId + 2,
                City = living.City! with { RationsConsumed = 9, ClothesConsumed = 6 },
                CityOpening = new(12, 3, 5, 6),
            },
        }, []), null);
        await postgres.ExecuteAsync("""
            ALTER TABLE trading_city_warehouse_days DROP COLUMN "RationsReceived", DROP COLUMN "RationsIssued",
                DROP COLUMN "ClothesReceived", DROP COLUMN "ClothesIssued";
            INSERT INTO trading_city_warehouse_days VALUES (0, 160, 12, 3);
            """);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        var host = new TradingHost(persistence, TimeProvider.System, settings);
        await host.InitializeAsync();
        var legacy = new CityWarehouseDay(0, 160, 12, 3);
        Assert.Equal(legacy, Assert.Single(await persistence.ReadCityHistoryAsync(1)));
        await host.AdvanceHourAsync();
        Assert.Equal(legacy, Assert.Single(await persistence.ReadCityHistoryAsync(1)));

        await postgres.ExecuteAsync("ALTER TABLE trading_city_warehouse_days ADD CONSTRAINT test_reject_first_day CHECK (\"Day\" = 0)");
        await Assert.ThrowsAsync<DbUpdateException>(() => host.AdvanceHourAsync());
        Assert.Equal(47, (await host.GetMarketAsync()).Hour);
        Assert.Equal(47, (await persistence.LoadAsync())!.World.Hour);
        Assert.Equal(legacy, Assert.Single(await persistence.ReadCityHistoryAsync(1)));
        await postgres.ExecuteAsync("ALTER TABLE trading_city_warehouse_days DROP CONSTRAINT test_reject_first_day");
        await host.AdvanceHourAsync();

        var restarted = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, settings);
        await restarted.InitializeAsync();
        await restarted.RegisterAsync("CityHistoryObserver", "test-password");
        await restarted.AdvanceHourAsync();
        Assert.Equal(0, (await restarted.GetCityOverviewAsync())!.Warehouse.Single(stock => stock.Item == "ration").Quantity);
        Assert.Equal([new CityWarehouseDay(1, 160, 17, 3, 9, 4, 0, 0), legacy],
            (await restarted.GetCityHistoryAsync(1)).Days);

        await postgres.ExecuteAsync("""
            INSERT INTO trading_city_warehouse_days ("Day", "Population", "Rations", "Clothes")
            SELECT day, 160, 0, 0 FROM generate_series(2, 30) AS day;
            """);
        Assert.Equal(Enumerable.Range(1, 30).Reverse().Select(day => (long)day).Append(0),
            (await persistence.ReadCityHistoryAsync(1)).Select(day => day.Day));
        Assert.Equal(0L, Assert.Single(await persistence.ReadCityHistoryAsync(2)).Day);
        await postgres.ResetLivingAsync(settings);
        Assert.Empty(await persistence.ReadCityHistoryAsync(1));
    }

    [PostgresFact]
    public async Task WorldSnapshotsAreNeverRead()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await postgres.ExecuteAsync("""
            CREATE TABLE world_snapshots ("Id" int PRIMARY KEY, "PayloadJson" text);
            INSERT INTO world_snapshots VALUES (2, @payload);
            """, new NpgsqlParameter("payload", "{\"Hour\":42}"));

        await WorldDatabase.InitializeAsync(postgres.Services);

        var save = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(0L, save.World.Hour);
        Assert.Equal(160L, await postgres.CountAsync("trading_bots"));
        Assert.Equal(1L, await postgres.CountAsync("world_snapshots",
            "WHERE \"Id\" = 2 AND \"PayloadJson\" = '{\"Hour\":42}'"));
    }

    [PostgresFact]
    public async Task LegacyMigrationHistoryBlocksStartupWithoutRebuildingTheDatabase()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await postgres.ExecuteAsync("""
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY, "ProductVersion" text);
            CREATE TABLE trading_worlds ("Id" int PRIMARY KEY, "Hour" bigint, "Leftover" text);
            INSERT INTO trading_worlds VALUES (1, 999, 'legacy');
            """);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => WorldDatabase.InitializeAsync(postgres.Services));
        Assert.Contains("legacy migration-based schema", failure.Message);
        Assert.True(await postgres.TableExistsAsync("\"__EFMigrationsHistory\""));
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds", "WHERE \"Hour\" = 999 AND \"Leftover\" = 'legacy'"));
        Assert.False(await postgres.TableExistsAsync("trading_bots"));
    }

    [PostgresFact]
    public async Task HostRestartRestoresCredentialsAndDoesNotRewriteUnchangedBots()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var first = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, new ConfigurationBuilder().Build());
        await first.InitializeAsync();
        Assert.Equal(160L, await postgres.CountAsync("trading_bots"));
        Assert.True(await postgres.CountAsync("trading_bot_holdings") > 0);

        await postgres.ExecuteAsync("""
            CREATE FUNCTION reject_bot_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'unchanged bot data should not be rewritten';
            END;
            $$;
            CREATE TRIGGER reject_bot_rewrite BEFORE INSERT OR UPDATE OR DELETE ON trading_bots
                FOR EACH ROW EXECUTE FUNCTION reject_bot_rewrite();
            CREATE TRIGGER reject_bot_rewrite BEFORE INSERT OR UPDATE OR DELETE ON trading_bot_holdings
                FOR EACH ROW EXECUTE FUNCTION reject_bot_rewrite();
            """);
        var registered = await first.RegisterAsync("TraderOne", "existing-password");

        var restarted = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, new ConfigurationBuilder().Build());
        await restarted.InitializeAsync();
        var unauthorized = await Assert.ThrowsAsync<TradingException>(() => restarted.GetPortfolioAsync(registered.Token));
        Assert.Equal("unauthorized", unauthorized.Code);
        var session = await restarted.LoginAsync("traderone", "existing-password");
        Assert.Equal("TraderOne", session.Username);
        Assert.Equal(1_000_000L, (await restarted.GetPortfolioAsync(session.Token)).Cash);
    }

    [PostgresFact]
    public async Task FailedCommitDoesNotLeavePartialNormalizedState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        Assert.Null(await persistence.LoadAsync());
        await persistence.SaveAsync(CreateSave(), previous: null);
        var previous = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        var next = Advance(previous);

        // Wait until commit to reject an order write, after the transaction can touch other tables.
        await postgres.ExecuteAsync("""
            CREATE FUNCTION reject_order_write() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'test rejected order write' USING ERRCODE = '23514', CONSTRAINT = 'test_reject_order_write';
            END;
            $$;
            CREATE CONSTRAINT TRIGGER reject_order_write
                AFTER INSERT OR UPDATE ON trading_orders DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION reject_order_write();
            """);

        var failure = await Record.ExceptionAsync(() => persistence.SaveAsync(next, previous));
        Assert.NotNull(failure);
        var postgresFailure = Assert.IsType<PostgresException>(failure.GetBaseException());
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresFailure.SqlState);
        Assert.Equal("test_reject_order_write", postgresFailure.ConstraintName);
        AssertSave(previous, await postgres.CreatePersistence().LoadAsync());
        await AssertNormalizedRowsAsync(postgres, previous);
        Assert.Empty(await persistence.ReadBotWorkHistoryAsync(1));
    }

    [PostgresFact]
    public async Task LivingWorldRoundTripsAndResetLeavesUnrelatedRowsAlone()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = "DELETE-MARKETERA-DATA",
        }).Build();
        var persistence = postgres.CreatePersistence();
        var host = new TradingHost(persistence, TimeProvider.System, settings);
        await host.InitializeAsync();
        var player = await host.RegisterAsync("EstateOwner", "test-password");
        await host.ActLivingAsync(player.Token, "produce", "grain", null, 1, null);
        await host.ActLivingAsync(player.Token, "produce", "wood", null, 3, null);
        var rules = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(rules with
        {
            Catalog = [.. rules.Catalog, new("test-item", "Test item", LivingItemKind.Commodity, 120)],
            Recipes = [.. rules.Recipes, new("test-item", 2, 1, 0, [new("wood", 1), new("grain", 2)])],
        });
        var withWood = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(withWood with { Recipes = withWood.Recipes.Select(recipe => recipe.Item == "clothes"
            ? recipe with { Inputs = [new("wood", 2)] } : recipe).ToArray() });
        var withIron = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(withIron with { Recipes = withIron.Recipes.Select(recipe => recipe.Item == "clothes"
            ? recipe with { Inputs = [new("iron", 3)] } : recipe).ToArray() });
        var withoutInputs = (await host.GetLivingRulesAsync())!;
        await host.UpdateLivingRulesAsync(withoutInputs with { Recipes = withoutInputs.Recipes.Select(recipe => recipe.Item == "clothes"
            ? recipe with { Inputs = [] } : recipe).ToArray() });
        var first = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        Assert.Equal(160, first.World.Bots.Length);
        Assert.DoesNotContain(first.World.Living!.Rules.Catalog, item => item.Kind == LivingItemKind.Housing);
        var livingPlayer = first.World.Living.Players.Single(entry => entry.PlayerId == Assert.Single(first.Accounts).PlayerId).State;
        Assert.Equal("grain", livingPlayer.Job!.Item);
        var queued = Assert.Single(livingPlayer.WorkQueue!);
        Assert.Equal(("wood", 3), (queued.Item, queued.RemainingBatches));
        Assert.Empty(first.World.Living.Rules.Recipes.Single(recipe => recipe.Item == "clothes").Inputs);
        AssertSave(first, await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(1, await postgres.CountAsync("living_catalog", "WHERE \"Item\" = 'test-item'"));
        Assert.Equal(0, await postgres.CountAsync("living_catalog", "WHERE \"Kind\" = 6"));
        Assert.Equal(2, await postgres.CountAsync("living_recipe_inputs", "WHERE \"Recipe\" = 'test-item'"));
        Assert.Equal(0, await postgres.CountAsync("living_housing_plans"));
        await postgres.ExecuteAsync("CREATE TABLE unrelated (id integer); INSERT INTO unrelated VALUES (42);");
        await postgres.ExecuteAsync("""
            CREATE TABLE world_snapshots ("Id" integer PRIMARY KEY, "PayloadJson" text);
            INSERT INTO world_snapshots VALUES (1, 'legacy-shop'), (2, 'legacy-trading'), (3, 'unrelated');
            """);
        await postgres.ResetLivingAsync(settings);
        Assert.Equal(0, await postgres.CountAsync("trading_worlds"));
        Assert.Equal(0, await postgres.CountAsync("trading_accounts"));
        Assert.Equal(0, await postgres.CountAsync("living_settings"));
        Assert.Equal(0, await postgres.CountAsync("living_recipe_inputs"));
        Assert.Equal(1, await postgres.CountAsync("unrelated"));
        Assert.Equal(1, await postgres.CountAsync("world_snapshots", "WHERE \"Id\" = 3"));
        Assert.Equal(0, await postgres.CountAsync("world_snapshots", "WHERE \"Id\" IN (1, 2)"));
        Assert.Null(await persistence.LoadAsync());
    }

    [Fact]
    public void MarketSeriesHaveKeyedRelationshipsToTheirMarket()
    {
        // Reading EF metadata does not open a connection.
        var options = new DbContextOptionsBuilder<WorldDbContext>().UseNpgsql("Host=localhost;Database=unused").Options;
        using var db = new WorldDbContext(options);
        var market = Assert.Single(db.Model.GetEntityTypes(), entity => entity.GetTableName() == "trading_markets");
        foreach (var (table, timeProperty) in new[]
                 {
                     ("trading_price_history", "Hour"),
                     ("trading_intraday_points", "Hour"),
                     ("trading_daily_candles", "Day"),
                 })
        {
            var series = Assert.Single(db.Model.GetEntityTypes(), entity => entity.GetTableName() == table);
            var foreignKey = Assert.Single(series.GetForeignKeys(), key => key.PrincipalEntityType == market);
            Assert.Equal("Category", Assert.Single(foreignKey.Properties).Name);
            var primaryKey = series.FindPrimaryKey();
            Assert.NotNull(primaryKey);
            Assert.Equal("Category", primaryKey.Properties[0].Name);
            Assert.Equal(timeProperty, primaryKey.Properties[1].Name);
        }
    }

    [PostgresFact]
    public async Task CityStockAdjustmentsCommitWithTheWorldAndDoNotAppendOnNullOrFailure()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        await persistence.LoadAsync();
        await postgres.ExecuteAsync("DROP TABLE trading_city_stock_adjustments");
        await persistence.LoadAsync();
        Assert.True(await postgres.TableExistsAsync("trading_city_stock_adjustments"));
        Assert.Empty(await persistence.ReadCityStockAdjustmentsAsync(1));

        var save = CreateSave();
        var at = new DateTimeOffset(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
        var row = new CityStockAdjustmentRow
        {
            Operator = "EconomyOperator",
            CityId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Item = "ration",
            BeforeQuantity = 1,
            AfterQuantity = 2,
            At = at,
        };
        await persistence.SaveAsync(save, previous: null, cityDay: null, adjustments: [row]);
        var stored = Assert.Single(await postgres.CreatePersistence().ReadCityStockAdjustmentsAsync(1));
        Assert.Equal(("EconomyOperator", "ration", 1, 2, at),
            (stored.Operator, stored.Item, stored.BeforeQuantity, stored.AfterQuantity, stored.At));

        var loaded = await persistence.LoadAsync();
        await persistence.SaveAsync(loaded!, loaded, null, null);
        Assert.Single(await persistence.ReadCityStockAdjustmentsAsync(1));

        await postgres.ExecuteAsync("""
            CREATE FUNCTION reject_adjustment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW."AfterQuantity" = 9 THEN
                    RAISE EXCEPTION 'test rejected adjustment';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER reject_adjustment BEFORE INSERT ON trading_city_stock_adjustments
                FOR EACH ROW EXECUTE FUNCTION reject_adjustment();
            """);
        var rejected = new CityStockAdjustmentRow
        {
            Operator = "EconomyOperator",
            CityId = row.CityId,
            Item = "clothes",
            BeforeQuantity = 3,
            AfterQuantity = 9,
            At = at,
        };
        await Assert.ThrowsAnyAsync<Exception>(() => persistence.SaveAsync(loaded!, loaded, null, [rejected]));
        var still = Assert.Single(await postgres.CreatePersistence().ReadCityStockAdjustmentsAsync(1));
        Assert.Equal(2, still.AfterQuantity);
    }

    private static TradingSave CreateSave()
    {
        var playerId = Guid.NewGuid();
        var turnover = new TradingTurnover(WideValue, WideValue + 1, WideValue + 2);
        var grain = new TradingMarketSnapshot("grain", 10_000, 37, 45, 67,
            [new(29, 9_800), new(30, 9_900), new(30, 9_950), new(31, 10_000)],
            PreviousClose: 9_800, Open: 9_900, DayPreviousClose: 9_800,
            Intraday: [new(6, 9_900, turnover), new(7, 10_000)],
            Candles: [new(0, 9_700, 9_950, 9_600, 9_800, turnover, 9_650, 5)], Turnover: turnover);
        var cloth = new TradingMarketSnapshot("cloth", 15_000, 0, 0, 0, [], Close: 15_000, Intraday: [], Candles: []);
        var iron = new TradingMarketSnapshot("iron", 20_000, 0, 0, 0, []);
        var player = new TradingPlayerSnapshot(playerId,
            new(1_000_000, [new("grain", 7, 70_123.4567m), new("cloth", 2)]),
            [new(30, "grain", "sell", 1, 9_900, 9_900, 990_050, -WideValue, 50),
             new(31, "grain", "buy", 1, 10_000, 10_000, 1_000_000, null)]);
        TradingPortfolio[] bots = [new(900_000, [new("grain", 12)]), new(850_000, [])];
        TradingOrderSnapshot[] orders =
        [
            new(new(41, "grain", "buy", 3, 10_000, 2, "partial", 31), playerId, null, 10_000),
            new(new(42, "grain", "sell", 4, 10_500, 4, "open", 31), null, 0, 0),
        ];
        var living = new LivingSnapshot(LivingRules.Default,
            [new(playerId, new([new(1, "grain", 7, 0, playerId, null, "startup", []),
                new(2, "cloth", 2, 0, playerId, null, "startup", [])], null, []))],
            [new([new(3, "grain", 12, 0, null, 0, "startup", [])], null, []), new([], null, [])], 3, 0);
        return new(new(31, [grain, cloth, iron], [player], bots, orders, LastOrderId: 47, Living: living),
            [new(playerId, "TraderOne", "existing-password-hash")]);
    }

    private static TradingSave Advance(TradingSave previous)
    {
        var world = previous.World;
        var grain = world.Markets[0];
        var player = world.Players[0];
        var playerOrder = world.Orders![0];
        return previous with
        {
            World = world with
            {
                Hour = 32,
                Markets = [grain with { MidFen = 10_025, History = [.. grain.History.Skip(1), new(32, 10_025)] },
                    .. world.Markets.Skip(1)],
                Players = [player with { Portfolio = player.Portfolio with { Cash = 989_975 } }],
                Orders = [playerOrder with { Order = playerOrder.Order with { Remaining = 1 }, FilledNotional = 20_000 }],
            },
        };
    }

    // Record equality is shallow for the nested arrays; compare the entire DTO, including array order and nulls.
    private static void AssertSave(TradingSave expected, TradingSave? actual) =>
        Assert.Equal(JsonSerializer.Serialize(expected, Json), JsonSerializer.Serialize(actual, Json));

    private static async Task AssertNormalizedRowsAsync(PostgresSchema postgres, TradingSave save)
    {
        var world = save.World;
        foreach (var (table, count) in new[]
                 {
                     ("trading_worlds", 1),
                     ("trading_accounts", save.Accounts.Length),
                     ("trading_players", world.Players.Length),
                     ("trading_bots", world.Bots.Length),
                     ("trading_player_holdings", world.Players.Sum(player => player.Portfolio.Holdings.Length)),
                     ("trading_bot_holdings", world.Bots.Sum(bot => bot.Holdings.Length)),
                     ("trading_fills", world.Players.Sum(player => player.Trades?.Length ?? 0)),
                     ("trading_orders", world.Orders?.Length ?? 0),
                     ("trading_markets", world.Markets.Length),
                     ("trading_price_history", world.Markets.Sum(market => market.History.Length)),
                     ("trading_intraday_points", world.Markets.Sum(market => market.Intraday?.Length ?? 0)),
                     ("trading_daily_candles", world.Markets.Sum(market => market.Candles?.Length ?? 0)),
                 })
        {
            var actual = await postgres.CountAsync(table);
            Assert.True(actual == count, $"Expected {count} rows in {table}, found {actual}.");
        }
    }
}
