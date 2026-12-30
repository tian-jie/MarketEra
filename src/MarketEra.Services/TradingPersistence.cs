using System.Data;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public sealed class TradingPersistence(IServiceScopeFactory scopes)
{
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

    internal Task<BotWorkDay[]> ReadBotWorkHistoryAsync(int page) => Task.FromResult(Array.Empty<BotWorkDay>());

    internal async Task<CityStockAdjustmentRow[]> ReadCityStockAdjustmentsAsync(int page)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        return await CityStockAdjustments.ReadPageAsync(db, page);
    }

    private static async Task<TradingSave> ReadWorldAsync(WorldDbContext db, TradingWorldRow world)
    {
        var save = await TradingParticipantRows.ReadAsync(db, world);
        var rules = await LivingRuleRows.ReadAsync(db, world.Id);
        var runtime = await LivingRuntimeRows.ReadAsync(db, world.Id);
        if (runtime is null)
        {
            if (rules is not null)
                throw new InvalidDataException(
                    "Living rules exist without living economy state. Reset the database with --reset-living-world.");
            return save;
        }

        var bots = BuildBotLivingSnapshots(save.World.Bots.Length, save.BotDormant);
        var living = new LivingSnapshot(rules ?? throw new InvalidDataException("Living rules are missing."),
            runtime.Value.Players, bots, runtime.Value.LastBatchId, runtime.Value.LastAssetId, runtime.Value.Housing,
            runtime.Value.City, runtime.Value.CityOpening, runtime.Value.BotTarget, runtime.Value.ResidentRatioTenThousandths);
        return save with { World = save.World with { Living = living } };
    }

    private static LivingAccountSnapshot[] BuildBotLivingSnapshots(int count, bool[]? dormant)
    {
        var snapshots = new LivingAccountSnapshot[count];
        for (var i = 0; i < count; i++)
            snapshots[i] = new([], null, [], null, null, null, 0, null, 0, null, false, null, 0, null,
                dormant is { } flags && i < flags.Length && flags[i]);
        return snapshots;
    }

    private static async Task WriteWorldAsync(WorldDbContext db, TradingSave next, TradingSave? previous)
    {
        db.Sync([ToWorldRow(next.World)], previous is null ? [] : [ToWorldRow(previous.World)], row => row.Id);
        if (next.World.Living is not null)
            next = next with
            {
                World = next.World with
                {
                    Living = next.World.Living with
                    {
                        Players = HumanLivingPlayersOnly(next.World.Living)
                    }
                }
            };
        await LivingRuntimeRows.ApplyAsync(db, next.World.Living, previous?.World.Living);
        TradingMarketRows.Apply(db, next.World.Markets, previous?.World.Markets ?? [], next.World.Hour,
            previous?.World.Hour ?? next.World.Hour);
        TradingParticipantRows.Apply(db, next, previous);
        LivingRuleRows.Apply(db, next.World.Living?.Rules, previous?.World.Living?.Rules);
        await db.SaveChangesAsync();
    }

    private static LivingPlayerSnapshot[] HumanLivingPlayersOnly(LivingSnapshot living) => living.Players;

    private static TradingWorldRow ToWorldRow(TradingSnapshot world) =>
        new(TradingWorldRow.SingletonId, world.Hour, world.LastOrderId, world.Orders is not null);
}