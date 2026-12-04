using StackExchange.Redis;

namespace Cube.Env;

public sealed class RedisConnection : IDisposable
{
    readonly ConfigurationOptions options;
    readonly SemaphoreSlim connecting = new(1, 1);
    volatile ConnectionMultiplexer? multiplexer;

    public RedisConnection(string environmentPrefix, string? host = null, int port = 6379, string? password = null, AppEnvironment? environment = null)
    {
        environment ??= AppEnvironment.Instance;
        host ??= environment.Get($"{environmentPrefix}_REDIS_HOST", "redis");
        if (string.IsNullOrEmpty(host))
            throw new ArgumentException($"A Redis connection needs a host, given here or by the {environmentPrefix}_REDIS_HOST environment variable", nameof(host));

        password ??= environment.Get($"{environmentPrefix}_REDIS_PASSWORD") is { Length: > 0 } fromEnvironment ? fromEnvironment : null;
        Host = host;
        Port = port;
        options = new ConfigurationOptions { EndPoints = { { host, port } }, Password = password, AbortOnConnectFail = false };
    }

    public string Host { get; }

    public int Port { get; }

    public IDatabase Database => Connect().GetDatabase();

    // The first call of an async flow must not open the connection synchronously: a blocked thread is what the async API avoids
    public async Task<IDatabase> GetDatabaseAsync() => (await ConnectAsync()).GetDatabase();

    public async Task<ISubscriber> GetSubscriberAsync() => (await ConnectAsync()).GetSubscriber();

    public IEnumerable<RedisKey> Keys(string pattern) =>
        Connect().GetServers().SelectMany(server => server.Keys(pattern: pattern));

    public async Task<IReadOnlyList<RedisKey>> KeysAsync(string pattern)
    {
        var keys = new List<RedisKey>();
        foreach (var server in (await ConnectAsync()).GetServers())
        {
            await foreach (var key in server.KeysAsync(pattern: pattern))
                keys.Add(key);
        }

        return keys;
    }

    public void Dispose()
    {
        multiplexer?.Dispose();
        connecting.Dispose();
    }

    ConnectionMultiplexer Connect()
    {
        if (multiplexer is { } connected)
            return connected;

        connecting.Wait();
        try
        {
            return multiplexer ??= ConnectionMultiplexer.Connect(options);
        }
        finally
        {
            connecting.Release();
        }
    }

    async Task<ConnectionMultiplexer> ConnectAsync()
    {
        if (multiplexer is { } connected)
            return connected;

        await connecting.WaitAsync();
        try
        {
            return multiplexer ??= await ConnectionMultiplexer.ConnectAsync(options);
        }
        finally
        {
            connecting.Release();
        }
    }
}
