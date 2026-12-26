using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

public static class CityWarehouseDays
{
    public const int PageSize = 30;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CityWarehouseDay>(entity =>
        {
            entity.ToTable("trading_city_warehouse_days");
            entity.HasKey(row => row.Day);
            entity.Property(row => row.Day).ValueGeneratedNever();
        });
    }

    internal static Task<CityWarehouseDay[]> ReadPageAsync(WorldDbContext db, int page) =>
        db.Set<CityWarehouseDay>().AsNoTracking().OrderByDescending(row => row.Day)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync();
}

public sealed record CityWarehouseDay(long Day, int Population, int Rations, int Clothes,
    long? RationsReceived = null, long? RationsIssued = null, long? ClothesReceived = null, long? ClothesIssued = null,
    int? FineRation = null, long? FineRationReceived = null, long? FineRationIssued = null,
    int? FineClothes = null, long? FineClothesReceived = null, long? FineClothesIssued = null,
    int? Jewelry = null, long? JewelryReceived = null, long? JewelryIssued = null,
    int? Decoration = null, long? DecorationReceived = null, long? DecorationIssued = null,
    int? FineFurnishing = null, long? FineFurnishingReceived = null, long? FineFurnishingIssued = null);
