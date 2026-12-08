[← Requests and validation](./11-requests-and-validation.md) · [Contents](./README.md) · [API documentation →](./13-api-documentation.md)

# Controllers and responses

`Response` has a named constructor per status code (`Ok`, `Created`, `NotFound`, `Conflict`...): a
string is sent as is, anything else as JSON. `Json(value, status)`, `Text` and `Html` set the
content type, redirects (`SeeOther("/products")`...) set `Location`. `WithHeaders`,
`WithDefaultHeaders`, `WithClientCaching(seconds)` and `WithCorsHeaders(request)` decorate one.

To abort from deep inside, throw a `ResponseException` holding the response: the router sends it
as is.

```csharp
throw new ResponseException($"Not enough stock for product {id}", Response.Conflict("Not enough stock"));
```

| The router answers | When |
|---|---|
| `404`, empty | no route matches the path |
| `405`, with an `Allow` header | the path matches, not the method |
| `204`, with CORS headers | an `OPTIONS` request no route answers |
| `500`, `Internal Server Error` | an exception escapes: logged, with its details in the body in debug only |

Every response carries `X-Content-Type-Options: nosniff` and the `securityHeaders` of
`RouterConfiguration`, unless it sets them itself. CORS headers answer an origin listed in
`CorsConfiguration` (or `CORS_ALLOWED_ORIGINS`), with `Vary: Origin`.

## Claiming a request

A `WebApi` listed in `RouterConfiguration.Apis` is asked before the routes: `Handle(request)`
answers a `Response`, `ClaimRoute(request)` picks a `Route`, and both run behind the common
middlewares. `Controller` is a `WebApi` that must declare routes. `Handle` receives the request
before its body is read: `await request.LoadBodyAsync()` before reading `Body`, `Post` or
`Uploads` there.

## Files

| Call | Does |
|---|---|
| `Response.File(path, status, attachmentFile?)` | sends a file, typed from its extension |
| `Response.Download(path, status, attachmentFile?)` | sends it as an attachment, named after the file unless given |
| `Response.Bytes(content, contentType?, attachmentFile?, status?)` | sends bytes built in memory (an archive, an image), as an attachment when named; `application/octet-stream` by default |
| `Route.File("/robots.txt", "Public/robots.txt")` | a `GET` route serving one file, `404` when it is missing |
| `new StaticServer("Public")` | a `WebApi` serving the files of a directory, `index.html` on `/` |
| `new AssetServer("/assets/{file}", ["Assets"])` | serves the first file whose path ends with the slug |

`StaticServer` refuses a path leaving its directory and, unless `secure: false`, any segment
starting with a dot except `.well-known`. `RegisterFallbackRoute(router)` serves `index.html` for
every other path, for a single-page application. Relative paths are read from the working
directory.

[← Requests and validation](./11-requests-and-validation.md) · [Contents](./README.md) · [API documentation →](./13-api-documentation.md)
