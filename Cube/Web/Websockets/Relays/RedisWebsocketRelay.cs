using System.Text.Json;
using System.Text.RegularExpressions;
using Cube.Env;
using StackExchange.Redis;

namespace Cube.Web.Websockets.Relays;

public sealed partial class RedisWebsocketRelay(string identifier = "cube", string? host = null, int port = 6379, string? password = null)
    : IWebsocketRelay, IDisposable
{
    readonly RedisConnection connection = new("WEBSOCKET", host, port, password);

    public RedisChannel Channel { get; } = RedisChannel.Literal($"websocket:{NonAlphanumeric().Replace(identifier.ToLowerInvariant(), ".")}");

    public async Task Publish(WebsocketSignal signal) =>
        await (await connection.GetSubscriberAsync()).PublishAsync(Channel, JsonSerializer.Serialize(signal));

    // A queue rather than a handler: StackExchange.Redis runs handlers concurrently, a queue keeps the order of the emits
    public async Task Subscribe(Func<WebsocketSignal, Task> deliver)
    {
        var queue = await (await connection.GetSubscriberAsync()).SubscribeAsync(Channel);
        queue.OnMessage(message => deliver(JsonSerializer.Deserialize<WebsocketSignal>((string)message.Message!)!));
    }

    public void Dispose() => connection.Dispose();

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NonAlphanumeric();
}
