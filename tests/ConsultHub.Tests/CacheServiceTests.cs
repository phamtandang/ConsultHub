using ConsultHub.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ConsultHub.Tests;

public class CacheServiceTests
{
    private static (CacheService Service, IMemoryCache Mem, IDistributedCache Dist) CreateCacheService()
    {
        var mem = new MemoryCache(new MemoryCacheOptions());
        var dist = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        return (new CacheService(mem, dist), mem, dist);
    }

    [Fact]
    public async Task GetOrCreateWithMetricsAsync_RecordsMissThenL1Hit_AndClearsOnInvalidate()
    {
        var (service, _, _) = CreateCacheService();
        int dbCalls = 0;

        var first = await service.GetOrCreateWithMetricsAsync(
            CacheKeys.DashboardStats,
            async () =>
            {
                dbCalls++;
                await Task.Delay(10);
                return new DashboardStatsData { TotalExperts = 5 };
            });

        Assert.False(first.IsCacheHit);
        Assert.Equal("Database (MISS)", first.CacheLayer);
        Assert.Equal(1, dbCalls);
        Assert.Equal(5, first.Data.TotalExperts);

        var second = await service.GetOrCreateWithMetricsAsync(
            CacheKeys.DashboardStats,
            () =>
            {
                dbCalls++;
                return Task.FromResult(new DashboardStatsData { TotalExperts = 99 });
            });

        Assert.True(second.IsCacheHit);
        Assert.Equal("IMemoryCache (L1)", second.CacheLayer);
        Assert.Equal(1, dbCalls);
        Assert.Equal(5, second.Data.TotalExperts);

        await service.InvalidateDomainCachesAsync();

        var third = await service.GetOrCreateWithMetricsAsync(
            CacheKeys.DashboardStats,
            () =>
            {
                dbCalls++;
                return Task.FromResult(new DashboardStatsData { TotalExperts = 6 });
            });

        Assert.False(third.IsCacheHit);
        Assert.Equal(2, dbCalls);
        Assert.Equal(6, third.Data.TotalExperts);
    }

    [Fact]
    public async Task GetOrCreateWithMetricsAsync_FallsBackToDistributedCache_WhenMemoryEvicted()
    {
        var (service, mem, _) = CreateCacheService();

        await service.GetOrCreateWithMetricsAsync(
            "test:key",
            () => Task.FromResult(new PublicStatsDto { TotalCategories = 5 }));

        // Evict only L1 memory cache
        mem.Remove("test:key");

        var fromL2 = await service.GetOrCreateWithMetricsAsync(
            "test:key",
            () => Task.FromResult(new PublicStatsDto { TotalCategories = 99 }));

        Assert.True(fromL2.IsCacheHit);
        Assert.Equal("IDistributedCache (L2)", fromL2.CacheLayer);
        Assert.Equal(5, fromL2.Data.TotalCategories);
    }
}
