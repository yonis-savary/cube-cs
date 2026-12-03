using Cube.Env;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;

namespace Cube.Tests.Env.Caches;

public sealed record Quote(string Customer, decimal Total);

public sealed class CacheTests
{
    [Fact]
    public void StoresTypedValuesAsJson()
    {
        var cache = TestCaches.Memory();

        var stored = cache.Set("quote", new Quote("Ada", 12.5m));

        Assert.Equal(stored, cache.Get<Quote>("quote"));
        Assert.Equal(new Dictionary<string, object?> { ["Customer"] = "Ada", ["Total"] = 12.5 }, cache.Get("quote"));
        Assert.Null(cache.Get<Quote>("missing"));
        Assert.Equal(7, cache.Get("missing-count", 7));
        Assert.True(cache.Has("quote"));
    }

    [Fact]
    public void GetOrSetComputesAValueOnce()
    {
        var cache = TestCaches.Memory();
        var computed = 0;

        cache.GetOrSet("report", () => ++computed);
        var report = cache.GetOrSet("report", () => ++computed);

        Assert.Equal((1, 1), (report, computed));
    }

    [Fact]
    public void AChildPrefixesItsKeysAndClearsOnlyThem()
    {
        var cache = TestCaches.Memory();
        var invoices = cache.Child("invoices");
        invoices.Set("42", "paid");
        cache.Set("42", "root");

        Assert.Equal("paid", cache.Get<string>("invoices-42"));
        Assert.Equal(["invoices-42"], invoices.Clear());
        Assert.Equal("root", cache.Get<string>("42"));
        Assert.Null(invoices.Get<string>("42"));
    }

    [Fact]
    public void TheDefaultDriverIsInMemory()
    {
        Assert.Same(MemoryCacheDriver.Instance, new CacheConfiguration().Driver);
    }

    [Fact]
    public void ADiskCacheIsSharedByTwoInstancesOnTheSameDirectory()
    {
        var storage = new Storage(Path.Combine(Path.GetTempPath(), $"cube-cache-{Guid.NewGuid():N}"));
        new Cache(new LocalDiskCacheDriver(storage)).Set("token", "abc");

        Assert.Equal("abc", new Cache(new LocalDiskCacheDriver(storage)).Get<string>("token"));
    }
}
