[← Queues](./28-queues.md) · [Contents](./README.md) · [HTTP client →](./30-http-client.md)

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
`Authentication.Instance` are those of the browser. The handshake does not go through the router:
neither the `commonMiddlewares` nor any route middleware runs for it, so `Authorize()` is the only
check a channel gets. A channel is built once, at startup: read
per-request components through `Instance`, not through its constructor. Emit from anywhere in the
application:

```csharp
await new OrderChannel().Emit(new { status = "shipped" }, order.Id);   // to every client of /orders/{id}
```

`Emit()` serializes the data once, as a response would, and hands it to the relay. A client sending
invalid JSON, a message failing the rule, or a message whose `OnMessage()` throws receives
`{"error": ...}` and stays connected.

## Reacting to a client joining or leaving

`OnSubscribe()` runs once `Authorize()` accepted the client, in the same scope, before the client
receives anything else: emits reach it only once it returns. `OnUnsubscribe()` runs once the client is
gone, whichever side closed it or when the connection dropped, after it left
`WebsocketRouter.Subscribers`.

```csharp
public sealed class DeviceChannel : Channel
{
    public override async Task OnSubscribe(ChannelSubscriber subscriber)
    {
        await subscriber.Send(new { type = "connection", uuid = subscriber.Id });   // to this client only
        await History.Instance.Write("device.connected", subscriber.Request.GetHeader("X-Device-Name"));
    }

    public override Task OnUnsubscribe(ChannelSubscriber subscriber) =>
        History.Instance.Write("device.disconnected", subscriber.Id);
}
```

An exception in `OnSubscribe()` is logged, the client receives `{"error": "Internal error"}` and is
closed, and `OnUnsubscribe()` does not run. An exception in `OnUnsubscribe()` is logged.

## Choosing what each subscriber receives

An emit reaches each subscriber of its path through `Deliver()`, which by default sends the emitted
JSON as is. Override it to filter subscribers, send each one a different message, or close them; it
answers whether it sent something:

```csharp
public override async Task<bool> Deliver(ChannelSubscriber subscriber, WebsocketSignal signal)
{
    var payload = (IReadOnlyDictionary<string, object?>)JsonHelpers.Parse(signal.Payload)!;
    if (!listeners.Listens(subscriber.Id, (string)payload["event"]!))
        return false;

    var delivery = await Delivery.Create(subscriber.Id, payload);
    await subscriber.Send(new { type = "event", delivery = delivery.Id, payload });
    return true;
}
```

`Deliver()` runs on the process holding the subscriber, behind any relay, so it may reach the
database. It does not run in the subscriber's handshake scope: read the client from
`subscriber.Request`, not from `Session.Instance`. `subscriber.Close()` sends the close frame without
waiting for the client's answer, so a dispatch never waits on a slow client. An exception in
`Deliver()` is logged and misses that subscriber only.

## Reference

| `WebsocketConfiguration` option | Default | Does |
|---|---|---|
| `allowedOrigins` | the `CorsConfiguration` ones, `*` left out | origins a browser may connect from, `*` for any; a connection without `Origin` is accepted |
| `maxMessagesPerMinute` | `600` | messages one client may send, `null` for no limit |
| `maxMessageSize` | `65536` | bytes of one message; a larger one closes the connection |
| `keepAliveInterval` | 30 seconds | ping interval |
| `relay` | a `LocalWebsocketRelay` | how an emit reaches the processes holding the clients |

A connection to a path no channel answers gets `404`, one from a refused origin `403`. Browsers apply
no CORS to websockets: the origin check is what keeps another site from opening one with your
user's cookies, so a CORS `*` does not open websockets to every site. List your origins, or pass
`allowedOrigins: ["*"]` to accept any of them on purpose.

```csharp
new WebsocketConfiguration(allowedOrigins: ["https://shop.example.org"]);
```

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
clients of this process a `Deliver()` sent something to. Another relay implements `IWebsocketRelay`:
`Publish(signal)` and `Subscribe(deliver)`.

[← Queues](./28-queues.md) · [Contents](./README.md) · [HTTP client →](./30-http-client.md)
