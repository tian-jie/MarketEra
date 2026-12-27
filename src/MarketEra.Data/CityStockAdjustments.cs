using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

public static class CityStockAdjustments
{
    internal const int PageSize = 30;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CityStockAdjustmentRow>(entity =>
        {
            entity.ToTable("trading_city_stock_adjustments");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).UseIdentityByDefaultColumn();
        });
    }

    internal static Task<CityStockAdjustmentRow[]> ReadPageAsync(WorldDbContext db, int page) =>
        db.Set<CityStockAdjustmentRow>().AsNoTracking().OrderByDescending(row => row.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToArrayAsync();
}

public sealed class CityStockAdjustmentRow
{
    public long Id { get; set; }
    public string Operator { get; set; } = "";
    public Guid CityId { get; set; }
    public string Item { get; set; } = "";
    public int BeforeQuantity { get; set; }
    public int AfterQuantity { get; set; }
    public DateTimeOffset At { get; set; }
}
