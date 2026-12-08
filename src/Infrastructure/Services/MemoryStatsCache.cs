using Microsoft.Extensions.Caching.Memory;
using RequestManager.Application.Requests;

namespace RequestManager.Infrastructure.Services;

public sealed class MemoryStatsCache(IMemoryCache memoryCache) : IStatsCache
{
    private const string CacheKey = "request-stats";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    public bool TryGet(out RequestStatsResponse? stats) =>
        memoryCache.TryGetValue(CacheKey, out stats);

    public void Set(RequestStatsResponse stats) =>
        memoryCache.Set(CacheKey, stats, CacheDuration);

    public void Invalidate() => memoryCache.Remove(CacheKey);
}
