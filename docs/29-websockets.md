[← Queues](./28-queues.md) · [Contents](./README.md) · [Unix socket server →](./30-unix-socket-server.md)

# Websockets

Websockets run in the HTTP process, on the same port. A channel is a class extending `Channel`,
discovered at startup:

```csharp
public sealed class OrderChannel : Channel
{
    public override string Route => "/orders/{int:order}";

    // null accepts the subscription, a string refuses it and is sent to the client
    public override Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request) =>
        Task.FromResult(Authentication.Instance.IsLogged() ? null : "Login first");

    // Without a rule, messages sent by clients are ignored
    public override Rule? GetMessageRule() => Param.Object(new() { ["note"] = Param.String() });

    public override Task OnMessage(ChannelSubscriber from, object? data) =>
        Emit(new { note = ((IReadOnlyDictionary<string, object?>)data!)["note"] }, from.Slugs["order"]);
}
```

`Authorize()` gets the handshake as a `Request`, and runs in its scope: `Session.Instance` and
`Authentication.Instance` are those of the browser. A channel is built once, at startup: read
per-request components through `Instance`, not through its constructor. Emit from anywhere in the
application:

```csharp
await new OrderChannel().Emit(new { status = "shipped" }, order.Id);   // to every client of /orders/{id}
```

`Emit()` serializes the data once, as a response would, and hands it to the relay. A client sending
invalid JSON, a message failing the rule, or a message whose `OnMessage()` throws receives
`{"error": ...}` and stays connected.

| `WebsocketConfiguration` option | Default | Does |
|---|---|---|
| `allowedOrigins` | the `CorsConfiguration` ones | origins a browser may connect from, `*` for any; a connection without `Origin` is accepted |
| `maxMessagesPerMinute` | `600` | messages one client may send, `null` for no limit |
| `maxMessageSize` | `65536` | bytes of one message; a larger one closes the connection |
| `keepAliveInterval` | 30 seconds | ping interval |
| `relay` | a `LocalWebsocketRelay` | how an emit reaches the processes holding the clients |

A connection to a path no channel answers gets `404`, one from a refused origin `403`.

The relay carries each emit to the processes holding the clients. `LocalWebsocketRelay` stays in the
process: an emit from a queue worker or a command reaches nobody. `RedisWebsocketRelay` publishes on
Redis, and every web instance delivers to its own clients, so it works behind a load balancer and
from any process:

```csharp
new WebsocketConfiguration(relay: new RedisWebsocketRelay("shop"));   // WEBSOCKET_REDIS_HOST, WEBSOCKET_REDIS_PASSWORD
```

Applications sharing a Redis are kept apart by their identifier. A process subscribes to the relay
when its first client connects, and tries again on the next client when Redis was unreachable; an
emit published while it was unreachable is lost, as Redis keeps no pub/sub history. With a relay, an
emit cannot know how many clients it reached: `WebsocketRouter.Dispatch(signal)` answers how many
clients of this process received a signal. Another relay implements `IWebsocketRelay`:
`Publish(signal)` and `Subscribe(deliver)`.

[← Queues](./28-queues.md) · [Contents](./README.md) · [Unix socket server →](./30-unix-socket-server.md)
