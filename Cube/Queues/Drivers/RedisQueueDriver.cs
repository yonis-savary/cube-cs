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

    readonly RedisConnection connection;

    public RedisQueueDriver(string? host = null, int port = 6379, string? password = null) =>
        connection = new RedisConnection("QUEUE", host, port, password);

    public string Host => connection.Host;

    public int Port => connection.Port;

    IDatabase Redis => connection.Database;

    public void Push(string queue, QueuedItem item)
    {
        if (item.IsDue())
            Redis.ListRightPush(queue, Store(item));
        else
            Redis.SortedSetAdd(DelayedKey(queue), Store(item), item.AvailableAt.ToUnixTimeMilliseconds());
    }

    public QueuedItem? Next(string queue)
    {
        Redis.ScriptEvaluate(PromoteDueItems, [DelayedKey(queue), queue], [DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()]);
        return Redis.ListLeftPop(queue) is { HasValue: true } popped ? Restore(popped) : null;
    }

    public void Flush(string queue) => Redis.KeyDelete([queue, DelayedKey(queue)]);

    public async Task PushAsync(string queue, QueuedItem item)
    {
        var redis = await connection.GetDatabaseAsync();
        if (item.IsDue())
            await redis.ListRightPushAsync(queue, Store(item));
        else
            await redis.SortedSetAddAsync(DelayedKey(queue), Store(item), item.AvailableAt.ToUnixTimeMilliseconds());
    }

    public async Task<QueuedItem?> NextAsync(string queue)
    {
        var redis = await connection.GetDatabaseAsync();
        await redis.ScriptEvaluateAsync(PromoteDueItems, [DelayedKey(queue), queue], [DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()]);
        return await redis.ListLeftPopAsync(queue) is { HasValue: true } popped ? Restore(popped) : null;
    }

    public async Task FlushAsync(string queue) => await (await connection.GetDatabaseAsync()).KeyDeleteAsync([queue, DelayedKey(queue)]);

    public void Dispose() => connection.Dispose();

    static string DelayedKey(string queue) => $"{queue}:delayed";

    static string Store(QueuedItem item) =>
        JsonSerializer.Serialize(new StoredItem(item.Payload, item.Attempt, item.AvailableAt.ToUnixTimeMilliseconds(), Guid.NewGuid().ToString("N")));

    static QueuedItem Restore(RedisValue popped)
    {
        var stored = JsonSerializer.Deserialize<StoredItem>((string)popped!)!;
        return new QueuedItem(stored.Payload, stored.Attempt, DateTimeOffset.FromUnixTimeMilliseconds(stored.AvailableAt));
    }

    // The id keeps two identical items apart in the sorted set, which would otherwise hold them once
    sealed record StoredItem(string Payload, int Attempt, long AvailableAt, string Id);
}
