using System.Data;
using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public sealed class TradingPersistence(IServiceScopeFactory scopes, IConfiguration config, IHostEnvironment environment)
{
    // Row 1 belongs to the retired shop simulation. Do not overwrite or import it.
    private const int LegacyTradingRow = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly bool _useDatabase = !config.GetValue<bool>("Trading:UseFileSnapshots");
    private readonly string _path = Path.GetFullPath(config["Trading:SnapshotPath"] ?? "App_Data/trading-world.json", environment.ContentRootPath);

    public async Task<TradingSave?> LoadAsync()
    {
        if (!_useDatabase)
        {
            if (!File.Exists(_path)) return null;
            await using var file = File.OpenRead(_path);
            return await JsonSerializer.DeserializeAsync<TradingSave>(file, Json)
                ?? throw new InvalidDataException("Trading snapshot is empty.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        await db.Database.MigrateAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var world = await db.Set<TradingWorldRow>().AsNoTracking().SingleOrDefaultAsync();
        var save = world is null ? await ImportLegacyAsync(db) : await TradingParticipantRows.ReadAsync(db, world);
        await transaction.CommitAsync();
        return save;
    }

    public async Task SaveAsync(TradingSave save, TradingSave? previous)
    {
        if (_useDatabase)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
            await WriteWorldAsync(db, save, previous);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        try
        {
            await using (var file = File.Create(temporary))
                await JsonSerializer.SerializeAsync(file, save, Json);
            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async Task<TradingSave?> ImportLegacyAsync(WorldDbContext db)
    {
        var exists = await db.Database.SqlQueryRaw<bool>("""
            SELECT to_regclass('world_snapshots') IS NOT NULL AS "Value"
            """).SingleAsync();
        if (!exists) return null;

        var json = await db.Database.SqlQuery<string>($"""
            SELECT "PayloadJson" AS "Value" FROM world_snapshots WHERE "Id" = {LegacyTradingRow}
            """).SingleOrDefaultAsync();
        if (json is null) return null;

        var save = JsonSerializer.Deserialize<TradingSave>(json, Json)
            ?? throw new InvalidDataException("Legacy trading snapshot is empty.");
        // Do not mark an unreadable legacy world as imported. Verify the same invariants as host restore.
        _ = new TradingWorld(save.World, replenishBots: true);
        _ = save.Accounts.ToDictionary(account => account.Username, StringComparer.OrdinalIgnoreCase);
        await WriteWorldAsync(db, save, previous: null);
        return save;
    }

    private static Task WriteWorldAsync(WorldDbContext db, TradingSave next, TradingSave? previous)
    {
        db.Sync([ToWorldRow(next.World)], previous is null ? [] : [ToWorldRow(previous.World)], row => row.Id);
        TradingMarketRows.Apply(db, next.World.Markets, previous?.World.Markets ?? []);
        TradingParticipantRows.Apply(db, next, previous);
        return db.SaveChangesAsync();
    }

    private static TradingWorldRow ToWorldRow(TradingSnapshot world) => new(TradingWorldRow.SingletonId,
        world.Hour, world.LastOrderId, world.BotStartingInventoryApplied, world.Orders is not null);
}
