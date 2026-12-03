using Cube.Env.Caches;

namespace Cube.Tests.Env.Caches;

public sealed class CacheAsyncTests
{
    public static TheoryData<string> Drivers => TestCaches.Drivers;

    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task ADriverStoresReadsAndClearsAsynchronously(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);

        await cacheDriver.SetAsync("users-1", "\"Ada\"", Cache.DefaultTimeToLive);
        await cacheDriver.SetAsync("users-2", "\"Grace\"", Cache.Permanent);
        await cacheDriver.SetAsync("orders-1", "3", Cache.DefaultTimeToLive);
        Assert.Equal("\"Ada\"", await cacheDriver.GetAsync("users-1"));

        await cacheDriver.DeleteAsync("users-1");
        Assert.Null(await cacheDriver.GetAsync("users-1"));
        Assert.Equal(["users-2"], await cacheDriver.ClearAsync("users-"));
        Assert.Equal("3", await cacheDriver.GetAsync("orders-1"));
    }

    // Two hundred requests counting at once must not hold a thread each: this is what timed out with synchronous Redis calls
    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task ConcurrentAsyncIncrementsAreNotLost(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);

        await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => cacheDriver.IncrementAsync("hits", 1, Cache.DefaultTimeToLive)));

        Assert.Equal("200", await cacheDriver.GetAsync("hits"));
        Assert.Equal(198, await cacheDriver.IncrementAsync("hits", -2, Cache.DefaultTimeToLive));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task TheCacheReadsAndWritesValuesAsynchronously(string driver)
    {
        var cache = new Cache(TestCaches.Create(driver), "invoices");
        var computed = 0;

        await cache.SetAsync("42", new Dictionary<string, object?> { ["status"] = "paid" });
        var first = await cache.GetOrSetAsync("43", async () =>
        {
            await Task.Yield();
            return ++computed;
        });
        var second = await cache.GetOrSetAsync("43", () => Task.FromResult(++computed));

        Assert.Equal("paid", (await cache.GetAsync<Dictionary<string, string>>("42"))!["status"]);
        Assert.Equal((1, 1, 1), (first, second, computed));
        Assert.True(await cache.HasAsync("43"));
        Assert.Equal(5, await cache.IncrementAsync("views", 5));

        await cache.DeleteAsync("43");
        Assert.Equal("missing", await cache.GetAsync("43", "missing"));
        Assert.Equal(2, (await cache.ClearAsync()).Count);
    }
}
