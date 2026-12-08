[← Websockets](./29-websockets.md) · [Contents](./README.md) · [Unix socket server →](./31-unix-socket-server.md)

# HTTP client

`HttpFetcher` calls other servers. It follows redirections itself, caps the time and the bytes of
each call, and can be restricted to public addresses. A failure comes back as a result, never as an
exception:

```csharp
using var fetcher = new HttpFetcher();

var result = await fetcher.Get("https://status.example.com/api/health");
if (!result.IsSuccess)
{
    Logger.Instance.LogWarning("Health check failed: {Failure} {Message}", result.Failure, result.Message);
    return Response.BadGateway("The status service is unavailable");
}

var health = result.Response.Text;               // or .Body for the bytes, .Status, .GetHeader()
```

Build a fetcher once and reuse it: it keeps its connections open between calls.

`result.Message` is meant for your logs, not for the client: it names the URL and the underlying
network error, which tells whoever chose the URL how your network answered. `result.Failure` says
which failure it is: `Timeout`, `TooLarge`, ...

## Configuring a fetcher

A fetcher is configured by extending it. Override the properties you need:

```csharp
public sealed class FaviconFetcher : HttpFetcher
{
    public override bool IsPublicOnly => true;
    public override TimeSpan Timeout => TimeSpan.FromSeconds(5);
    public override long MaxBodyBytes => 256 * 1024;
    public override int MaxRedirections => 3;
    public override string UserAgent => "Mozilla/5.0 (compatible; Tower favicon reader)";
}
```

| Member | Default | Does |
|---|---|---|
| `IsPublicOnly` | `false` | refuses every address that is not public, see below |
| `Timeout` | 30 seconds | for the whole call, redirections included |
| `MaxBodyBytes` | 16 MiB | bytes received for one response; more is a `TooLarge` failure |
| `MaxRedirections` | `10` | redirections the default `HandleRedirection()` follows |
| `CredentialHeaders` | `Authorization`, `Cookie`, `Proxy-Authorization` | headers not sent on a redirection to another origin |
| `FollowsHttpsToHttp` | `false` | whether the default `HandleRedirection()` follows a redirection from `https` down to `http` |
| `UserAgent` | `Mozilla/5.0 (compatible; cube-cs)` | sent unless the request has its own `User-Agent` |
| `UnixSocketPath` | `null` | sends every request to the server listening on this socket, see below |

The body is never decompressed, so a small compressed body cannot grow past `MaxBodyBytes`.

## Reaching public addresses only

A URL typed by a user must not let your server read its own network. With `IsPublicOnly`, every
connection, the first one and each one a redirection opens, checks the addresses the host resolves
to, then connects to those very addresses. A host resolving to a loopback, private, link-local,
site-local, CGNAT, multicast, reserved or unspecified address is refused, so is an IPv4-mapped or
NAT64 form of one. IPv4-compatible and IPv4-translated addresses (`::127.0.0.1`, `::ffff:0:7f00:1`)
and the local-use NAT64 prefix `64:ff9b:1::/48` are refused whatever they carry. The failure message
names the host, never the address it resolved to. A DNS answer changing between the check and the
connection cannot get around it. A public-only fetcher ignores the `HTTP_PROXY` variables, since the
proxy itself would be the address reached.

`IpAddresses.IsPublic(IPAddress)` gives the same check for your own use.

## Reaching a server on a Unix socket

A service of the same machine may listen on a socket file rather than a port. Give its path, and
every request reaches it, whatever the host of its URL; the host still goes in the `Host` header.
No proxy is used.

```csharp
public sealed class RendererFetcher : HttpFetcher
{
    public override string? UnixSocketPath => "/run/renderer/renderer.sock";
}

var result = await new RendererFetcher().Send(new HttpFetchRequest("POST", new Uri("http://renderer/pdf"), body: html));
```

## Choosing which redirection to follow

