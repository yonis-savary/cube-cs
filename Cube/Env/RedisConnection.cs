using StackExchange.Redis;

namespace Cube.Env;

public sealed class RedisConnection : IDisposable
{
    readonly Lazy<ConnectionMultiplexer> connection;

    public RedisConnection(string environmentPrefix, string? host = null, int port = 6379, string? password = null, AppEnvironment? environment = null)
    {
        environment ??= AppEnvironment.Instance;
        host ??= environment.Get($"{environmentPrefix}_REDIS_HOST", "redis");
        if (string.IsNullOrEmpty(host))
            throw new ArgumentException($"A Redis connection needs a host, given here or by the {environmentPrefix}_REDIS_HOST environment variable", nameof(host));

        password ??= environment.Get($"{environmentPrefix}_REDIS_PASSWORD") is { Length: > 0 } fromEnvironment ? fromEnvironment : null;
        Host = host;
        Port = port;

        var options = new ConfigurationOptions { EndPoints = { { host, port } }, Password = password, AbortOnConnectFail = false };
        connection = new Lazy<ConnectionMultiplexer>(() => ConnectionMultiplexer.Connect(options));
    }

    public string Host { get; }

    public int Port { get; }

    public IDatabase Database => connection.Value.GetDatabase();

    public IEnumerable<RedisKey> Keys(string pattern) =>
        connection.Value.GetServers().SelectMany(server => server.Keys(pattern: pattern));

    public void Dispose()
    {
        if (connection.IsValueCreated)
            connection.Value.Dispose();
    }
}
