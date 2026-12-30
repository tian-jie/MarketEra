using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public static class LivingRuntimeMigrate
{
    private const string RequiredConfirmation = "MIGRATE-LIVING-RUNTIME";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        if (!string.Equals(configuration["Living:MigrateConfirmation"], RequiredConfirmation, StringComparison.Ordinal))
            throw new InvalidOperationException("The living-runtime migration requires the exact Living:MigrateConfirmation value.");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await WorldDatabase.EnsureSchemaAsync(db);

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Set<LivingWorldRow>().AsNoTracking().AnyAsync())
            throw new InvalidOperationException("Living runtime rows already exist; migration refused.");

        var payload = await db.Set<TradingWorldRow>().AsNoTracking()
            .Where(row => row.Id == TradingWorldRow.SingletonId)
            .Select(row => row.LivingState)
            .SingleOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(payload))
            throw new InvalidOperationException("LivingState JSON is missing; migration refused.");

        var legacy = JsonSerializer.Deserialize<LegacyLivingState>(payload, Json)
            ?? throw new InvalidOperationException("Living economy state is empty.");
        var rules = await LivingRuleRows.ReadAsync(db, TradingWorldRow.SingletonId)
            ?? throw new InvalidOperationException("Living rules are missing.");
        var living = new LivingSnapshot(rules, legacy.Players, legacy.Bots, legacy.LastBatchId, legacy.LastAssetId,
            legacy.Housing, legacy.City, legacy.CityOpening, legacy.BotTarget, legacy.ResidentRatioTenThousandths);
        await LivingRuntimeRows.ApplyAsync(db, living, previous: null);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE trading_worlds SET "LivingState" = NULL WHERE "Id" = 1
            """);
        await transaction.CommitAsync();
    }

    private sealed record LegacyLivingState(LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] Bots,
        long LastBatchId, long LastAssetId, HousingSnapshot? Housing, CityConsumptionSnapshot? City = null,
        CityWarehouseOpening? CityOpening = null, int BotTarget = 160, int ResidentRatioTenThousandths = 10_000);
}