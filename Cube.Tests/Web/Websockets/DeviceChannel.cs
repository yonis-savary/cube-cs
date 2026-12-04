using System.Collections.Concurrent;
using System.Net.WebSockets;
using Cube.Helpers;
using Cube.Web.Http;
using Cube.Web.Websockets;
using Cube.Web.Websockets.Relays;

namespace Cube.Tests.Web.Websockets;

public sealed class DeviceChannel : Channel
{
    public static ConcurrentDictionary<Guid, bool> Unsubscribed { get; } = new();

    public override string Route => "/test-websockets/devices/{int:device}";

    public override Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request) => Task.FromResult<string?>(null);

    public override Task OnSubscribe(ChannelSubscriber subscriber) =>
        subscriber.Slugs["device"] == "0"
            ? throw new InvalidOperationException("The device registry is down")
            : subscriber.Send(new { type = "connection", uuid = subscriber.Id });

    public override Task OnUnsubscribe(ChannelSubscriber subscriber)
    {
        Unsubscribed.AddOrUpdate(subscriber.Id, WebsocketRouter.Instance.Subscribers.Contains(subscriber), (_, _) => throw new InvalidOperationException($"{subscriber.Id} unsubscribed twice"));
        return Task.CompletedTask;
    }

    public override async Task<bool> Deliver(ChannelSubscriber subscriber, WebsocketSignal signal)
    {
        var payload = (IReadOnlyDictionary<string, object?>)JsonHelpers.Parse(signal.Payload)!;
        if (payload.GetValueOrDefault("skip") is true)
            return false;

        if (payload.GetValueOrDefault("disconnect") is string reason)
        {
            await subscriber.Send(new { type = "disconnect", reason });
            await subscriber.Close(WebSocketCloseStatus.NormalClosure, reason);
            return true;
        }

        await subscriber.Send(new { type = "event", delivery = subscriber.Id, payload });
        return true;
    }
}
