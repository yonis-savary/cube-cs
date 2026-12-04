[← HTTP client](./30-http-client.md) · [Contents](./README.md) · [Testing →](./32-testing.md)

# Unix socket server

`unix:serve <path>` serves an API on a unix socket, for callers on the same machine only: whoever
can open the socket file, which gets the permissions of the process `umask`. It starts from an
**empty router**, without your controllers nor your `WebApi`s, and dispatches `SocketServerSetup`
before listening so its listeners declare what it serves

```csharp
public sealed class SocketRoutes : EventListener
{
    public override void Register(EventDispatcher events) =>
        events.On<SocketServerSetup>(setup => setup.Router.Group("/internal", routes: [
            Route.Get("/ping", () => Response.Ok("up")),
        ]));
}
```

```sh
./App unix:serve /run/shop.sock
curl --unix-socket /run/shop.sock http://localhost/internal/ping
```

During a request `Router.Instance` is the socket router. Requests run concurrently, each in its own
scope, as over HTTP. An existing socket file nothing answers on is the leftover of a killed server
and is removed; one a server still listens on stops the command. The file is removed when the server
stops. `new UnixSocketServer(path, router, events).Build()` gives the `WebApplication` before it
runs. To serve the whole application on a socket instead, give Kestrel a unix address:
`ASPNETCORE_URLS=http://unix:/run/shop.sock ./App web:serve`.

[← HTTP client](./30-http-client.md) · [Contents](./README.md) · [Testing →](./32-testing.md)
