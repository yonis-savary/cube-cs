using Cube.Env.Caches.Drivers;
using Cube.Env.Configuration;

namespace Cube.Env.Caches;

public sealed class CacheConfiguration(ICacheDriver? driver = null) : ConfigurationElement<CacheConfiguration>
{
    public ICacheDriver Driver { get; } = driver ?? MemoryCacheDriver.Instance;
}
