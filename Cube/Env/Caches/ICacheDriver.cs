namespace Cube.Env.Caches;

public interface ICacheDriver
{
    string? Get(string key);

    void Set(string key, string payload, TimeSpan timeToLive);

    void Delete(string key);

    long Increment(string key, long by, TimeSpan timeToLive);

    IReadOnlyList<string> Clear(string keyPrefix);

    // A driver doing no I/O, or doing it on the local disk, keeps these defaults; a networked one answers them asynchronously
    Task<string?> GetAsync(string key) => Task.FromResult(Get(key));

    Task SetAsync(string key, string payload, TimeSpan timeToLive)
    {
        Set(key, payload, timeToLive);
        return Task.CompletedTask;
    }

    Task DeleteAsync(string key)
    {
        Delete(key);
        return Task.CompletedTask;
    }

    Task<long> IncrementAsync(string key, long by, TimeSpan timeToLive) => Task.FromResult(Increment(key, by, timeToLive));

    Task<IReadOnlyList<string>> ClearAsync(string keyPrefix) => Task.FromResult(Clear(keyPrefix));
}
