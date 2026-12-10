[← Requests and validation](./11-requests-and-validation.md) · [Contents](./README.md) · [API documentation →](./13-api-documentation.md)

# Controllers and responses

`Response` has a named constructor per status code (`Ok`, `Created`, `NotFound`, `Conflict`...): a
string is sent as is, anything else as JSON. `Json(value, status)`, `Text` and `Html` set the
content type, redirects (`SeeOther("/products")`...) set `Location`. `WithHeaders`,
`WithDefaultHeaders`, `WithClientCaching(seconds)` and `WithCorsHeaders(request)` decorate one.
A `204` or `304` response (`NoContent()`, `NotModified()`) is sent without body, whatever it
holds, as HTTP requires.

To abort from deep inside, throw a `ResponseException` holding the response: the router sends it
as is.

```csharp
throw new ResponseException($"Not enough stock for product {id}", Response.Conflict("Not enough stock"));
```

| The router answers | When |
|---|---|
| `404`, empty | no route matches the path, whatever the method, `OPTIONS` included |
| `405`, with an `Allow` header | the path matches, not the method |
| `204`, with CORS headers and an `Allow` header | an `OPTIONS` request no route answers, on a path routes match |
| `500`, `Internal Server Error` | an exception escapes: logged, with its details in the body in debug only |

Every response carries `X-Content-Type-Options: nosniff` and the `securityHeaders` of
`RouterConfiguration`, unless it sets them itself. CORS headers answer an origin listed in
`CorsConfiguration` (or `CORS_ALLOWED_ORIGINS`), with `Vary: Origin`.

## Claiming a request

A `WebApi` listed in `RouterConfiguration.Apis` is asked before the routes: `Handle(request)`
answers a `Response`, or `null` to let the request go on, and `ClaimRoute(request)` picks a
`Route`, which runs behind the common middlewares. `Controller` is a `WebApi` that must declare
routes. `Handle` receives the request before its body is read: `await request.LoadBodyAsync()`
before reading `Body`, `Post` or `Uploads` there.

`Handle` runs without the common middlewares, unless `UseCommonMiddlewares()` answers `true`: they
then run before it and can refuse the request, so an API with side effects, such as a webhook
receiver, does nothing for a request your authentication middleware refuses:

```csharp
public sealed class PaymentWebhookApi : WebApi
{
    public override bool UseCommonMiddlewares() => true;

    public override async Task<Response?> Handle(Request request)
    {
        if (request.Path != "/webhooks/payment")
            return null;

        await request.LoadBodyAsync();
        PaymentEvents.Record(request.Body);
        return Response.NoContent();
    }
}
```

With `true`, the common middlewares run for every request the API is asked about, including those
it answers `null` to: a middleware that refuses them refuses them before the routes see them.

## Files

| Call | Does |
|---|---|
| `Response.File(path, status, attachmentFile?)` | sends a file, typed from its extension |
| `Response.Download(path, status, attachmentFile?)` | sends it as an attachment, named after the file unless given |
| `Response.Bytes(content, contentType?, attachmentFile?, status?)` | sends bytes built in memory (an archive, an image), as an attachment when named; `application/octet-stream` by default |
| `Route.File("/robots.txt", "Public/robots.txt")` | a `GET` route serving one file, `404` when it is missing |
| `new StaticServer("Public")` | a `WebApi` serving the files of a directory on `GET` and `HEAD`, `index.html` on `/` |
| `new AssetServer("/assets/{file}", ["Assets"])` | serves the first file whose path ends with the slug |

`StaticServer` refuses a path leaving its directory and, unless `secure: false`, any segment
starting with a dot except `.well-known`. Any other method passes the request on to the routes.
`RegisterFallbackRoute(router)` serves `index.html` for every other path, for a single-page
application. Relative paths are read from the working directory.

### Partial content

Every file response answers HTTP ranges, so an `<audio>` or `<video>` element can seek into a large
file and a download can resume: a route returning `Response.File(path)` needs nothing more. A file
response carries `Accept-Ranges: bytes`, a `Last-Modified` date and an `ETag` built from the date
and size of the file, and the router answers a `Range` header on a `GET`:

| Request | Answer |
|---|---|
| `Range: bytes=0-499`, `bytes=500-`, `bytes=-500` | `206`, `Content-Range: bytes 0-499/1234`, only that slice read from disk |
| a range starting past the end, `bytes=-0`, any range of an empty file | `416`, `Content-Range: bytes */1234`, no body |
| several ranges (`bytes=0-1,5-6`), a malformed header, another unit | the header is ignored: `200`, the whole file |
| `If-Range` with the current `ETag` or `Last-Modified` | the range is answered |
| `If-Range` with another validator, or a weak `ETag` | `200`, the whole file, as the client's copy is outdated |

A `HEAD`, another method, or a file response with another status than `200` ignores `Range`.
Multipart answers (`multipart/byteranges`) are not supported. `ETag` and `Last-Modified` only serve
`If-Range`: `If-None-Match` and `If-Modified-Since` are not answered with a `304`. A header of the
same name set with `WithHeaders()` replaces them, and `If-Range` is compared to yours.

[← Requests and validation](./11-requests-and-validation.md) · [Contents](./README.md) · [API documentation →](./13-api-documentation.md)
