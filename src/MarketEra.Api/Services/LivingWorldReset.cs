using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public static class LivingWorldReset
{
    private const string RequiredConfirmation = "DELETE-MARKETERA-DATA";

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("Living:Enabled"))
            throw new InvalidOperationException("The living-world reset requires Living:Enabled to be true.");
        if (!string.Equals(configuration["Living:ResetConfirmation"], RequiredConfirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The living-world reset requires the exact Living:ResetConfirmation value.");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await WorldDatabase.EnsureSchemaAsync(db);

        await using var transaction = await db.Database.BeginTransactionAsync();
        // Keep this allowlist aligned with the EF trading mappings. RESTRICT refuses external FK dependencies.
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE ONLY trading_worlds, ONLY trading_markets, ONLY trading_price_history,
                ONLY trading_intraday_points, ONLY trading_daily_candles, ONLY trading_players,
                ONLY trading_accounts, ONLY trading_bots, ONLY trading_player_holdings,
                ONLY trading_bot_holdings, ONLY trading_fills, ONLY trading_orders,
                ONLY living_settings, ONLY living_catalog, ONLY living_recipes, ONLY living_recipe_inputs,
                ONLY living_housing_settings, ONLY living_housing_plans
            CONTINUE IDENTITY RESTRICT
            """);
        // Old MarketEra snapshot rows are cleared with the world; the table itself is never read.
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
