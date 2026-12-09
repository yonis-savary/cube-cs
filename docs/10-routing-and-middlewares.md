[← Commands](./09-commands.md) · [Contents](./README.md) · [Requests and validation →](./11-requests-and-validation.md)

# Routing and middlewares

`Server` runs Kestrel and hands every request to the `Router`, each in its own scope. Here is a
whole application

```csharp
await Server.Run(args);

public sealed class ProductController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(
        Route.Get("/products", List),
        Route.Get("/products/{int:id}", Read));

    static string[] List(Request request) => ["Lamp", "Desk"];   // 200, a JSON array

    static Response Read(Request request, int id) =>
        id == 1 ? Response.Json(new { id, name = "Lamp" }) : Response.NotFound("No such product");
}
```

A controller is discovered: adding the class is enough. `Server.Build(args)` gives the
`WebApplication` before it runs, and `Server.Handle(context)` is the handler on its own. Kestrel
listens where `ASPNETCORE_URLS` says. Every request is logged as `GET /products 200 3ms`, and
the scope holds the `Request`, so the `Injector` gives it to any class built during the request.

## Routes

| Factory | Accepted methods |
|---|---|
| `Route.Get` | `GET`, and `HEAD`: Kestrel sends the headers of the `GET` response without its body |
| `Route.Post`, `Put`, `Patch`, `Delete`, `Options` | that method |
| `Route.Any` | any method |
| `new Route(path, callback, ["PUT", "PATCH"])` | the methods listed, an empty list meaning any; `GET` brings `HEAD` |

Each factory also takes `middlewares` (types) and `extras` (free metadata, read back with
`route.Extras`). A trailing slash does not matter, and when two routes match, the first declared
wins.

A slug is a path part between braces, `{name}` or `{format:name}`

| Format | Matches |
|---|---|
| none | one path part, never a `/` |
| `int`, `float`, `hex`, `uuid` | digits, a decimal number, hexadecimal, a UUID |
| `date`, `time`, `datetime` | `YYYY-MM-DD`, `HH:MM:SS`, `YYYY-MM-DD HH:MM:SS` |
| `any` | anything, slashes included |
| anything else | a regular expression: `{[a-z]{2}:lang}` |

A path a route pattern takes more than 100 ms to match is read as not matching that route, with a
warning in the log: a slug expression that backtracks without end cannot hold a request.

Slug values are URL-decoded. `request.SlugValues` holds them raw, and `route.BuildPath(1, 2)`
rebuilds a path from a route.

## Callback parameters

Parameters are filled by position, as in Cube PHP: the request first, then one parameter per slug,
then what the `Injector` resolves.

```csharp
// Route.Put("/agency/{agency}/user/{int:user}", UpdateUser)
static Response UpdateUser(UpdateUserRequest request, string agency, int user, Logger logger) => Response.NoContent();
```

| Parameter | Receives |
|---|---|
| first, typed `Request` | the request |
| first, typed with a `Request` subclass | the request rebuilt as that class and **validated**: a `422` with the errors otherwise |
| a slug position | the slug, converted to the parameter type (`int`, `Guid`, `DateOnly`...): a `404` when it does not convert |
| after the slugs | whatever the `Injector` resolves |

`request.GetSlugObject("user")` then gives what each parameter received, by name.

A static method is called as is. An instance method of a `Controller` (or any `WebApi`) runs on an
instance the `Injector` builds for that call, so its constructor receives its dependencies. A lambda
works too: `Route.Get("/ping", () => "pong")`.

| Callback returns | Client receives |
|---|---|
| a `Response` | that response |
| nothing, `null`, a completed `Task` | `204 No Content` |
| anything else, awaited when it is a `Task` or a `ValueTask` | `200`, the value as JSON (a string answers `"OK"`, quotes included) |

## Groups and middlewares

```csharp
router.Group("/api", [typeof(ApiKeyMiddleware)], function: api =>
{
    api.AddRoutes(Route.Get("/ping", () => "pong"));                                   // /api/ping
    api.Group("/admin", [typeof(AdminMiddleware)], routes: [Route.Get("/users", ListUsers)]);   // /api/admin/users
});
```

A middleware implements `IRouteMiddleware`. The `Injector` builds it for each call, so it can
receive dependencies

```csharp
public sealed class ApiKeyMiddleware(ApiKeys keys) : IRouteMiddleware
{
    public Task<Response> Handle(Request request, Func<Request, Task<Response>> next) =>
        keys.IsValid(request.GetHeader("X-Api-Key"))
            ? next(request)
            : Task.FromResult(Response.Unauthorized("Invalid API key"));
}
```

The chain runs the route's own middlewares, then the `commonMiddlewares` of `RouterConfiguration`,
then each group's, from the outermost. Middlewares run before the request is validated, so a client
they refuse never sees a `422`.

## Trusted proxies

`request.GetClientIp()` answers the address of the client: `Ip`, or what the trusted proxies of the
`RouterConfiguration` wrote in `X-Forwarded-For`, read from the right while the previous hop is
trusted. `request.IsSecure` reads `X-Forwarded-Proto` from a trusted proxy only.

```csharp
new RouterConfiguration(trustedProxies: ["10.0.0.0/8", "fd00::/8", "192.168.1.10"])
```

## Configuration

| Element | Options |
|---|---|
| `RouterConfiguration` | `loadControllers` (true), `apis`, `commonMiddlewares`, `commonPrefix` ("/"), `securityHeaders`, `trustedProxies`, `maxBodySize` (4 MiB, see [Request body](./11-requests-and-validation.md#request-body)) |
| `CorsConfiguration` | `allowedOrigins` (`CORS_ALLOWED_ORIGINS`), `allowHeaders`, `allowCredentials`, `maxAge` (86400) |

[← Commands](./09-commands.md) · [Contents](./README.md) · [Requests and validation →](./11-requests-and-validation.md)
