using System.Text.Json;
using System.Text.Json.Serialization;
using MarketEra.Api.Data;
using MarketEra.Api.Persistence;
using MarketEra.Economy.Simulation;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Services;

public sealed class WorldPersistence
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly bool _useDatabase;

    public WorldPersistence(IServiceScopeFactory scopeFactory, IConfiguration config)
    {
        _scopeFactory = scopeFactory;
        _useDatabase = !string.IsNullOrWhiteSpace(config.GetConnectionString("Postgres"));
    }

    public async Task LoadIntoAsync(WorldHost world, CancellationToken cancellationToken = default)
    {
        var json = await LoadSnapshotAsync(cancellationToken);
        var snapshot = Deserialize(json);
        if (snapshot == null)
            return;
        world.RestoreFromSnapshot(snapshot);
    }

    public async Task SaveAsync(WorldHost world, CancellationToken cancellationToken = default)
    {
        var snapshot = world.BuildSnapshot();
        var json = JsonSerializer.Serialize(snapshot, JsonOptions);

        if (!_useDatabase)
        {
            InMemorySnapshotStore.Current = json;
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        var row = await db.WorldSnapshots.OrderByDescending(x => x.Id).FirstOrDefaultAsync(cancellationToken);
        if (row == null)
        {
            db.WorldSnapshots.Add(new WorldSnapshotRow { Id = 1, PayloadJson = json, UpdatedAt = DateTimeOffset.UtcNow });
        }
        else
        {
            row.PayloadJson = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<string?> LoadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        if (!_useDatabase)
            return InMemorySnapshotStore.Current;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorldDbContext>();
        var row = await db.WorldSnapshots.OrderByDescending(x => x.Id).FirstOrDefaultAsync(cancellationToken);
        return row?.PayloadJson;
    }

    public static ApiWorldSnapshot? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        return JsonSerializer.Deserialize<ApiWorldSnapshot>(json, JsonOptions);
    }

    public static string Serialize(ApiWorldSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, JsonOptions);

    public EconomySimulation CreateSimulationFromSnapshot(ApiWorldSnapshot snapshot) =>
        EconomySimulation.ImportState(snapshot.Engine);
}

internal static class InMemorySnapshotStore
{
    public static string? Current { get; set; }

    public static void Reset() => Current = null;
}

public static class WorldPersistenceTestHooks
{
    public static void ResetInMemorySnapshot() => InMemorySnapshotStore.Reset();
}