`HttpFetcher` follows `301`, `302`, `303`, `307` and `308` itself. A `303`, or a `POST` answered by
`301` or `302`, goes on with a `GET`. The `CredentialHeaders` are not sent to another origin: add the
headers your API keys travel in.

```csharp
public sealed class ShippingApiFetcher : HttpFetcher
{
    public override IReadOnlyList<string> CredentialHeaders => [.. base.CredentialHeaders, "X-Api-Key"];
}
```

Before each redirection it asks `HandleRedirection()`. `true` follows it, `false` returns the
redirection response as is, and an exception reaches the caller. Override it to choose:

```csharp
public sealed class PartnerFetcher : HttpFetcher
{
    protected override bool HandleRedirection(HttpFetchRequest request, HttpFetchResponse response, Uri nextUrl, int followed) =>
        nextUrl.Host == request.Url.Host && base.HandleRedirection(request, response, nextUrl, followed);   // stay on the same host
}
```

`nextUrl` is already resolved against the current URL. The default follows `http` and `https` URLs
while `followed` is under `MaxRedirections`, and refuses to go from `https` down to `http` unless
`FollowsHttpsToHttp` is `true`. Whatever it answers, a public-only fetcher still checks
the address the redirection leads to.

## Resolving a link

`HttpFetcher.ResolveUrl(baseUrl, reference)` resolves a link read in a page, relative or not,
against the page URL. It answers `null` for anything but `http` and `https`:

```csharp
var icon = HttpFetcher.ResolveUrl(page.Url, "/favicon.ico");   // https://shop.test/favicon.ico
```

## Other methods

`Send(HttpFetchRequest)` sends any method, headers and body:

```csharp
var request = new HttpFetchRequest("POST", new Uri("https://hooks.example.com/deploy"), new Dictionary<string, string>
{
    ["Content-Type"] = "application/json",
}, Encoding.UTF8.GetBytes("""{"ref":"main"}"""));

var result = await fetcher.Send(request);
```

## Testing

In a `CubeTestCase`, `MockHttp<TFetcher>(routes)` answers every call of that fetcher class with
routes, in memory. The path and the method choose the route, whatever the host, which a route reads
from the `Host` header. Redirections, `MaxBodyBytes` and `HandleRedirection()` apply as over the
network. A path no route matches answers `404`:

```csharp
MockHttp<FaviconFetcher>(
    Route.Get("/", () => Response.Html("""<link rel="icon" href="/static/icon.png">""")),
    Route.Get("/static/icon.png", () => Response.File("Tests/Fixtures/icon.png")));
```

The mock is kept by the test's scope: the routes your test calls see it too. A fetcher class that is
not mocked uses the network. Outside `CubeTestCase`, provide `new HttpMocks().Mock<TFetcher>(routes)`
in a scope.

## Reference

| `HttpFetchFailure` | When |
|---|---|
| `InvalidUrl` | the URL is not absolute, or not `http` or `https` |
| `InvalidHeader` | a header name or value holds a line break or a NUL character, which would let it write other headers |
| `NonPublicAddress` | a public-only fetcher met an address that is not public |
| `Unreachable` | DNS, connection or TLS failed, or the connection broke off |
| `Timeout` | `Timeout` elapsed |
| `TooLarge` | the body is over `MaxBodyBytes` |

| `HttpFetchResponse` | |
|---|---|
| `Status`, `IsOk` | the status code, and whether it is `2xx` |
| `Headers`, `GetHeader(name)` | the response and content headers, names case-insensitive |
| `Body`, `Text` | the bytes, and the bytes read as UTF-8 |
| `Url` | the URL that answered, after the redirections |

Cancelling the token given to `Get()` or `Send()` throws `OperationCanceledException`, as any
cancelled call does.

[← Websockets](./29-websockets.md) · [Contents](./README.md) · [Unix socket server →](./31-unix-socket-server.md)
