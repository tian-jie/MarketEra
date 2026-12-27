using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;

namespace MarketEra.Admin.Api;

internal interface IAdminGameClient
{
    Task<LivingRules> GetRulesAsync(CancellationToken cancellationToken = default);
    Task<TradingCityOverview?> GetCityAsync(CancellationToken cancellationToken = default);
    Task<AdminHistory<CityWarehouseDay>> GetCityHistoryAsync(int page, CancellationToken cancellationToken = default);
    Task<BotWorkNow> GetBotsAsync(CancellationToken cancellationToken = default);
    Task<AdminHistory<BotWorkDay>> GetBotHistoryAsync(int page, CancellationToken cancellationToken = default);
    Task<LivingRules> ApplyRuleAsync(AdminRuleCommand command, CancellationToken cancellationToken = default);
    Task<TradingCityOverview> ApplyPopulationAsync(PopulationMixCommand command, CancellationToken cancellationToken = default);
    Task<TradingCityOverview> ApplyCityStockAsync(CityStockCommand command, string? operatorName, CancellationToken cancellationToken = default);
    Task<CityStockAdjustment[]> GetCityStockAdjustmentsAsync(int page, CancellationToken cancellationToken = default);
}

internal sealed record AdminHistory<T>(LivingRules Rules, T[] Days);

internal sealed class AdminGatewayException(string message) : Exception(message);

internal sealed class HttpAdminGameClient(HttpClient http) : IAdminGameClient
{
    public Task<LivingRules> GetRulesAsync(CancellationToken cancellationToken = default) =>
        ReadAsync<LivingRules>("/internal/admin/v1/rules", cancellationToken);
    public Task<TradingCityOverview?> GetCityAsync(CancellationToken cancellationToken = default) =>
        ReadAsync<TradingCityOverview?>("/internal/admin/v1/city", cancellationToken);
    public Task<AdminHistory<CityWarehouseDay>> GetCityHistoryAsync(int page, CancellationToken cancellationToken = default) =>
        ReadAsync<AdminHistory<CityWarehouseDay>>($"/internal/admin/v1/city/history?page={page}", cancellationToken);
    public Task<BotWorkNow> GetBotsAsync(CancellationToken cancellationToken = default) =>
        ReadAsync<BotWorkNow>("/internal/admin/v1/bots", cancellationToken);
    public Task<AdminHistory<BotWorkDay>> GetBotHistoryAsync(int page, CancellationToken cancellationToken = default) =>
        ReadAsync<AdminHistory<BotWorkDay>>($"/internal/admin/v1/bots/history?page={page}", cancellationToken);

    public async Task<LivingRules> ApplyRuleAsync(AdminRuleCommand command, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync("/internal/admin/v1/rules/command", command, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken: cancellationToken);
            throw new AdminGatewayException(error?.GetValueOrDefault("message") ?? "The game API rejected the change.");
        }
        return (await response.Content.ReadFromJsonAsync<LivingRules>(cancellationToken: cancellationToken))!;
    }

    public async Task<TradingCityOverview> ApplyPopulationAsync(PopulationMixCommand command, CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync("/internal/admin/v1/population", command, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken: cancellationToken);
            throw new AdminGatewayException(error?.GetValueOrDefault("message") ?? "The game API rejected the change.");
        }
        return (await response.Content.ReadFromJsonAsync<TradingCityOverview>(cancellationToken: cancellationToken))!;
    }

    public async Task<TradingCityOverview> ApplyCityStockAsync(CityStockCommand command, string? operatorName,
        CancellationToken cancellationToken = default)
    {
        using var response = await http.PostAsJsonAsync("/internal/admin/v1/city/stock",
            new CityStockForward(command.CityId, command.Items, operatorName), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken: cancellationToken);
            throw new AdminGatewayException(error?.GetValueOrDefault("message") ?? "The game API rejected the change.");
        }
        return (await response.Content.ReadFromJsonAsync<TradingCityOverview>(cancellationToken: cancellationToken))!;
    }

    public async Task<CityStockAdjustment[]> GetCityStockAdjustmentsAsync(int page, CancellationToken cancellationToken = default)
    {
        var body = await ReadAsync<CityStockAdjustmentPage>(
            $"/internal/admin/v1/city/stock-adjustments?page={page}", cancellationToken);
        return body.Adjustments;
    }

    private sealed record CityStockForward(string? CityId, CityStockItem[]? Items, string? Operator);
    private sealed record CityStockAdjustmentPage(CityStockAdjustment[] Adjustments);

    private async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(path, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new AdminGatewayException("The game API is unavailable.");
        return (await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken))!;
    }
}
