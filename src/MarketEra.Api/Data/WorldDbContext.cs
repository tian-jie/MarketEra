using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

public sealed class WorldDbContext : DbContext
{
    public WorldDbContext(DbContextOptions<WorldDbContext> options) : base(options) { }

    public DbSet<WorldSnapshotRow> WorldSnapshots => Set<WorldSnapshotRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorldSnapshotRow>(e =>
        {
            e.ToTable("world_snapshots");
            e.HasKey(x => x.Id);
            e.Property(x => x.PayloadJson).IsRequired();
        });
    }
}

public sealed class WorldSnapshotRow
{
    public int Id { get; set; }
    public required string PayloadJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}