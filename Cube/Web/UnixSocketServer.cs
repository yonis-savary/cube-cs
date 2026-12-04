using System.Net.Sockets;
using Cube.Core;
using Cube.Events;
using Cube.Web.Events;
using Cube.Web.Routing;
using Microsoft.AspNetCore.Builder;

namespace Cube.Web;

public sealed class UnixSocketServer(string socketPath, Router? router = null, EventDispatcher? events = null)
{
    public string SocketPath { get; } = socketPath;

    public Router Router { get; } = router ?? new Router(new RouterConfiguration(loadControllers: false));

    public WebApplication Build()
    {
        RemoveLeftoverSocket();
        (events ?? EventDispatcher.Instance).Dispatch(new SocketServerSetup(Router));

        var application = Server.CreateApplication(["--urls", $"http://unix:{SocketPath}"]);
        application.Run(context => Scope.RunAsync(() =>
        {
            Scope.Current.Provide(Router);
            return Server.Handle(context);
        }));
        return application;
    }

    public async Task Serve()
    {
        var application = Build();
        try
        {
            await application.RunAsync();
        }
        finally
        {
            File.Delete(SocketPath);
        }
    }

    void RemoveLeftoverSocket()
    {
        if (!File.Exists(SocketPath))
            return;

        using var probe = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            probe.Connect(new UnixDomainSocketEndPoint(SocketPath));
        }
        catch (SocketException)
        {
            File.Delete(SocketPath);
            return;
        }

        throw new InvalidOperationException($"[{SocketPath}] is served by another process: stop it, or give another socket path");
    }
}
