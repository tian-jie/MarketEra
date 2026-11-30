using System.Collections.Concurrent;

namespace MarketEra.Api.Services;

public sealed class MemoryQuoteCache : IQuoteCache
{
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

    public bool TryGet(string region, out string? cachedJson) => _cache.TryGetValue(region, out cachedJson);

    public void Set(string region, string json) => _cache[region] = json;

    public void InvalidateAll() => _cache.Clear();
}