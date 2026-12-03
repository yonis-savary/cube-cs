namespace Cube.Env.Caches;

public interface ICacheDriver
{
    string? Get(string key);

    void Set(string key, string payload, TimeSpan timeToLive);

    void Delete(string key);

    long Increment(string key, long by, TimeSpan timeToLive);

    IReadOnlyList<string> Clear(string keyPrefix);
}
