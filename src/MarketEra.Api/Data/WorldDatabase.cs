using MarketEra.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

// One-shot schema and seed initialization. There is no migration history and no
// data compatibility path: a database created by the retired migration-based
// version is rebuilt from scratch, and no snapshot table is ever read or written.
internal static class WorldDatabase
{
    internal static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await EnsureSchemaAsync(db);
        if (await db.Set<TradingWorldRow>().AsNoTracking().AnyAsync()) return;

        var persistence = scope.ServiceProvider.GetRequiredService<TradingPersistence>();
        await persistence.SaveAsync(InitialWorld.Create(configuration), previous: null);
    }

    internal static async Task EnsureSchemaAsync(WorldDbContext db)
    {
        // Databases created before the meal requirement was removed still carry its columns;
        // bot-era tables are dropped because the city demand system replaces them.
        if (await TableExistsAsync(db, "\"__EFMigrationsHistory\"") ||
            await ColumnExistsAsync(db, "living_settings", "mealbudget") ||
            await TableExistsAsync(db, "trading_bots"))
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TABLE IF EXISTS
                    trading_worlds, trading_markets, trading_price_history, trading_intraday_points,
                    trading_daily_candles, trading_players, trading_accounts, trading_bots,
                    trading_player_holdings, trading_bot_holdings, trading_fills, trading_orders,
                    living_settings, living_catalog, living_recipes, living_recipe_inputs,
                    living_housing_settings, living_housing_plans,
                    living_city_settings, living_city_consumption,
                    "__EFMigrationsHistory"
                """);
        }

        if (await TableExistsAsync(db, "trading_worlds")) return;
        if (!await db.Database.CanConnectAsync())
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
    }

    // The name is passed as a to_regclass text argument; quoted names match case-sensitively.
    private static Task<bool> TableExistsAsync(WorldDbContext db, string name) =>
        db.Database.SqlQuery<bool>($"""
            SELECT to_regclass({name}) IS NOT NULL AS "Value"
            """).SingleAsync();

    private static Task<bool> ColumnExistsAsync(WorldDbContext db, string table, string column) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM information_schema.columns
                WHERE table_schema = current_schema() AND lower(table_name) = lower({table})
                    AND lower(column_name) = lower({column})) AS "Value"
            """).SingleAsync();
}
