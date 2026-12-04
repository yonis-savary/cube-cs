using Cube.Tests.Data;
using Cube.Web.Websockets.Relays;

namespace Cube.Tests.Web.Websockets;

public sealed class WebsocketRelayTests
{
    static readonly WebsocketSignal Shipped = new("App.OrderChannel", "/orders/1", """{"status":"shipped"}""");

    public static TheoryData<string> Relays => ["local", "redis"];

    static (IWebsocketRelay Publisher, IWebsocketRelay Receiver) Create(string relay)
    {
        if (relay == "local")
        {
            var local = new LocalWebsocketRelay();
            return (local, local);
        }
        if (!TestDatabases.ServicesEnabled)
            Assert.Skip("The redis service is off: run `make test` to start it");

        var identifier = $"test-{Guid.NewGuid():N}";
        var port = int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_REDIS_PORT") ?? "9913");
        return (new RedisWebsocketRelay(identifier, "127.0.0.1", port), new RedisWebsocketRelay(identifier, "127.0.0.1", port));
    }

    [Theory]
    [MemberData(nameof(Relays))]
    public async Task ASignalReachesEverySubscriberInTheOrderItWasPublished(string relay)
    {
        var (publisher, receiver) = Create(relay);
        var received = new List<WebsocketSignal>();
        var both = new TaskCompletionSource();
        await receiver.Subscribe(signal =>
        {
            lock (received)
            {
                received.Add(signal);
                if (received.Count == 2)
                    both.SetResult();
            }
            return Task.CompletedTask;
        });

        await publisher.Publish(Shipped);
        await publisher.Publish(Shipped with { Payload = """{"status":"delivered"}""" });
        await both.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal([Shipped, Shipped with { Payload = """{"status":"delivered"}""" }], received);
        (publisher as IDisposable)?.Dispose();
        (receiver as IDisposable)?.Dispose();
    }

    [Fact]
    public async Task ARedisRelayDoesNotReachAnotherApplication()
    {
        var (publisher, _) = Create("redis");
        var port = int.Parse(Environment.GetEnvironmentVariable("CUBE_TEST_REDIS_PORT") ?? "9913");
        using var other = new RedisWebsocketRelay($"other-{Guid.NewGuid():N}", "127.0.0.1", port);
        var received = false;
        await other.Subscribe(_ =>
        {
            received = true;
            return Task.CompletedTask;
        });

        await publisher.Publish(Shipped);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.False(received);
        ((IDisposable)publisher).Dispose();
    }
}
