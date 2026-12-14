using MarketEra.Economy.Trading;

namespace MarketEra.Api.Services;

// The complete default world written by database initialization: game state and the
// initial configuration (catalog, recipes, housing plans) come from the same source.
internal static class InitialWorld
{
    public static TradingSave Create(IConfiguration configuration) => new(CreateWorld(configuration).Capture(), []);

    public static TradingWorld CreateWorld(IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("Living:Enabled")) return new TradingWorld();
        var world = new TradingWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(32_500, 325_000) });
        for (var i = 0; i < 24; i++) world.AddSystemHouse(HousingKind.Plain);
        for (var i = 0; i < 6; i++) world.AddSystemHouse(HousingKind.Luxury);
        for (var i = 0; i < 8; i++) world.AddSystemHouse(HousingKind.Plain, askingPriceFen: 32_500);
        for (var i = 0; i < 2; i++) world.AddSystemHouse(HousingKind.Luxury, askingPriceFen: 325_000);
        return world;
    }
}
