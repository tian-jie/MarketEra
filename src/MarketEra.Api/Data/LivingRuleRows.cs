using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

internal static class LivingRuleRows
{
    private const int WorldId = TradingWorldRow.SingletonId;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<LivingSettingsRow>(e =>
        {
            e.ToTable("living_settings");
            e.HasKey(x => x.WorldId);
            e.Property(x => x.WorldId).ValueGeneratedNever();
            e.HasOne<TradingWorldRow>().WithOne().HasForeignKey<LivingSettingsRow>(x => x.WorldId);
        });
        model.Entity<LivingCatalogRow>(e =>
        {
            e.ToTable("living_catalog");
            e.HasKey(x => new { x.WorldId, x.Item });
            e.HasOne<LivingSettingsRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingRecipeRow>(e =>
        {
            e.ToTable("living_recipes");
            e.HasKey(x => new { x.WorldId, x.Item });
            e.HasOne<LivingCatalogRow>().WithOne().HasForeignKey<LivingRecipeRow>(x => new { x.WorldId, x.Item });
            e.HasOne<LivingCatalogRow>().WithMany().HasForeignKey(x => new { x.WorldId, x.Tool }).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<LivingCatalogRow>().WithMany().HasForeignKey(x => new { x.WorldId, x.SkillItem }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<LivingRecipeInputRow>(e =>
        {
            e.ToTable("living_recipe_inputs");
            e.HasKey(x => new { x.WorldId, x.Recipe, x.Item });
            e.HasOne<LivingRecipeRow>().WithMany().HasForeignKey(x => new { x.WorldId, x.Recipe });
            e.HasOne<LivingCatalogRow>().WithMany().HasForeignKey(x => new { x.WorldId, x.Item }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<LivingHousingSettingsRow>(e =>
        {
            e.ToTable("living_housing_settings");
            e.HasKey(x => x.WorldId);
            e.Property(x => x.WorldId).ValueGeneratedNever();
            e.HasOne<LivingSettingsRow>().WithOne().HasForeignKey<LivingHousingSettingsRow>(x => x.WorldId);
        });
        model.Entity<LivingHousingPlanRow>(e =>
        {
            e.ToTable("living_housing_plans");
            e.HasKey(x => new { x.WorldId, x.Kind });
            e.HasOne<LivingHousingSettingsRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingCitySettingsRow>(e =>
        {
            e.ToTable("living_city_settings");
            e.HasKey(x => x.WorldId);
            e.Property(x => x.WorldId).ValueGeneratedNever();
            e.HasOne<LivingSettingsRow>().WithOne().HasForeignKey<LivingCitySettingsRow>(x => x.WorldId);
        });
        model.Entity<LivingCityConsumptionRow>(e =>
        {
            e.ToTable("living_city_consumption");
            e.HasKey(x => new { x.WorldId, x.Item });
            e.HasOne<LivingCatalogRow>().WithMany().HasForeignKey(x => new { x.WorldId, x.Item })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    internal static void Apply(WorldDbContext db, LivingRules? next, LivingRules? previous)
    {
        db.Sync(Settings(next), Settings(previous), row => row.WorldId);
        db.Sync(Catalog(next), Catalog(previous), row => (row.WorldId, row.Item));
        db.Sync(Recipes(next), Recipes(previous), row => (row.WorldId, row.Item));
        db.Sync(Inputs(next), Inputs(previous), row => (row.WorldId, row.Recipe, row.Item));
        db.Sync(HousingSettings(next?.Housing), HousingSettings(previous?.Housing), row => row.WorldId);
        db.Sync(Plans(next?.Housing), Plans(previous?.Housing), row => (row.WorldId, row.Kind));
        db.Sync(CitySettings(next?.City), CitySettings(previous?.City), row => row.WorldId);
        db.Sync(CityConsumption(next?.City), CityConsumption(previous?.City), row => (row.WorldId, row.Item));
    }

    internal static async Task<LivingRules?> ReadAsync(WorldDbContext db, int worldId)
    {
        var settings = await db.Set<LivingSettingsRow>().AsNoTracking().SingleOrDefaultAsync(x => x.WorldId == worldId);
        if (settings is null) return null;

        var catalog = await db.Set<LivingCatalogRow>().AsNoTracking().Where(x => x.WorldId == worldId)
            .OrderBy(x => x.Position).ToArrayAsync();
        var recipes = await db.Set<LivingRecipeRow>().AsNoTracking().Where(x => x.WorldId == worldId)
            .OrderBy(x => x.Position).ToArrayAsync();
        var inputs = await db.Set<LivingRecipeInputRow>().AsNoTracking().Where(x => x.WorldId == worldId)
            .OrderBy(x => x.Position).ToArrayAsync();
        var byRecipe = inputs.ToLookup(x => x.Recipe, StringComparer.Ordinal);
        return new(catalog.Select(x => new LivingItem(x.Item, x.Name, x.Kind, x.InitialPrice, x.DurabilityHours, x.Tier)).ToArray(),
            recipes.Select(x => new LivingRecipe(x.Item, x.Quantity, x.Hours, x.Fee,
                byRecipe[x.Item].Select(input => new LivingIngredient(input.Item, input.Quantity)).ToArray(),
                x.Tool, x.MinimumSkill, x.SkillItem)).ToArray(),
            settings.StatusPromotionDays, settings.StatusGraceDays,
            await ReadHousingAsync(db, worldId),
            await ReadCityAsync(db, worldId));
    }

    private static async Task<CityDemandConfig?> ReadCityAsync(WorldDbContext db, int worldId)
    {
        var settings = await db.Set<LivingCitySettingsRow>().AsNoTracking().SingleOrDefaultAsync(x => x.WorldId == worldId);
        if (settings is null) return null;
        var consumption = await db.Set<LivingCityConsumptionRow>().AsNoTracking().Where(x => x.WorldId == worldId)
            .OrderBy(x => x.Position).ToArrayAsync();
        return new(settings.TaxFenPerResidentDay, settings.ResidentsPerPlayer, settings.ActivePlayerWindowDays,
            settings.ProcurementPremiumBps,
            consumption.Select(x => new CityConsumptionRule(x.Item, Enum.Parse<CityDemandMode>(x.Mode), x.AmountPerResident,
                x.IntervalDays, x.MinStockDays, x.MaxStockDays)).ToArray());
    }

    private static async Task<HousingConfig?> ReadHousingAsync(WorldDbContext db, int worldId)
    {
        var settings = await db.Set<LivingHousingSettingsRow>().AsNoTracking().SingleOrDefaultAsync(x => x.WorldId == worldId);
        if (settings is null) return null;

        var plans = await db.Set<LivingHousingPlanRow>().AsNoTracking().Where(x => x.WorldId == worldId)
            .ToDictionaryAsync(x => x.Kind);
        if (plans.Count != 2 || !plans.TryGetValue(HousingKind.Plain, out var plain) ||
            !plans.TryGetValue(HousingKind.Luxury, out var luxury))
            throw new InvalidDataException("Expected plain and luxury living housing plans.");
        return new(plain.ToPlan(), luxury.ToPlan(), settings.DaysPerMonth)
        {
            RepairCurve = new(settings.ThresholdBps, settings.MaterialMultiplierBps,
                settings.UpperDurationMultiplierBps, settings.ZeroDurabilityDurationBps),
        };
    }

    private static LivingSettingsRow[] Settings(LivingRules? rules) => rules is null ? [] :
        [new(WorldId, rules.StatusPromotionDays, rules.StatusGraceDays)];

    private static IEnumerable<LivingCatalogRow> Catalog(LivingRules? rules) => rules?.Catalog.Select((x, position) =>
        new LivingCatalogRow(WorldId, x.Id, position, x.Name, x.Kind, x.InitialPrice, x.DurabilityHours, x.Tier)) ?? [];

    private static IEnumerable<LivingRecipeRow> Recipes(LivingRules? rules) => rules?.Recipes.Select((x, position) =>
        new LivingRecipeRow(WorldId, x.Item, position, x.Quantity, x.Hours, x.Fee, x.Tool, x.MinimumSkill, x.SkillItem)) ?? [];

    private static IEnumerable<LivingRecipeInputRow> Inputs(LivingRules? rules) => rules?.Recipes.SelectMany(recipe =>
        recipe.Inputs.Select((x, position) => new LivingRecipeInputRow(WorldId, recipe.Item, x.Item, position, x.Quantity))) ?? [];

    private static LivingHousingSettingsRow[] HousingSettings(HousingConfig? housing) => housing is null ? [] :
        [new(WorldId, housing.DaysPerMonth, housing.RepairCurve.ThresholdBps, housing.RepairCurve.MaterialMultiplierBps,
            housing.RepairCurve.UpperDurationMultiplierBps, housing.RepairCurve.ZeroDurabilityDurationBps)];

    private static LivingHousingPlanRow[] Plans(HousingConfig? housing) => housing is null ? [] :
        [LivingHousingPlanRow.FromPlan(WorldId, HousingKind.Plain, housing.Plain),
            LivingHousingPlanRow.FromPlan(WorldId, HousingKind.Luxury, housing.Luxury)];

    private static LivingCitySettingsRow[] CitySettings(CityDemandConfig? city) => city is null ? [] :
        [new(WorldId, city.TaxFenPerResidentDay, city.ResidentsPerPlayer, city.ActivePlayerWindowDays,
            city.ProcurementPremiumBps)];

    private static IEnumerable<LivingCityConsumptionRow> CityConsumption(CityDemandConfig? city) =>
        city?.Consumption?.Select((rule, position) => new LivingCityConsumptionRow(WorldId, rule.Item, position,
            rule.Mode.ToString(), rule.AmountPerResident, rule.IntervalDays, rule.MinStockDays, rule.MaxStockDays)) ?? [];
}

internal sealed record LivingSettingsRow(int WorldId, int StatusPromotionDays, int StatusGraceDays);
internal sealed record LivingCatalogRow(int WorldId, string Item, int Position, string Name, LivingItemKind Kind,
    long InitialPrice, int DurabilityHours, int Tier);
internal sealed record LivingRecipeRow(int WorldId, string Item, int Position, int Quantity, int Hours, long Fee,
    string? Tool, int MinimumSkill, string? SkillItem);
internal sealed record LivingRecipeInputRow(int WorldId, string Recipe, string Item, int Position, int Quantity);
internal sealed record LivingHousingSettingsRow(int WorldId, int DaysPerMonth, int ThresholdBps,
    int MaterialMultiplierBps, int UpperDurationMultiplierBps, int ZeroDurabilityDurationBps);
internal sealed record LivingCitySettingsRow(int WorldId, long TaxFenPerResidentDay, int ResidentsPerPlayer,
    int ActivePlayerWindowDays, int ProcurementPremiumBps);
internal sealed record LivingCityConsumptionRow(int WorldId, string Item, int Position, string Mode,
    decimal AmountPerResident, int IntervalDays, int MinStockDays, int MaxStockDays);
internal sealed record LivingHousingPlanRow(int WorldId, HousingKind Kind, int Wood, int Iron, int Cloth,
    int ConstructionDays, int DesignLifetimeDays, long BaselineCostFen)
{
    internal static LivingHousingPlanRow FromPlan(int worldId, HousingKind kind, HousingPlan plan) => new(worldId, kind,
        plan.Recipe.Materials.Wood, plan.Recipe.Materials.Iron, plan.Recipe.Materials.Cloth,
        plan.Recipe.ConstructionDays, plan.Recipe.DesignLifetimeDays, plan.BaselineCostFen);

    internal HousingPlan ToPlan() => new(new(new(Wood, Iron, Cloth), ConstructionDays, DesignLifetimeDays), BaselineCostFen);
}
