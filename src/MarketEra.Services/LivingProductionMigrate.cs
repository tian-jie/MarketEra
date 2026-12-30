using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public static class LivingProductionMigrate
{
    internal static async Task ApplySchemaPatchesAsync(WorldDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE living_batches SET "Status" = 0
            WHERE "FinishedHour" IS NOT NULL
            """);
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE living_batches SET "Status" = 2
            WHERE "FinishedHour" IS NULL AND "StartedHour" IS NOT NULL
            """);
    }
}