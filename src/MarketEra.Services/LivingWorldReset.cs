using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public static class LivingWorldReset
{
    private const string RequiredConfirmation = "DELETE-MARKETERA-DATA";

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        if (!string.Equals(configuration["Living:ResetConfirmation"], RequiredConfirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The living-world reset requires the exact Living:ResetConfirmation value.");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await WorldDatabase.EnsureSchemaAsync(db);

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE ONLY trading_worlds, ONLY trading_markets, ONLY trading_price_history,
                ONLY trading_intraday_points, ONLY trading_daily_candles, ONLY trading_players,
                ONLY trading_accounts, ONLY trading_holders, ONLY trading_fills, ONLY trading_orders,
                ONLY trading_city_warehouse_days, ONLY trading_city_stock_adjustments,
                ONLY living_settings, ONLY living_catalog, ONLY living_recipes, ONLY living_recipe_inputs,
                ONLY living_housing_settings, ONLY living_housing_plans,
                ONLY living_world, ONLY living_floating_goods, ONLY living_human_meta, ONLY living_batches,
                ONLY living_assets, ONLY living_work_queue, ONLY living_work_failures, ONLY living_skills
            CONTINUE IDENTITY RESTRICT
            """);
        if (await db.Database.SqlQueryRaw<bool>("""
            SELECT to_regclass('world_snapshots') IS NOT NULL AS "Value"
            """).SingleAsync())
        {
            await db.Database.ExecuteSqlRawAsync("""
                DELETE FROM ONLY world_snapshots WHERE "Id" IN (1, 2)
                """);
        }
        await transaction.CommitAsync();
    }
}