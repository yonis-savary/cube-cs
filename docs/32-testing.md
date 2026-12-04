[← Unix socket server](./31-unix-socket-server.md) · [Contents](./README.md) · [Differences from Cube PHP →](./33-differences-from-cube-php.md)

# Testing

`Cube.Testing` calls your routes without an HTTP server. Reference it from an xUnit v3 test project
that also references your application:

```sh
dotnet add Tests/Tests.csproj reference lib/cube/Cube.Testing/Cube.Testing.csproj App/App.csproj
```

```csharp
public sealed class ProductTests : CubeTestCase
{
    [Fact]
    public async Task AProductCanBeCreated()
    {
        var response = await PostJson("/products", new { name = "Desk" });

        response.AssertCreated().AssertJson(new { id = 1, name = "Desk" });
        AssertModelExists<Product>(new Dictionary<string, object?> { ["name"] = "Desk" });
    }
}
```

Each test runs in its own scope, where `Database.Instance` is a new in-memory SQLite database on
which every migration ran, and `Storage.Instance` a temporary directory. Both are dropped when the
test ends. The migrations run once per test run: each test gets a copy of the result. The
in-memory queue, cache and session drivers are new in each test too, so a rate limit or a queued
item does not leak into the next one.

A request goes through what `web:serve` does: the session, then the router, then the error
handling, so an unhandled exception answers a `500` instead of failing the test. The cookies a
response sets are sent with the next requests, so a test logs in and then calls a protected route.

| Member | Does |
|---|---|
| `Get()`, `Post()`, `Put()`, `Patch()`, `Delete()` | send query and form values, `Post()` uploads too |
| `GetJson()`, `PostJson()`, `PutJson()`, `PatchJson()`, `DeleteJson()` | send an object as a JSON body |
| `Send(Request)` | send any request |
| `MakeUpload(input, content or size)` | an `Upload` to post, deleted after the test |
| `MockHttp<TFetcher>(routes)` | answers the calls of an [`HttpFetcher`](./30-http-client.md#testing) with routes, without the network |
| `AssertModelExists<T>()`, `AssertModelMissing<T>()` | look for a row matching the conditions |
| `Cookies`, `Database`, `Storage` | what the test's requests use |
| `Migrations()`, `Router` | override them to test with other migrations or another router |

`ResponseAssert` gives `AssertStatus()`, the common statuses (`AssertOk()`, `AssertCreated()`,
`AssertNotFound()`, `AssertUnprocessableContent()`, ...), `AssertRedirect()`, `AssertHeader()`,
`AssertCookie()`, `AssertIsJson()`, `AssertJson()` and `AssertBodyContains()`, each returning the
assertion to chain. A wrong status fails with the body, which usually tells why. `Json()` and
`Json<T>()` read the body for finer checks.

[← Unix socket server](./31-unix-socket-server.md) · [Contents](./README.md) · [Differences from Cube PHP →](./33-differences-from-cube-php.md)
