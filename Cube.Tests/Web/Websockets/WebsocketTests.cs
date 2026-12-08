using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Cube.Helpers;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Websockets;
using Cube.Web.Websockets.Relays;
using Microsoft.AspNetCore.Builder;

namespace Cube.Tests.Web.Websockets;

public sealed class WebsocketTests : IAsyncLifetime
{
    WebApplication? application;
    string address = "";

    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        application = Server.Build(["--urls", "http://127.0.0.1:0"]);
        await application.StartAsync(Cancellation);
        address = application.Urls.First().Replace("http://", "ws://");
    }

    public async ValueTask DisposeAsync()
    {
        await application!.StopAsync(Cancellation);
        await application.DisposeAsync();
    }

    async Task<ClientWebSocket> Connect(string path, string? origin = null)
    {
        var client = new ClientWebSocket();
        if (origin is not null)
            client.Options.SetRequestHeader("Origin", origin);

        await client.ConnectAsync(new Uri($"{address}{path}"), Cancellation);
        return client;
    }

    static async Task<string?> Receive(ClientWebSocket client)
    {
        var buffer = new byte[4096];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        var received = await client.ReceiveAsync(buffer, timeout.Token);
        return received.MessageType == WebSocketMessageType.Close ? null : Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    static Task Send(ClientWebSocket client, string message) =>
        client.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, Cancellation);

    static async Task WaitForSubscribers(int count, string path)
    {
        for (var wait = 0; wait < 100 && WebsocketRouter.Instance.Subscribers.Count(subscriber => subscriber.Path == path) < count; wait++)
            await Task.Delay(20, Cancellation);
    }

    [Fact]
    public async Task AnEmitReachesTheSubscribersOfItsPathOnly()
    {
        using var first = await Connect("/test-websockets/orders/1?token=staff");
        using var second = await Connect("/test-websockets/orders/1?token=staff");
        using var other = await Connect("/test-websockets/orders/2?token=staff");
        await WaitForSubscribers(2, "/test-websockets/orders/1");
        await WaitForSubscribers(1, "/test-websockets/orders/2");

        await WebsocketRouter.Instance.GetChannel<OrderChannel>().Emit(new { status = "shipped" }, 1);

        Assert.Equal("""{"status":"shipped"}""", await Receive(first));
        Assert.Equal("""{"status":"shipped"}""", await Receive(second));

        await new OrderChannel().Emit(new { status = "paid" }, 2);
        Assert.Equal("""{"status":"paid"}""", await Receive(other));
    }

    [Fact]
    public async Task ADispatchAnswersTheClientsOfThisProcessItReached()
    {
        using var client = await Connect("/test-websockets/orders/6?token=staff");
        await WaitForSubscribers(1, "/test-websockets/orders/6");

        var reached = await WebsocketRouter.Instance.Dispatch(new WebsocketSignal(typeof(OrderChannel).FullName!, "/test-websockets/orders/6", """{"status":"late"}"""));

        Assert.Equal(1, reached);
        Assert.Equal("""{"status":"late"}""", await Receive(client));
    }

    [Fact]
    public async Task OnSubscribeSendsTheFirstMessageAndOnUnsubscribeRunsOnceTheClientIsGone()
    {
        var client = await Connect("/test-websockets/devices/1");

        var connection = (IReadOnlyDictionary<string, object?>)JsonHelpers.Parse((await Receive(client))!)!;
        Assert.Equal("connection", connection["type"]);
        var id = Guid.Parse((string)connection["uuid"]!);

        await client.CloseAsync(WebSocketCloseStatus.NormalClosure, null, Cancellation);
        client.Dispose();
        for (var wait = 0; wait < 100 && !DeviceChannel.Unsubscribed.ContainsKey(id); wait++)
            await Task.Delay(20, Cancellation);

        Assert.False(DeviceChannel.Unsubscribed[id]);
    }

    [Fact]
    public async Task AFailingOnSubscribeClosesTheConnection()
    {
        using var client = await Connect("/test-websockets/devices/0");

        Assert.Equal("""{"error":"Internal error"}""", await Receive(client));
        Assert.Null(await Receive(client));
        Assert.Equal(WebSocketCloseStatus.InternalServerError, client.CloseStatus);
    }

    [Fact]
    public async Task DeliverDecidesWhatEachSubscriberReceives()
    {
        using var first = await Connect("/test-websockets/devices/2");
        using var second = await Connect("/test-websockets/devices/2");
        var firstId = (string)((IReadOnlyDictionary<string, object?>)JsonHelpers.Parse((await Receive(first))!)!)["uuid"]!;
        await Receive(second);
        await WaitForSubscribers(2, "/test-websockets/devices/2");
        var channel = typeof(DeviceChannel).FullName!;

        Assert.Equal(0, await WebsocketRouter.Instance.Dispatch(new WebsocketSignal(channel, "/test-websockets/devices/2", """{"skip":true}""")));
        Assert.Equal(2, await WebsocketRouter.Instance.Dispatch(new WebsocketSignal(channel, "/test-websockets/devices/2", """{"name":"deploy"}""")));
        Assert.Equal($$$"""{"type":"event","delivery":"{{{firstId}}}","payload":{"name":"deploy"}}""", await Receive(first));
        Assert.Contains("\"delivery\"", await Receive(second));

        await WebsocketRouter.Instance.GetChannel<DeviceChannel>().Emit(new { disconnect = "Key revoked" }, 2);
        Assert.Equal("""{"type":"disconnect","reason":"Key revoked"}""", await Receive(first));
        Assert.Null(await Receive(first));
        Assert.Equal("Key revoked", first.CloseStatusDescription);
    }

    [Fact]
    public async Task AMessageIsValidatedThenHandled()
    {
        using var client = await Connect("/test-websockets/orders/3?token=staff");
        await WaitForSubscribers(1, "/test-websockets/orders/3");

        await Send(client, "not json");
        Assert.Equal("""{"error":"Message must be a JSON object"}""", await Receive(client));

        await Send(client, """{"other":1}""");
        Assert.Contains("note is required", await Receive(client));

        await Send(client, """{"note":"crash"}""");
        Assert.Equal("""{"error":"Internal error"}""", await Receive(client));

        await Send(client, """{"note":"fragile"}""");
        Assert.Equal("""{"order":"3","note":"fragile"}""", await Receive(client));
    }

    [Fact]
    public async Task ARefusedSubscriptionReceivesItsReasonThenCloses()
    {
        using var client = await Connect("/test-websockets/orders/4");

        Assert.Equal("""{"error":"A staff token is needed"}""", await Receive(client));
        Assert.Null(await Receive(client));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, client.CloseStatus);
    }

    [Theory]
    [InlineData("/test-websockets/nowhere", null, "404")]
    [InlineData("/test-websockets/orders/5?token=staff", "https://evil.test", "403")]
    public async Task AConnectionWithoutChannelOrFromAnotherOriginIsRefused(string path, string? origin, string status)
    {
        var exception = await Assert.ThrowsAsync<WebSocketException>(() => Connect(path, origin));

        Assert.Contains(status, exception.Message);
    }

    [Fact]
    public async Task ATooLargeMessageClosesTheConnection()
    {
        using var client = await Connect("/test-websockets/orders/6?token=staff");
        await WaitForSubscribers(1, "/test-websockets/orders/6");

        await Send(client, new string('x', WebsocketRouter.Instance.Configuration.MaxMessageSize + 1));

        Assert.Null(await Receive(client));
        Assert.Equal(WebSocketCloseStatus.MessageTooBig, client.CloseStatus);
    }

    [Fact]
    public void ASubscriberIsLimitedPerMinute()
    {
        var subscriber = new ChannelSubscriber(new OrderChannel(), "/", new Dictionary<string, string>(), new Cube.Web.Http.Request(), WebSocket.CreateFromStream(new MemoryStream(), new WebSocketCreationOptions { IsServer = true }));
        var start = DateTimeOffset.UtcNow;

        Assert.True(subscriber.ConsumeMessageAllowance(2, start));
        Assert.True(subscriber.ConsumeMessageAllowance(2, start.AddSeconds(10)));
        Assert.False(subscriber.ConsumeMessageAllowance(2, start.AddSeconds(20)));
        Assert.True(subscriber.ConsumeMessageAllowance(2, start.AddMinutes(1)));
    }

    [Fact]
    public void TheOriginsDefaultToTheCorsOnes()
    {
        var configuration = new WebsocketConfiguration(["https://shop.test"]);

        Assert.True(configuration.AllowsOrigin(null));
        Assert.True(configuration.AllowsOrigin("https://shop.test"));
        Assert.False(configuration.AllowsOrigin("https://evil.test"));
        Assert.True(new WebsocketConfiguration(["*"]).AllowsOrigin("https://evil.test"));
        Assert.Equal(JsonSerializer.Serialize(new[] { "*" }), JsonSerializer.Serialize(new WebsocketConfiguration(["*"]).AllowedOrigins));
    }

    [Fact]
    public void AnyCorsOriginDoesNotOpenWebsocketsToEveryOrigin()
    {
        var cors = new Cube.Env.Configuration.Configuration(new CorsConfiguration(["*", "https://shop.test"]));

        var configuration = Cube.Env.Configuration.Configuration.WithInstance(cors, () => new WebsocketConfiguration());

        Assert.Equal(["https://shop.test"], configuration.AllowedOrigins);
        Assert.False(configuration.AllowsOrigin("https://evil.test"));
    }
}
