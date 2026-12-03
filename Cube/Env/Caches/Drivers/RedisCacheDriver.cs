using System.Text.RegularExpressions;
using StackExchange.Redis;

namespace Cube.Env.Caches.Drivers;

public sealed partial class RedisCacheDriver(string identifier = "cube", string? host = null, int port = 6379, string? password = null)
    : ICacheDriver, IDisposable
{
    const string IncrementScript = """
        if tonumber(ARGV[2]) > 0 then
            redis.call('SET', KEYS[1], 0, 'NX', 'PX', ARGV[2])
        else
            redis.call('SET', KEYS[1], 0, 'NX')
        end
        return redis.call('INCRBY', KEYS[1], ARGV[1])
        """;

    readonly RedisConnection connection = new("CACHE", host, port, password);

    public string Prefix { get; } = $"cache:{NonAlphanumeric().Replace(identifier.ToLowerInvariant(), ".")}:";

    public string? Get(string key) => connection.Database.StringGet(Prefix + key) is { HasValue: true } payload ? (string)payload! : null;

    public void Set(string key, string payload, TimeSpan timeToLive)
    {
        if (timeToLive == Cache.Permanent)
            connection.Database.StringSet(Prefix + key, payload);
        else
            connection.Database.StringSet(Prefix + key, payload, timeToLive);
    }

    public void Delete(string key) => connection.Database.KeyDelete(Prefix + key);

    public long Increment(string key, long by, TimeSpan timeToLive) =>
        (long)connection.Database.ScriptEvaluate(IncrementScript, [Prefix + key], [by, (long)timeToLive.TotalMilliseconds]);

    public IReadOnlyList<string> Clear(string keyPrefix)
    {
        var removed = new List<string>();
        foreach (var key in connection.Keys(PatternOf(keyPrefix)))
        {
            connection.Database.KeyDelete(key);
            removed.Add(((string)key!)[Prefix.Length..]);
        }

        return removed;
    }

    public async Task<string?> GetAsync(string key) =>
        await (await connection.GetDatabaseAsync()).StringGetAsync(Prefix + key) is { HasValue: true } payload ? (string)payload! : null;

    public async Task SetAsync(string key, string payload, TimeSpan timeToLive)
    {
        var redis = await connection.GetDatabaseAsync();
        if (timeToLive == Cache.Permanent)
            await redis.StringSetAsync(Prefix + key, payload);
        else
            await redis.StringSetAsync(Prefix + key, payload, timeToLive);
    }

    public async Task DeleteAsync(string key) => await (await connection.GetDatabaseAsync()).KeyDeleteAsync(Prefix + key);

    public async Task<long> IncrementAsync(string key, long by, TimeSpan timeToLive) =>
        (long)await (await connection.GetDatabaseAsync()).ScriptEvaluateAsync(IncrementScript, [Prefix + key], [by, (long)timeToLive.TotalMilliseconds]);

    public async Task<IReadOnlyList<string>> ClearAsync(string keyPrefix)
    {
        var redis = await connection.GetDatabaseAsync();
        var removed = new List<string>();
        foreach (var key in await connection.KeysAsync(PatternOf(keyPrefix)))
        {
            await redis.KeyDeleteAsync(key);
            removed.Add(((string)key!)[Prefix.Length..]);
        }

        return removed;
    }

    public void Dispose() => connection.Dispose();

    string PatternOf(string keyPrefix) => Prefix + GlobSpecial().Replace(keyPrefix, @"\$0") + "*";

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NonAlphanumeric();

    [GeneratedRegex(@"[*?\[\]\\]")]
    private static partial Regex GlobSpecial();
}
