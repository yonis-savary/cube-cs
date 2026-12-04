using System.Net.Sockets;
using Cube.Events;
using Cube.Web;
using Cube.Web.Events;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.Tests.Web;

public sealed class UnixSocketServerTests : IDisposable
{
    readonly string socketPath = Path.Combine(Path.GetTempPath(), $"cube-{Guid.NewGuid():N}.sock");

    static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => File.Delete(socketPath);

    static EventDispatcher Declaring(params Route[] routes) =>
        new EventDispatcher().On<SocketServerSetup>(setup => setup.Router.AddRoutes(routes));

    HttpClient Client() => new(new SocketsHttpHandler
    {
        ConnectCallback = async (_, cancellation) =>
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellation);
            return new NetworkStream(socket, ownsSocket: true);
        },
    });

    [Fact]
    public async Task ServesTheRoutesItsSetupListenersDeclareOnly()
    {
        var server = new UnixSocketServer(socketPath, events: Declaring(Route.Get("/ping", () => Response.Ok($"{Router.Instance.Routes.Count()} route"))));
        await using var application = server.Build();
        await application.StartAsync(Cancellation);

        using var client = Client();
        var ping = await client.GetAsync("http://localhost/ping", Cancellation);
        var missing = await client.GetAsync("http://localhost/products", Cancellation);

        Assert.Equal("1 route", await ping.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(404, (int)missing.StatusCode);
        await application.StopAsync(Cancellation);
    }

    [Fact]
    public async Task RemovesTheSocketLeftByAKilledServer()
    {
        using (var killed = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
            killed.Bind(new UnixDomainSocketEndPoint(socketPath));

        await using var application = new UnixSocketServer(socketPath, events: Declaring(Route.Get("/ping", () => Response.Ok("up")))).Build();
        await application.StartAsync(Cancellation);

        using var client = Client();
        Assert.Equal("up", await client.GetStringAsync("http://localhost/ping", Cancellation));
        await application.StopAsync(Cancellation);
    }

    [Fact]
    public async Task RefusesASocketAnotherServerListensOn()
    {
        await using var running = new UnixSocketServer(socketPath, events: new EventDispatcher()).Build();
        await running.StartAsync(Cancellation);

        var exception = Assert.Throws<InvalidOperationException>(() => new UnixSocketServer(socketPath, events: new EventDispatcher()).Build());

        Assert.Contains("is served by another process", exception.Message);
        await running.StopAsync(Cancellation);
    }
}
