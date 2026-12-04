namespace Cube.Web.Websockets.Relays;

public sealed class LocalWebsocketRelay : IWebsocketRelay
{
    readonly List<Func<WebsocketSignal, Task>> receivers = [];
    readonly Lock receiversLock = new();

    public Task Publish(WebsocketSignal signal)
    {
        Func<WebsocketSignal, Task>[] targets;
        lock (receiversLock)
            targets = [.. receivers];

        return Task.WhenAll(targets.Select(deliver => deliver(signal)));
    }

    public Task Subscribe(Func<WebsocketSignal, Task> deliver)
    {
        lock (receiversLock)
            receivers.Add(deliver);

        return Task.CompletedTask;
    }
}
