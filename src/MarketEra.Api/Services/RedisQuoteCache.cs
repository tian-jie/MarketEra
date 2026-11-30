namespace MarketEra.Api.Services;

public sealed class RedisQuoteCache : IQuoteCache
{
    private readonly StackExchange.Redis.IDatabase _db;
    private readonly MemoryQuoteCache _fallback = new();
    private readonly string _prefix;

    public RedisQuoteCache(StackExchange.Redis.IConnectionMultiplexer mux, string prefix = "market:")
    {
        _db = mux.GetDatabase();
        _prefix = prefix;
    }

    public bool TryGet(string region, out string? cachedJson)
    {
        try
        {
            var value = _db.StringGet(_prefix + region);
            if (value.HasValue)
            {
                cachedJson = value.ToString();
                return true;
            }
        }
        catch
        {
            return _fallback.TryGet(region, out cachedJson);
        }

        cachedJson = null;
        return false;
    }

    public void Set(string region, string json)
    {
        try
        {
            _db.StringSet(_prefix + region, json, TimeSpan.FromMinutes(5));
        }
        catch
        {
            _fallback.Set(region, json);
        }
    }

    public void InvalidateAll()
    {
        _fallback.InvalidateAll();
    }
}