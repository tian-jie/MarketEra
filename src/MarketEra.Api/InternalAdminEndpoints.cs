using MarketEra.Api.Services;
using MarketEra.Economy.Trading;

namespace MarketEra.Api;

internal static class InternalAdminEndpoints
{
    internal static bool IsInternalPath(PathString path) => path.StartsWithSegments("/internal/admin");

    internal static IEndpointRouteBuilder MapInternalAdmin(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/internal/admin/v1");
        group.MapGet("/rules", (TradingHost host) => host.GetLivingRulesAsync());
        group.MapGet("/city", (TradingHost host) => host.GetCityOverviewAsync());
        group.MapGet("/city/history", async (TradingHost host, int page = 1) =>
        {
            var (rules, days) = await host.GetCityHistoryAsync(page);
            return Results.Ok(new { rules, days });
        });
        group.MapGet("/bots", (TradingHost host) => host.GetBotWorkNowAsync());
        group.MapGet("/bots/history", async (TradingHost host, int page = 1) =>
        {
            var (rules, days) = await host.GetBotWorkHistoryAsync(page);
            return Results.Ok(new { rules, days });
        });
        group.MapPost("/population", async (PopulationMixCommand command, TradingHost host) =>
        {
            try { return Results.Ok(await host.ApplyPopulationMixAsync(command)); }
            catch (TradingException error) { return Results.BadRequest(new { error = error.Code, message = error.Message }); }
        });
        group.MapPost("/city/stock", async (CityStockRequest request, TradingHost host) =>
        {
            try
            {
                return Results.Ok(await host.ApplyCityStockAsync(
                    new CityStockCommand(request.CityId, request.Items), request.Operator));
            }
            catch (TradingException error) { return Results.BadRequest(new { error = error.Code, message = error.Message }); }
        });
        group.MapGet("/city/stock-adjustments", async (TradingHost host, int page = 1) =>
        {
            try { return Results.Ok(new { adjustments = await host.GetCityStockAdjustmentsAsync(page) }); }
            catch (TradingException error) { return Results.BadRequest(new { error = error.Code, message = error.Message }); }
        });
        group.MapPost("/rules/command", async (AdminRuleCommand command, TradingHost host) =>
        {
            try { return Results.Ok(await host.ApplyAdminCommandAsync(command)); }
            catch (TradingException error) { return Results.BadRequest(new { error = error.Code, message = error.Message }); }
        });
        return routes;
    }
}

internal sealed record CityStockRequest(string? CityId, CityStockItem[]? Items, string? Operator);
