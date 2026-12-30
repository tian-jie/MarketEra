using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MarketEra.Api.Data;

public sealed class WorldDbContext(DbContextOptions<WorldDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<Int128>().HaveConversion<Int128Converter>().HaveColumnType("numeric(39,0)");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TradingWorldRow>(e =>
        {
            e.ToTable("trading_worlds", table => table.HasCheckConstraint("ck_trading_world_singleton", "\"Id\" = 1"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.LivingState).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        });
        TradingMarketRows.Configure(modelBuilder);
        TradingParticipantRows.Configure(modelBuilder);
        LivingRuleRows.Configure(modelBuilder);
        LivingRuntimeRows.Configure(modelBuilder);
        CityWarehouseDays.Configure(modelBuilder);
        CityStockAdjustments.Configure(modelBuilder);
    }

    // The host supplies exactly the last committed state. Attach only changed rows, not the entire world.
    internal void Sync<TRow, TKey>(IEnumerable<TRow> next, IEnumerable<TRow> previous, Func<TRow, TKey> key)
        where TRow : class where TKey : notnull
    {
        var oldRows = previous.ToDictionary(key);
        var set = Set<TRow>();
        foreach (var row in next)
        {
            if (!oldRows.Remove(key(row), out var old))
                set.Add(row);
            else if (!EqualityComparer<TRow>.Default.Equals(row, old))
                set.Update(row);
        }
        set.RemoveRange(oldRows.Values);
    }

    private sealed class Int128Converter() : ValueConverter<Int128, BigInteger>(
        value => BigInteger.CreateChecked(value), value => Int128.CreateChecked(value));
}

public sealed record TradingWorldRow(int Id, long Hour, long LastOrderId, bool HasOrders, string? LivingState = null)
{
    public const int SingletonId = 1;
}
