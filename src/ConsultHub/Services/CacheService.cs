using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace ConsultHub.Services;

public static class CacheKeys
{
    public const string ActiveCategories = "consulthub:categories:active";
    public const string TopExperts = "consulthub:experts:top";
    public const string PublicStats = "consulthub:stats:public";
    public const string DashboardStats = "consulthub:admin:dashboard";
}

public record CacheFetchResult<T>(T Data, bool IsCacheHit, double ElapsedMs, string CacheLayer);

public interface ICacheService
{
    Task<T> GetOrCreateMemoryAsync<T>(string key, Func<Task<T>> factory, TimeSpan? absoluteExpiration = null, TimeSpan? slidingExpiration = null);
    Task<CacheFetchResult<T>> GetOrCreateWithMetricsAsync<T>(string key, Func<Task<T>> factory, TimeSpan? absoluteExpiration = null, TimeSpan? slidingExpiration = null);
    Task RemoveAsync(string key);
    Task InvalidateDomainCachesAsync();
}

public class CacheService : ICacheService
{
    private readonly IMemoryCache _memoryCache;
    private readonly IDistributedCache _distributedCache;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public CacheService(IMemoryCache memoryCache, IDistributedCache distributedCache)
    {
        _memoryCache = memoryCache;
        _distributedCache = distributedCache;
    }

    public async Task<T> GetOrCreateMemoryAsync<T>(
        string key,
        Func<Task<T>> factory,
        TimeSpan? absoluteExpiration = null,
        TimeSpan? slidingExpiration = null)
    {
        if (_memoryCache.TryGetValue(key, out T? cached) && cached is not null)
        {
            return cached;
        }

        var value = await factory();
        var options = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = absoluteExpiration ?? TimeSpan.FromMinutes(10),
            SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(3)
        };
        _memoryCache.Set(key, value, options);
        return value;
    }

    public async Task<CacheFetchResult<T>> GetOrCreateWithMetricsAsync<T>(
        string key,
        Func<Task<T>> factory,
        TimeSpan? absoluteExpiration = null,
        TimeSpan? slidingExpiration = null)
    {
        var sw = Stopwatch.StartNew();

        // Layer 1: Try IMemoryCache
        if (_memoryCache.TryGetValue(key, out T? memValue) && memValue is not null)
        {
            sw.Stop();
            return new CacheFetchResult<T>(memValue, true, Math.Round(sw.Elapsed.TotalMilliseconds, 3), "IMemoryCache (L1)");
        }

        // Layer 2: Try IDistributedCache
        var json = await _distributedCache.GetStringAsync(key);
        if (!string.IsNullOrEmpty(json))
        {
            var distValue = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (distValue is not null)
            {
                _memoryCache.Set(key, distValue, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = absoluteExpiration ?? TimeSpan.FromMinutes(5),
                    SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(2)
                });
                sw.Stop();
                return new CacheFetchResult<T>(distValue, true, Math.Round(sw.Elapsed.TotalMilliseconds, 3), "IDistributedCache (L2)");
            }
        }

        // Cache Miss: compute from DB
        var freshValue = await factory();
        var serialized = JsonSerializer.Serialize(freshValue, JsonOptions);

        await _distributedCache.SetStringAsync(key, serialized, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = absoluteExpiration ?? TimeSpan.FromMinutes(10),
            SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(3)
        });

        _memoryCache.Set(key, freshValue, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = absoluteExpiration ?? TimeSpan.FromMinutes(5),
            SlidingExpiration = slidingExpiration ?? TimeSpan.FromMinutes(2)
        });

        sw.Stop();
        return new CacheFetchResult<T>(freshValue, false, Math.Round(sw.Elapsed.TotalMilliseconds, 3), "Database (MISS)");
    }

    public async Task RemoveAsync(string key)
    {
        _memoryCache.Remove(key);
        await _distributedCache.RemoveAsync(key);
    }

    public async Task InvalidateDomainCachesAsync()
    {
        await RemoveAsync(CacheKeys.ActiveCategories);
        await RemoveAsync(CacheKeys.TopExperts);
        await RemoveAsync(CacheKeys.PublicStats);
        await RemoveAsync(CacheKeys.DashboardStats);
    }
}
