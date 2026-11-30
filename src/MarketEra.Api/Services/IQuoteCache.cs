namespace MarketEra.Api.Services;

public interface IQuoteCache
{
    bool TryGet(string region, out string? cachedJson);
    void Set(string region, string json);
    void InvalidateAll();
}