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
                     "trading_daily_candles", "trading_players", "trading_accounts",
                     "trading_player_holdings", "trading_fills", "trading_orders",
                     "living_settings", "living_catalog", "living_recipes", "living_recipe_inputs",
                     "living_housing_settings", "living_housing_plans",
                     "living_city_settings", "living_city_consumption",
                 })
            Assert.True(await postgres.TableExistsAsync(table), $"Missing table {table}.");
        // The bot-era schema is gone for good: the city demand system replaces it.
        Assert.False(await postgres.TableExistsAsync("trading_bots"));
        Assert.False(await postgres.TableExistsAsync("trading_bot_holdings"));

        var initial = CreateSave();
        await persistence.SaveAsync(initial, previous: null);

        var loaded = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        AssertSave(initial, loaded);
        await AssertNormalizedRowsAsync(postgres, initial);
        Assert.Equal(1L, await postgres.CountAsync("living_city_settings"));
        Assert.Equal((long)initial.World.Living!.Rules.City!.Consumption!.Length,
            await postgres.CountAsync("living_city_consumption"));

        var player = loaded.World.Players[0];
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
        var settings = new ConfigurationBuilder().Build();

        await WorldDatabase.InitializeAsync(postgres.Services, settings);

        var expected = InitialWorld.Create(settings).World.Living!.Rules;
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds"));
        Assert.Equal(1L, await postgres.CountAsync("living_settings"));
        Assert.Equal((long)expected.Catalog.Length, await postgres.CountAsync("living_catalog"));
        Assert.Equal((long)expected.Recipes.Length, await postgres.CountAsync("living_recipes"));
        Assert.Equal(2L, await postgres.CountAsync("living_housing_plans"));
        Assert.Equal(1L, await postgres.CountAsync("living_city_settings"));
        Assert.Equal((long)expected.City!.Consumption!.Length, await postgres.CountAsync("living_city_consumption"));

        var loaded = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(expected.StatusPromotionDays, loaded.World.Living!.Rules.StatusPromotionDays);
        Assert.Equal(expected.Catalog.Select(item => item.Id),
            loaded.World.Living.Rules.Catalog.Select(item => item.Id));
        Assert.Equal(expected.City.TaxFenPerResidentDay, loaded.World.Living.Rules.City!.TaxFenPerResidentDay);
        Assert.Equal(expected.City.Consumption!.Select(rule => rule.Item),
            loaded.World.Living.Rules.City.Consumption!.Select(rule => rule.Item));
        Assert.Empty(loaded.World.Players);

        // Re-running the initializer keeps the committed world instead of reseeding it.
        await WorldDatabase.InitializeAsync(postgres.Services, settings);
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds"));
    }

    [PostgresFact]
    public async Task WorldSnapshotsAreNeverRead()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        await postgres.ExecuteAsync("""
            CREATE TABLE world_snapshots ("Id" int PRIMARY KEY, "PayloadJson" text);
            INSERT INTO world_snapshots VALUES (2, @payload);
            """, new NpgsqlParameter("payload", "{\"Hour\":42}"));

        await WorldDatabase.InitializeAsync(postgres.Services, new ConfigurationBuilder().Build());

        var save = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(0L, save.World.Hour);
        Assert.Equal(1L, await postgres.CountAsync("living_city_settings"));
        Assert.Equal(1L, await postgres.CountAsync("world_snapshots",
            "WHERE \"Id\" = 2 AND \"PayloadJson\" = '{\"Hour\":42}'"));
    }

    [PostgresFact]
    public async Task LegacyMigrationHistoryTriggersRebuild()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        // A database created by the retired migration-based version is rebuilt from scratch.
        await postgres.ExecuteAsync("""
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY, "ProductVersion" text);
            CREATE TABLE trading_worlds ("Id" int PRIMARY KEY, "Hour" bigint, "Leftover" text);
            INSERT INTO trading_worlds VALUES (1, 999, 'legacy');
            """);

        await WorldDatabase.InitializeAsync(postgres.Services, new ConfigurationBuilder().Build());

        Assert.False(await postgres.TableExistsAsync("\"__EFMigrationsHistory\""));
        var save = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(0L, save.World.Hour);
        Assert.Equal(1L, await postgres.CountAsync("trading_worlds"));
        Assert.False(await postgres.TableExistsAsync("trading_bots"));
        Assert.Equal(1L, await postgres.CountAsync("living_city_settings"));
    }

    [PostgresFact]
    public async Task LegacyMealColumnsTriggerRebuild()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        // A database created before the meal requirement was removed carries its columns.
        await postgres.ExecuteAsync("""
            CREATE TABLE trading_worlds ("Id" int PRIMARY KEY);
            CREATE TABLE living_settings ("WorldId" int PRIMARY KEY, "MealBudget" bigint NOT NULL, "MealEveryHours" int NOT NULL);
            INSERT INTO trading_worlds VALUES (1);
            INSERT INTO living_settings VALUES (1, 1200, 24);
            """);

        await WorldDatabase.InitializeAsync(postgres.Services, new ConfigurationBuilder().Build());

        var save = Assert.IsType<TradingSave>(await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(0L, save.World.Hour);
        Assert.Equal(1L, await postgres.CountAsync("living_settings"));
        Assert.False(await postgres.ColumnExistsAsync("living_settings", "mealbudget"));
    }

    [PostgresFact]
    public async Task HostRestartRestoresCredentialsAndDoesNotRewriteUnchangedRows()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var first = new TradingHost(postgres.CreatePersistence(), TimeProvider.System, new ConfigurationBuilder().Build());
        await first.InitializeAsync();
        Assert.Equal(1L, await postgres.CountAsync("living_settings"));
        Assert.Equal(1L, await postgres.CountAsync("living_city_settings"));

        // Registering a player changes only the participant rows; catalog, market and city
        // demand rows must not be rewritten by the save.
        await postgres.ExecuteAsync("""
            CREATE FUNCTION reject_unchanged_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'unchanged data should not be rewritten';
            END;
            $$;
            CREATE TRIGGER reject_unchanged_rewrite BEFORE INSERT OR UPDATE OR DELETE ON living_catalog
                FOR EACH ROW EXECUTE FUNCTION reject_unchanged_rewrite();
            CREATE TRIGGER reject_unchanged_rewrite BEFORE INSERT OR UPDATE OR DELETE ON living_city_consumption
                FOR EACH ROW EXECUTE FUNCTION reject_unchanged_rewrite();
            CREATE TRIGGER reject_unchanged_rewrite BEFORE INSERT OR UPDATE OR DELETE ON trading_markets
                FOR EACH ROW EXECUTE FUNCTION reject_unchanged_rewrite();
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
            StatusPromotionDays = 7,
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
        Assert.Equal(7, first.World.Living!.Rules.StatusPromotionDays);
        Assert.Equal(2, first.World.Living.Rules.Catalog.Count(item => item.Kind == LivingItemKind.Housing));
        Assert.Equal("grain", Assert.Single(first.World.Living.Players).State.Job!.Item);
        Assert.Equal(("wood", 3), (Assert.Single(first.World.Living.Players[0].State.WorkQueue!).Item,
            first.World.Living.Players[0].State.WorkQueue![0].RemainingBatches));
        Assert.Empty(first.World.Living.Rules.Recipes.Single(recipe => recipe.Item == "clothes").Inputs);
        AssertSave(first, await postgres.CreatePersistence().LoadAsync());
        Assert.Equal(1, await postgres.CountAsync("living_settings", "WHERE \"StatusPromotionDays\" = 7"));
        Assert.Equal(1, await postgres.CountAsync("living_catalog", "WHERE \"Item\" = 'test-item'"));
        Assert.Equal(2, await postgres.CountAsync("living_catalog", "WHERE \"Kind\" = 6"));
        Assert.Equal(2, await postgres.CountAsync("living_recipe_inputs", "WHERE \"Recipe\" = 'test-item'"));
        Assert.Equal(2, await postgres.CountAsync("living_housing_plans"));
        Assert.Equal(1, await postgres.CountAsync("living_city_settings"));
        Assert.Equal(4, await postgres.CountAsync("living_city_consumption"));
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
        Assert.Equal(0, await postgres.CountAsync("living_city_settings"));
        Assert.Equal(0, await postgres.CountAsync("living_city_consumption"));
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

    private static TradingSave CreateSave()
    {
        var playerId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var turnover = new TradingTurnover(WideValue, WideValue + 1, WideValue + 2);
        var grain = new TradingMarketSnapshot("grain", 10_000, 37, 45, 67,
            [new(29, 9_800), new(30, 9_900), new(30, 9_950), new(31, 10_000)],
            PreviousClose: 9_800, Open: 9_900, DayPreviousClose: 9_800,
            Intraday: [new(6, 9_900, turnover), new(7, 10_000)],
            Candles: [new(0, 9_700, 9_950, 9_600, 9_800, turnover, 9_650)], Turnover: turnover);
        var cloth = new TradingMarketSnapshot("cloth", 15_000, 0, 0, 0, [], Close: 15_000, Intraday: [], Candles: []);
        var iron = new TradingMarketSnapshot("iron", 20_000, 0, 0, 0, []);
        var player = new TradingPlayerSnapshot(playerId,
            new(1_000_000, [new("grain", 7, 70_123.4567m), new("cloth", 2)]),
            [new(30, "grain", "sell", 1, 9_900, 9_900, 990_050, -WideValue, 50),
             new(31, "grain", "buy", 1, 10_000, 10_000, 1_000_000, null)]);
        var second = new TradingPlayerSnapshot(secondId, new(850_000, []), null, 20);
        TradingOrderSnapshot[] orders =
        [
            new(new(41, "grain", "buy", 3, 10_000, 2, "partial", 31), playerId, false, 10_000),
            new(new(42, "grain", "sell", 4, 10_500, 4, "open", 31), secondId, false, 0),
        ];
        return new(new(31, [grain, cloth, iron], [player, second], orders, 47, Living: LivingFor(playerId, secondId)),
            [new(playerId, "TraderOne", "existing-password-hash"),
             new(secondId, "TraderTwo", "second-password-hash")]);
    }

    // Living rules come from a real world capture so their relational round trip is exact;
    // the account states and the city payload carry the interesting edge cases.
    private static LivingSnapshot LivingFor(Guid playerId, Guid secondId)
    {
        var template = new TradingWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(32_500, 325_000) });
        LivingStatus Fresh() => new(55, 0, 0, 0, 1, 0, 0, 0, 0);
        return template.Capture().Living! with
        {
            Players =
            [
                new(playerId, new LivingAccountSnapshot(
                    [new LivingBatch(1, "grain", 7, 20, playerId, "production", []),
                     new LivingBatch(2, "cloth", 2, 21, playerId, "production", [])],
                    null, [], null, [], Fresh())),
                new(secondId, new LivingAccountSnapshot([], null, [], null, [], Fresh())),
            ],
            LastBatchId = 2,
            City = new CitySnapshot(new TradingPortfolio(50_000, [new TradingHolding("ration", 12)]),
                [new LivingBatch(3, "ration", 12, 25, null, "market", [])],
                [new CityDayRecord(1, 10, 10_000,
                    [new CityItemDay("ration", 10, 8, 2, 4, 42, 20, 880),
                     new CityItemDay("clothes", 1, 0, 1, 0, null, 0, 0)])],
                [new TradingFill(31, "ration", "buy", 8, 880, 7_040, 42_960, null, 50)]),
        };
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
                Players = [player with { Portfolio = player.Portfolio with { Cash = 989_975 } }, .. world.Players.Skip(1)],
                Orders = [playerOrder with { Order = playerOrder.Order with { Remaining = 1 }, FilledNotional = 20_000 },
                    .. world.Orders.Skip(1)],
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
                     ("trading_player_holdings", world.Players.Sum(player => player.Portfolio.Holdings.Length)),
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
