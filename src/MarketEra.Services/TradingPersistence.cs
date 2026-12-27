using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public sealed class TradingPersistence(IServiceScopeFactory scopes)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TradingSave?> LoadAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await WorldDatabase.EnsureSchemaAsync(db);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var world = await db.Set<TradingWorldRow>().AsNoTracking().SingleOrDefaultAsync();
        var save = world is null ? null : await ReadWorldAsync(db, world);
        await transaction.CommitAsync();
        return save;
    }

    public Task SaveAsync(TradingSave save, TradingSave? previous) => SaveAsync(save, previous, null);

    internal Task SaveAsync(TradingSave save, TradingSave? previous, CityWarehouseDay? cityDay) =>
        SaveAsync(save, previous, cityDay, null);

    internal async Task SaveAsync(TradingSave save, TradingSave? previous, CityWarehouseDay? cityDay,
        IReadOnlyList<CityStockAdjustmentRow>? adjustments)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        if (cityDay is not null) db.Add(cityDay);
        if (adjustments is { Count: > 0 }) db.AddRange(adjustments);
        await WriteWorldAsync(db, save, previous);
    }

    internal async Task<CityWarehouseDay[]> ReadCityHistoryAsync(int page)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        return await CityWarehouseDays.ReadPageAsync(db, page);
    }

    internal async Task<CityStockAdjustmentRow[]> ReadCityStockAdjustmentsAsync(int page)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        return await CityStockAdjustments.ReadPageAsync(db, page);
    }

    internal async Task<BotWorkDay[]> ReadBotWorkHistoryAsync(int page)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        return await BotWorkDays.ReadPageAsync(db, page);
    }

    private static async Task<TradingSave> ReadWorldAsync(WorldDbContext db, TradingWorldRow world)
    {
        var save = await TradingParticipantRows.ReadAsync(db, world);
        var rules = await LivingRuleRows.ReadAsync(db, world.Id);
        if (world.LivingState is not { } payload)
        {
            if (rules is not null) throw new InvalidDataException("Living rules exist without living economy state.");
            return save;
        }

        var state = JsonSerializer.Deserialize<PostgresLivingState>(payload, Json)
            ?? throw new InvalidDataException("Living economy state is empty.");
        var living = new LivingSnapshot(rules ?? throw new InvalidDataException("Living rules are missing."),
            state.Players, state.Bots, state.LastBatchId, state.LastAssetId, state.Housing, state.City, state.CityOpening,
            state.BotTarget, state.ResidentRatioTenThousandths);
        return save with { World = save.World with { Living = living } };
    }

    private static async Task WriteWorldAsync(WorldDbContext db, TradingSave next, TradingSave? previous)
    {
        db.Sync([ToWorldRow(next.World)], previous is null ? [] : [ToWorldRow(previous.World)], row => row.Id);
        TradingMarketRows.Apply(db, next.World.Markets, previous?.World.Markets ?? []);
        TradingParticipantRows.Apply(db, next, previous);
        LivingRuleRows.Apply(db, next.World.Living?.Rules, previous?.World.Living?.Rules);
        if (previous?.World.Living is { } living && previous.World.Hour == next.World.Hour - 1)
            await BotWorkDays.RecordHourAsync(db, previous.World.Hour, living.Bots);
        await db.SaveChangesAsync();
    }

    private static TradingWorldRow ToWorldRow(TradingSnapshot world) => new(TradingWorldRow.SingletonId,
        world.Hour, world.LastOrderId, world.Orders is not null,
        world.Living is not { } living ? null : JsonSerializer.Serialize(new PostgresLivingState(
            living.Players, living.Bots, living.LastBatchId, living.LastAssetId, living.Housing, living.City, living.CityOpening,
            living.BotTarget, living.ResidentRatioTenThousandths), Json));

    private sealed record PostgresLivingState(LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] Bots,
        long LastBatchId, long LastAssetId, HousingSnapshot? Housing, CityConsumptionSnapshot? City = null,
        CityWarehouseOpening? CityOpening = null, int BotTarget = 160, int ResidentRatioTenThousandths = 10_000);
}
