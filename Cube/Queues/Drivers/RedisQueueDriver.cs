using System.Text.Json;
using Cube.Env;
using StackExchange.Redis;

namespace Cube.Queues.Drivers;

public sealed class RedisQueueDriver : IQueueDriver, IDisposable
{
    // Moves the due delayed items to the list in one step: two workers never promote the same item
    const string PromoteDueItems = """
        local due = redis.call('ZRANGEBYSCORE', KEYS[1], '-inf', ARGV[1], 'LIMIT', 0, 100)
        for _, item in ipairs(due) do
            redis.call('ZREM', KEYS[1], item)
            redis.call('RPUSH', KEYS[2], item)
        end
        return #due
        """;

    readonly Lazy<ConnectionMultiplexer> connection;

    public RedisQueueDriver(string? host = null, int port = 6379, string? password = null)
    {
        host ??= AppEnvironment.Instance.Get("QUEUE_REDIS_HOST", "redis");
        if (string.IsNullOrEmpty(host))
            throw new ArgumentException("RedisQueueDriver needs a host, given here or by the QUEUE_REDIS_HOST environment variable", nameof(host));

        Host = host;
        Port = port;
        password ??= AppEnvironment.Instance.Get("QUEUE_REDIS_PASSWORD") is { Length: > 0 } fromEnvironment ? fromEnvironment : null;

        var options = new ConfigurationOptions { EndPoints = { { host, port } }, Password = password, AbortOnConnectFail = false };
        connection = new Lazy<ConnectionMultiplexer>(() => ConnectionMultiplexer.Connect(options));
    }

    public string Host { get; }

    public int Port { get; }

    IDatabase Redis => connection.Value.GetDatabase();

    public void Push(string queue, QueuedItem item)
    {
        var stored = JsonSerializer.Serialize(new StoredItem(item.Payload, item.Attempt, item.AvailableAt.ToUnixTimeMilliseconds(), Guid.NewGuid().ToString("N")));
        if (item.IsDue())
            Redis.ListRightPush(queue, stored);
        else
            Redis.SortedSetAdd(DelayedKey(queue), stored, item.AvailableAt.ToUnixTimeMilliseconds());
    }

    public QueuedItem? Next(string queue)
    {
        Redis.ScriptEvaluate(PromoteDueItems, [DelayedKey(queue), queue], [DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()]);
        if (Redis.ListLeftPop(queue) is not { HasValue: true } popped)
            return null;

        var stored = JsonSerializer.Deserialize<StoredItem>((string)popped!)!;
        return new QueuedItem(stored.Payload, stored.Attempt, DateTimeOffset.FromUnixTimeMilliseconds(stored.AvailableAt));
    }

    public void Flush(string queue) => Redis.KeyDelete([queue, DelayedKey(queue)]);

    public void Dispose()
    {
        if (connection.IsValueCreated)
            connection.Value.Dispose();
    }

    static string DelayedKey(string queue) => $"{queue}:delayed";

    // The id keeps two identical items apart in the sorted set, which would otherwise hold them once
    sealed record StoredItem(string Payload, int Attempt, long AvailableAt, string Id);
}
