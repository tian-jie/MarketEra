using MarketEra.Economy.Trading;
using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public static class WorldDatabase
{
    public static async Task InitializeAsync(IServiceProvider services)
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
            if (await TableExistsAsync(db, "trading_bots") || await TableExistsAsync(db, "living_actors"))
                throw new InvalidOperationException(
                    "The database uses the legacy trading schema. Run --reset-living-world with Living__ResetConfirmation=DELETE-MARKETERA-DATA.");
            if (!await TableExistsAsync(db, "trading_holders"))
                throw new InvalidOperationException(
                    "The database schema is out of date. Run --reset-living-world with Living__ResetConfirmation=DELETE-MARKETERA-DATA.");
            if (!await ColumnExistsAsync(db, "trading_accounts", "LastAuthenticatedAt"))
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE trading_accounts ADD COLUMN IF NOT EXISTS "LastAuthenticatedAt" timestamp with time zone
                    """);
            if (!await ColumnExistsAsync(db, "living_recipes", "ToolHours"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE living_recipes ADD COLUMN IF NOT EXISTS "ToolHours" integer""");
            if (!await ColumnExistsAsync(db, "living_batches", "Status"))
            {
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE living_batches
                        ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0,
                        ADD COLUMN IF NOT EXISTS "QueuePosition" integer,
                        ADD COLUMN IF NOT EXISTS "PlannedEndHour" bigint,
                        ADD COLUMN IF NOT EXISTS "WorkId" integer NOT NULL DEFAULT 0,
                        ADD COLUMN IF NOT EXISTS "FailureReason" text
                    """);
                await LivingProductionMigrate.ApplySchemaPatchesAsync(db);
            }
            if (!await ColumnExistsAsync(db, "trading_daily_candles", "Volume"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE trading_daily_candles ADD COLUMN IF NOT EXISTS "Volume" bigint""");
            if (!await TableExistsAsync(db, "trading_city_warehouse_days"))
                await db.Database.ExecuteSqlRawAsync("""
                    CREATE TABLE IF NOT EXISTS trading_city_warehouse_days (
                        "Day" bigint CONSTRAINT "PK_trading_city_warehouse_days" PRIMARY KEY,
                        "Population" integer NOT NULL,
                        "Rations" integer NOT NULL,
                        "Clothes" integer NOT NULL,
                        "RationsReceived" bigint,
                        "RationsIssued" bigint,
                        "ClothesReceived" bigint,
                        "ClothesIssued" bigint
                    )
                    """);
            else if (!await ColumnExistsAsync(db, "trading_city_warehouse_days", "RationsReceived"))
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE trading_city_warehouse_days
                        ADD COLUMN IF NOT EXISTS "RationsReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "RationsIssued" bigint,
                        ADD COLUMN IF NOT EXISTS "ClothesReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "ClothesIssued" bigint
                    """);
            if (!await ColumnExistsAsync(db, "trading_city_warehouse_days", "FineRation"))
                await db.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE trading_city_warehouse_days
                        ADD COLUMN IF NOT EXISTS "FineRation" integer,
                        ADD COLUMN IF NOT EXISTS "FineRationReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "FineRationIssued" bigint,
                        ADD COLUMN IF NOT EXISTS "FineClothes" integer,
                        ADD COLUMN IF NOT EXISTS "FineClothesReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "FineClothesIssued" bigint,
                        ADD COLUMN IF NOT EXISTS "Jewelry" integer,
                        ADD COLUMN IF NOT EXISTS "JewelryReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "JewelryIssued" bigint,
                        ADD COLUMN IF NOT EXISTS "Decoration" integer,
                        ADD COLUMN IF NOT EXISTS "DecorationReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "DecorationIssued" bigint,
                        ADD COLUMN IF NOT EXISTS "FineFurnishing" integer,
                        ADD COLUMN IF NOT EXISTS "FineFurnishingReceived" bigint,
                        ADD COLUMN IF NOT EXISTS "FineFurnishingIssued" bigint
                    """);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS trading_city_stock_adjustments (
                    "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
                    "Operator" text NOT NULL,
                    "CityId" uuid NOT NULL,
                    "Item" text NOT NULL,
                    "BeforeQuantity" integer NOT NULL,
                    "AfterQuantity" integer NOT NULL,
                    "At" timestamp with time zone NOT NULL,
                    CONSTRAINT "PK_trading_city_stock_adjustments" PRIMARY KEY ("Id")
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
