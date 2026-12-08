using System.Runtime.Versioning;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;

namespace Cube.Tests.Env.Caches;

public sealed class CacheDriverTests
{
    public static TheoryData<string> Drivers => TestCaches.Drivers;

    [Theory]
    [MemberData(nameof(Drivers))]
    public void StoresReadsAndDeletesAnEntry(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);

        cacheDriver.Set("invoice:42", "\"paid\"", Cache.DefaultTimeToLive);
        Assert.Equal("\"paid\"", cacheDriver.Get("invoice:42"));
        Assert.Null(cacheDriver.Get("invoice:43"));

        cacheDriver.Delete("invoice:42");
        Assert.Null(cacheDriver.Get("invoice:42"));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public async Task AnEntryExpiresAfterItsTimeToLive(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);
        cacheDriver.Set("short", "1", TimeSpan.FromMilliseconds(300));
        cacheDriver.Set("forever", "2", Cache.Permanent);

        await Task.Delay(600, TestContext.Current.CancellationToken);

        Assert.Null(cacheDriver.Get("short"));
        Assert.Equal("2", cacheDriver.Get("forever"));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void IncrementsACounter(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);

        Assert.Equal(1, cacheDriver.Increment("visits", 1, Cache.DefaultTimeToLive));
        Assert.Equal(6, cacheDriver.Increment("visits", 5, Cache.DefaultTimeToLive));
        Assert.Equal(4, cacheDriver.Increment("visits", -2, Cache.DefaultTimeToLive));
        Assert.Equal(0, cacheDriver.Increment("untouched", 0, Cache.DefaultTimeToLive));
        Assert.Equal("4", cacheDriver.Get("visits"));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void ConcurrentIncrementsAreNotLost(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);

        // Threads of their own: 50 pool threads blocked on synchronous Redis calls starve the pool the client needs to answer them
        var threads = Enumerable.Range(0, 50).Select(_ => new Thread(() => cacheDriver.Increment("hits", 1, Cache.DefaultTimeToLive))).ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());

        Assert.Equal("50", cacheDriver.Get("hits"));
    }

    [Theory]
    [MemberData(nameof(Drivers))]
    public void ClearsTheEntriesOfAPrefix(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);
        cacheDriver.Set("users-1", "1", Cache.DefaultTimeToLive);
        cacheDriver.Set("users-2", "2", Cache.DefaultTimeToLive);
        cacheDriver.Set("orders-1", "3", Cache.DefaultTimeToLive);
        cacheDriver.Set("users*", "4", Cache.DefaultTimeToLive);

        var removed = cacheDriver.Clear("users-");

        Assert.Equal(["users-1", "users-2"], removed.Order());
        Assert.Null(cacheDriver.Get("users-1"));
        Assert.Equal("3", cacheDriver.Get("orders-1"));
        Assert.Equal("4", cacheDriver.Get("users*"));
    }

    [Theory]
    [InlineData("memory")]
    [InlineData("disk")]
    public void RefusesToIncrementAValueThatIsNoInteger(string driver)
    {
        var cacheDriver = TestCaches.Create(driver);
        cacheDriver.Set("name", "\"Ada\"", Cache.DefaultTimeToLive);

        Assert.Contains("[name]", Assert.Throws<InvalidOperationException>(() => cacheDriver.Increment("name", 1, Cache.DefaultTimeToLive)).Message);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void ADiskEntryIsReadableByItsOwnerOnly()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions only");
        var cacheDriver = (LocalDiskCacheDriver)TestCaches.Create("disk");

        cacheDriver.Set("invoice:42", "\"paid\"", Cache.DefaultTimeToLive);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Assert.Single(cacheDriver.Storage.Files())));
    }
}
