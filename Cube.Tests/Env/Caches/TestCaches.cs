using Cube.Env;
using Cube.Env.Caches;
using Cube.Env.Caches.Drivers;
using Cube.Tests.Data;

namespace Cube.Tests.Env.Caches;

internal static class TestCaches
{
    public static TheoryData<string> Drivers => ["memory", "disk", "redis"];

    public static ICacheDriver Create(string driver)
    {
        if (driver == "redis" && !TestDatabases.ServicesEnabled)
            Assert.Skip("The redis service is off: run `make test` to start it");

        return driver switch
        {
            "memory" => new MemoryCacheDriver(),
            "disk" => new LocalDiskCacheDriver(new Storage(Path.Combine(Path.GetTempPath(), $"cube-cache-{Guid.NewGuid():N}"))),
            _ => new RedisCacheDriver($"test-{Guid.NewGuid():N}", "127.0.0.1", int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_REDIS_PORT") ?? "9913")),
        };
    }

    public static Cache Memory() => new(new MemoryCacheDriver());
}
