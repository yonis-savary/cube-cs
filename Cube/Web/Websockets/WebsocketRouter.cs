using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Cube.Core;
using Cube.Data;
using Cube.Env.Logging;
using Cube.Web.Http;
using Cube.Web.Websockets.Relays;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cube.Web.Websockets;

[Shared]
public sealed class WebsocketRouter : Component<WebsocketRouter>
{
    readonly ConcurrentDictionary<Guid, ChannelSubscriber> subscribers = new();
    readonly Lock subscribing = new();
    Task? subscription;

    public WebsocketRouter(WebsocketConfiguration? configuration = null, IEnumerable<Channel>? channels = null)
    {
        Configuration = configuration ?? WebsocketConfiguration.Resolve();
        Channels = [.. channels ?? Bunch.FromExtends<Channel>()];
    }

    public WebsocketConfiguration Configuration { get; }

    public IReadOnlyList<Channel> Channels { get; }

    public IReadOnlyCollection<ChannelSubscriber> Subscribers => [.. subscribers.Values];

    public TChannel GetChannel<TChannel>() where TChannel : Channel =>
        Channels.OfType<TChannel>().FirstOrDefault()
            ?? throw new InvalidOperationException($"[{typeof(TChannel).FullName}] is not a channel of this router");

    public async Task Handle(HttpContext context, Request request, Logger? logger = null)
    {
        logger ??= Logger.Instance;

        var origin = request.GetHeader("Origin");
        if (!Configuration.AllowsOrigin(origin))
        {
            logger.LogInformation("Websocket refused for origin [{Origin}]", origin);
            context.Response.StatusCode = StatusCode.Forbidden;
            return;
        }

        var (channel, slugs) = Channels.Select(candidate => (candidate, slugs: candidate.Match(request.Path))).FirstOrDefault(found => found.slugs is not null);
        if (channel is null)
        {
            logger.LogInformation("No channel found for path [{Path}]", request.Path);
            context.Response.StatusCode = StatusCode.NotFound;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = Configuration.KeepAliveInterval });
        var subscriber = new ChannelSubscriber(channel, request.Path, slugs!, request, socket);

        if (await channel.Authorize(slugs!, request) is { } refusal)
        {
            logger.LogInformation("Websocket refused by {Channel} on [{Path}]: {Refusal}", channel.GetType().Name, request.Path, refusal);
            await subscriber.Send(new { error = refusal });
            await subscriber.Close(WebSocketCloseStatus.PolicyViolation, refusal);
            return;
        }

        await SubscribeToTheRelay();
        if (!await Subscribe(subscriber, logger))
            return;

        subscribers[subscriber.Id] = subscriber;
        logger.LogInformation("{Channel} new subscriber {Id} ({Path})", channel.GetType().Name, subscriber.Id, request.Path);
        try
        {
            await ReceiveUntilClosed(socket, subscriber, context.RequestAborted, logger);
        }
        catch (WebSocketException exception)
        {
            logger.LogInformation("Websocket {Id} dropped: {Message}", subscriber.Id, exception.Message);
        }
        finally
        {
            subscribers.TryRemove(subscriber.Id, out _);
            logger.LogInformation("Websocket closed ({Id})", subscriber.Id);
            await Unsubscribe(subscriber, logger);
        }
    }

    public Task Emit(Type channelType, string path, object? data) =>
        Configuration.Relay.Publish(new WebsocketSignal(channelType.FullName!, path, JsonSerializer.Serialize(data, Response.JsonOptions)));

    public async Task<int> Dispatch(WebsocketSignal signal, Logger? logger = null)
    {
        logger ??= Logger.Instance;
        var targets = subscribers.Values.Where(subscriber => subscriber.Channel.GetType().FullName == signal.Channel && subscriber.Path == signal.Path).ToArray();

        var sent = await Task.WhenAll(targets.Select(subscriber => Deliver(subscriber, signal, logger)));

        var count = sent.Count(success => success);
        logger.LogInformation("{Channel} dispatched an event to {Count} subscribers ({Path})", signal.Channel, count, signal.Path);
        return count;
    }

    // OnSubscribe() runs before the subscriber is listed, so its message is the first the client receives
    static async Task<bool> Subscribe(ChannelSubscriber subscriber, Logger logger)
    {
        try
        {
            await subscriber.Channel.OnSubscribe(subscriber);
        }
        catch (Exception exception) when (exception is not WebSocketException)
        {
            logger.LogError(exception, "{Channel} failed to subscribe {Id}", subscriber.Channel.GetType().Name, subscriber.Id);
            await subscriber.Send(new { error = "Internal error" });
            await subscriber.Close(WebSocketCloseStatus.InternalServerError);
            return false;
        }

        return true;
    }

    // Unsubscribing runs in the finally of Handle(): an exception there would hide the one that ended the connection
    static async Task Unsubscribe(ChannelSubscriber subscriber, Logger logger)
    {
        try
        {
            await subscriber.Channel.OnUnsubscribe(subscriber);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "{Channel} failed to unsubscribe {Id}", subscriber.Channel.GetType().Name, subscriber.Id);
        }
    }

    // A failing Deliver() misses its own subscriber only: the others of the signal still receive it
    static async Task<bool> Deliver(ChannelSubscriber subscriber, WebsocketSignal signal, Logger logger)
    {
        try
        {
            return await subscriber.Channel.Deliver(subscriber, signal);
        }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException)
        {
            return false;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "{Channel} failed to deliver to {Id}", subscriber.Channel.GetType().Name, subscriber.Id);
            return false;
        }
    }

    // A relay that failed to subscribe, Redis being down, is tried again by the next client
    Task SubscribeToTheRelay()
    {
        lock (subscribing)
        {
            if (subscription is null or { IsFaulted: true })
                subscription = Configuration.Relay.Subscribe(signal => Dispatch(signal));

            return subscription;
        }
    }

    async Task ReceiveUntilClosed(WebSocket socket, ChannelSubscriber subscriber, CancellationToken cancellation, Logger logger)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();

        while (socket.State == WebSocketState.Open)
        {
            var received = await socket.ReceiveAsync(buffer, cancellation);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellation);
                return;
            }

            message.Write(buffer, 0, received.Count);
            if (message.Length > Configuration.MaxMessageSize)
            {
                await subscriber.Close(WebSocketCloseStatus.MessageTooBig, $"A message is limited to {Configuration.MaxMessageSize} bytes", cancellation);
                return;
            }
            if (!received.EndOfMessage)
                continue;

            var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            message.SetLength(0);
            await ReceiveMessage(subscriber, text, logger);
        }
    }

    // An exception from one OnMessage() answers that client only: the connection and the others go on
    async Task ReceiveMessage(ChannelSubscriber subscriber, string text, Logger logger)
    {
        try
        {
            await subscriber.Channel.Receive(subscriber, text, Configuration.MaxMessagesPerMinute);
        }
        catch (Exception exception) when (exception is not WebSocketException)
        {
            logger.LogError(exception, "{Channel} failed on a message of {Id}", subscriber.Channel.GetType().Name, subscriber.Id);
            await subscriber.Send(new { error = "Internal error" });
        }
    }
}
