using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

internal static class WorldDatabase
{
    internal static async Task InitializeAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await EnsureSchemaAsync(db);
        if (await db.Set<TradingWorldRow>().AsNoTracking().AnyAsync()) return;

        var persistence = scope.ServiceProvider.GetRequiredService<TradingPersistence>();
        await persistence.SaveAsync(new TradingSave(TradingWorld.CreateCityWorld().Capture(), []), previous: null);
    }

    internal static async Task EnsureSchemaAsync(WorldDbContext db)
    {
        if (await TableExistsAsync(db, "\"__EFMigrationsHistory\""))
            throw new InvalidOperationException("The legacy migration-based schema is not supported. Use an empty schema for the city economy.");

        if (await TableExistsAsync(db, "trading_worlds"))
        {
            if (!await ColumnExistsAsync(db, "living_recipes", "ToolHours"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE living_recipes ADD COLUMN IF NOT EXISTS "ToolHours" integer""");
            if (!await ColumnExistsAsync(db, "trading_daily_candles", "Volume"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE trading_daily_candles ADD COLUMN IF NOT EXISTS "Volume" bigint""");
            if (!await TableExistsAsync(db, "trading_bot_work_days"))
                await db.Database.ExecuteSqlRawAsync("""
                    CREATE TABLE IF NOT EXISTS trading_bot_work_days (
                        "Day" bigint CONSTRAINT "PK_trading_bot_work_days" PRIMARY KEY,
                        "HoursObserved" integer NOT NULL,
                        "IdleHours" integer NOT NULL,
                        "WorkHours" text NOT NULL
                    )
                    """);
            return;
        }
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
            SELECT EXISTS (SELECT 1 FROM pg_attribute
                WHERE attrelid = to_regclass({table}) AND attname = {column} AND NOT attisdropped) AS "Value"
            """).SingleAsync();
}
