using System.Net.WebSockets;
using System.Text.Json;
using Cube.Web.Http;

namespace Cube.Web.Websockets;

public sealed class ChannelSubscriber(Channel channel, string path, IReadOnlyDictionary<string, string> slugs, Request request, WebSocket socket)
{
    readonly SemaphoreSlim sending = new(1, 1);
    DateTimeOffset windowStart = DateTimeOffset.MinValue;
    int messagesInWindow;

    public Guid Id { get; } = Guid.NewGuid();

    public Channel Channel { get; } = channel;

    public string Path { get; } = path;

    public IReadOnlyDictionary<string, string> Slugs { get; } = slugs;

    public Request Request { get; } = request;

    public bool IsOpen => socket.State == WebSocketState.Open;

    // A WebSocket accepts one send at a time: concurrent emits to the same subscriber wait for each other
    public Task Send(object? data, CancellationToken cancellation = default) =>
        SendJson(JsonSerializer.SerializeToUtf8Bytes(data, Response.JsonOptions), cancellation);

    public async Task SendJson(byte[] json, CancellationToken cancellation = default)
    {
        await sending.WaitAsync(cancellation);
        try
        {
            await socket.SendAsync(json, WebSocketMessageType.Text, true, cancellation);
        }
        finally
        {
            sending.Release();
        }
    }

    public bool ConsumeMessageAllowance(int maxMessagesPerMinute, DateTimeOffset? now = null)
    {
        now ??= DateTimeOffset.UtcNow;
        if (now.Value - windowStart >= TimeSpan.FromMinutes(1))
        {
            windowStart = now.Value;
            messagesInWindow = 0;
        }

        return ++messagesInWindow <= maxMessagesPerMinute;
    }

    // Waiting for the client to acknowledge the close, as CloseAsync() does, would hold the dispatch closing it
    public Task Close(WebSocketCloseStatus status = WebSocketCloseStatus.NormalClosure, string? reason = null, CancellationToken cancellation = default) =>
        IsOpen ? socket.CloseOutputAsync(status, reason, cancellation) : Task.CompletedTask;
}
