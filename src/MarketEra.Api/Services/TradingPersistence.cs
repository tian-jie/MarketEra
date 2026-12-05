using System.Text.Json;
using MarketEra.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public sealed class TradingPersistence(IServiceScopeFactory scopes, IConfiguration config, IHostEnvironment environment)
{
    // Row 1 belongs to the retired shop simulation. Do not overwrite or import it.
    private const int TradingRow = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly bool _useDatabase = !string.IsNullOrWhiteSpace(config.GetConnectionString("Postgres"));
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
        var row = await db.WorldSnapshots.FindAsync(TradingRow);
        return row is null ? null : JsonSerializer.Deserialize<TradingSave>(row.PayloadJson, Json)
            ?? throw new InvalidDataException("Trading snapshot is empty.");
    }

    public async Task SaveAsync(TradingSave save)
    {
        if (_useDatabase)
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
            var row = await db.WorldSnapshots.FindAsync(TradingRow);
            if (row is null)
            {
                row = new WorldSnapshotRow { Id = TradingRow, PayloadJson = "" };
                db.WorldSnapshots.Add(row);
            }
            row.PayloadJson = JsonSerializer.Serialize(save, Json);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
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
}
