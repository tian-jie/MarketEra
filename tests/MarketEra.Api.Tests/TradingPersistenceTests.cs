using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace MarketEra.Api.Tests;

public sealed class TradingPersistenceTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly DateTime LegacyTimestamp = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly Int128 WideValue = (Int128)decimal.MaxValue + 12_345;

    [PostgresFact]
    public async Task EmptyDatabaseMigratesAndRoundTripsNormalizedState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var persistence = postgres.CreatePersistence();
        Assert.Null(await persistence.LoadAsync());
        Assert.Equal(0L, await postgres.CountAsync("trading_worlds"));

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
    public async Task FirstLoadImportsOnlyTradingRowAndLaterLoadsTrustRelationalState()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        const string retiredShopJson = "{\"retiredShop\":true}";
        var legacy = CreateSave();
        var legacyJson = JsonSerializer.Serialize(legacy, Json);
        await postgres.ExecuteAsync("""
            CREATE TABLE world_snapshots (
                "Id" int PRIMARY KEY,
                "PayloadJson" text NOT NULL,
                "UpdatedAt" timestamptz NOT NULL
            );
            INSERT INTO world_snapshots ("Id", "PayloadJson", "UpdatedAt")
            VALUES (1, @shop, @updated), (2, @trading, @updated);
            """, new("shop", retiredShopJson), new("trading", legacyJson), new("updated", LegacyTimestamp));

        var persistence = postgres.CreatePersistence();
        var imported = Assert.IsType<TradingSave>(await persistence.LoadAsync());
        AssertSave(legacy, imported);
        await AssertNormalizedRowsAsync(postgres, legacy);
        AssertSave(imported, await postgres.CreatePersistence().LoadAsync());
        await AssertNormalizedRowsAsync(postgres, legacy);
        await postgres.AssertLegacyRowAsync(1, retiredShopJson, LegacyTimestamp);
        await postgres.AssertLegacyRowAsync(2, legacyJson, LegacyTimestamp);

        var next = Advance(imported);
        await persistence.SaveAsync(next, imported);
        AssertSave(next, await postgres.CreatePersistence().LoadAsync());
        await postgres.AssertLegacyRowAsync(1, retiredShopJson, LegacyTimestamp);
        await postgres.AssertLegacyRowAsync(2, legacyJson, LegacyTimestamp);

        // Simulate an out-of-band change to the rollback copy, not a write by TradingPersistence.
        var staleJson = JsonSerializer.Serialize(legacy with { World = legacy.World with { Hour = 28 } }, Json);
        var staleTimestamp = LegacyTimestamp.AddDays(1);
        await postgres.ExecuteAsync("""
            UPDATE world_snapshots SET "PayloadJson" = @payload, "UpdatedAt" = @updated WHERE "Id" = 2;
            """, new("payload", staleJson), new("updated", staleTimestamp));
        AssertSave(next, await postgres.CreatePersistence().LoadAsync());
        await AssertNormalizedRowsAsync(postgres, next);
        await postgres.AssertLegacyRowAsync(1, retiredShopJson, LegacyTimestamp);
        await postgres.AssertLegacyRowAsync(2, staleJson, staleTimestamp);
    }

    [PostgresFact]
    public async Task InvalidLegacyStateDoesNotCreateWorldAndCanBeRetried()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        const string invalidJson = "null";
        await postgres.ExecuteAsync("""
            CREATE TABLE world_snapshots (
                "Id" int PRIMARY KEY,
                "PayloadJson" text NOT NULL,
                "UpdatedAt" timestamptz NOT NULL
            );
            INSERT INTO world_snapshots ("Id", "PayloadJson", "UpdatedAt") VALUES (2, @payload, @updated);
            """, new("payload", invalidJson), new("updated", LegacyTimestamp));

        var persistence = postgres.CreatePersistence();
        await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadAsync());
        Assert.Equal(0L, await postgres.CountAsync("trading_worlds"));
        Assert.Equal(0L, await postgres.CountAsync("trading_accounts"));
        await postgres.AssertLegacyRowAsync(2, invalidJson, LegacyTimestamp);

        var repaired = CreateSave();
        await postgres.ExecuteAsync("""
            UPDATE world_snapshots SET "PayloadJson" = @payload WHERE "Id" = 2;
            """, new NpgsqlParameter("payload", JsonSerializer.Serialize(repaired, Json)));
        AssertSave(repaired, await persistence.LoadAsync());
    }

    [PostgresFact]
    public async Task HostRestartRestoresCredentialsAndDoesNotRewriteUnchangedBots()
    {
        await using var postgres = await PostgresSchema.CreateAsync();
        var first = new TradingHost(postgres.CreatePersistence(), TimeProvider.System);
        await first.InitializeAsync();
        Assert.Equal(10_000L, await postgres.CountAsync("trading_bots"));
        Assert.Equal(30_000L, await postgres.CountAsync("trading_bot_holdings"));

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

        var restarted = new TradingHost(postgres.CreatePersistence(), TimeProvider.System);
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

    [Fact]
    public async Task FileModeRoundTripsExistingJsonWithoutDatabaseServices()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var root = Directory.CreateTempSubdirectory("marketera-trading-file-tests-");
        try
        {
            var path = Path.Combine(root.FullName, "trading-world.json");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Trading:UseFileSnapshots"] = "true",
                ["Trading:SnapshotPath"] = "trading-world.json",
            }).Build();
            var persistence = CreatePersistence(services, configuration, root.FullName);
            Assert.Null(await persistence.LoadAsync());

            var existing = CreateSave();
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(existing, Json));
            var loaded = Assert.IsType<TradingSave>(await persistence.LoadAsync());
            AssertSave(existing, loaded);

            var next = Advance(loaded);
            await persistence.SaveAsync(next, loaded);
            AssertSave(next, JsonSerializer.Deserialize<TradingSave>(await File.ReadAllTextAsync(path), Json));
            AssertSave(next, await CreatePersistence(services, configuration, root.FullName).LoadAsync());
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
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
        TradingPortfolio[] bots = [new(900_000, [new("grain", 12)]), new(850_000, [])];
        TradingOrderSnapshot[] orders =
        [
            new(new(41, "grain", "buy", 3, 10_000, 2, "partial", 31), playerId, null, 10_000),
            new(new(42, "grain", "sell", 4, 10_500, 4, "open", 31), null, 0, 0),
        ];
        return new(new(31, [grain, cloth, iron], [player], bots, orders, LastOrderId: 47, BotStartingInventoryApplied: true),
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

    private static TradingPersistence CreatePersistence(ServiceProvider services, IConfiguration configuration, string root) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), configuration, new TestHostEnvironment { ContentRootPath = root });

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(TradingPersistenceTests);
        public required string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class PostgresSchema(string schema, string connectionString, ServiceProvider services) : IAsyncDisposable
    {
        public static async Task<PostgresSchema> CreateAsync()
        {
            var schema = $"marketera_test_{Guid.NewGuid():N}";
            var connectionString = new NpgsqlConnectionStringBuilder(
                Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable))
            {
                SearchPath = schema,
                Pooling = false,
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<WorldDbContext>().UseNpgsql(connectionString).Options;
            var services = new ServiceCollection().AddScoped(_ => new WorldDbContext(options)).BuildServiceProvider();
            var database = new PostgresSchema(schema, connectionString, services);
            try
            {
                await database.ExecuteAsync($"CREATE SCHEMA \"{schema}\"");
                return database;
            }
            catch
            {
                await services.DisposeAsync();
                throw;
            }
        }

        public TradingPersistence CreatePersistence() => TradingPersistenceTests.CreatePersistence(
            services, new ConfigurationBuilder().Build(), AppContext.BaseDirectory);

        public async Task ExecuteAsync(string sql, params NpgsqlParameter[] parameters)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            await command.ExecuteNonQueryAsync();
        }

        public async Task<long> CountAsync(string table, string predicate = "")
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\" {predicate}", connection);
            return Assert.IsType<long>(await command.ExecuteScalarAsync());
        }

        public async Task AssertLegacyRowAsync(int id, string payload, DateTime timestamp)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("""
                SELECT "PayloadJson", "UpdatedAt" FROM world_snapshots WHERE "Id" = @id
                """, connection);
            command.Parameters.AddWithValue("id", id);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"Missing legacy row {id}.");
            Assert.Equal(payload, reader.GetString(0));
            Assert.Equal(timestamp, reader.GetDateTime(1));
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await services.DisposeAsync();
            }
            finally
            {
                await ExecuteAsync($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
            }
        }
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    internal const string EnvironmentVariable = "MARKETERA_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
            Skip = $"Set {EnvironmentVariable} to a PostgreSQL connection string to run this test.";
    }
}
