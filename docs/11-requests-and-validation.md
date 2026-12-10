[← Routing and middlewares](./10-routing-and-middlewares.md) · [Contents](./README.md) · [Controllers and responses →](./12-controllers-and-responses.md)

# Requests and validation

`Request` keeps the query string and the form values as sent, as strings: the rules of a request
read them as numbers, booleans or `null`. A JSON object body fills `Post`. A key sent
more than once, or ending in `[]` (`tag=lamp&tag[]=desk`), gives the list of its values under its name
without brackets (`tag`). A request class declares its rules

```csharp
public sealed class StoreProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price_dollar"] = Param.Float(nullable: true).Optional(),
        ["managers"] = Param.Array(Param.Object(new() { ["email"] = Param.Email() })),
    });
}

static Response Store(StoreProductRequest request)
{
    var name = request.Validated<string>("name");   // trimmed
    var price = request.Validated<double?>("price_dollar");   // null when it was not sent
    return Response.Created(request.Validated());
}
```

An invalid request answers `422` with errors keyed like the input: a list of messages per field, an
object per nested object, and the failing items of a list under their index
(`{"managers":{"1":{"email":["email must be an email"]}}}`). A message never repeats the value
received: it may be large, or a secret.

| Reader | Gives |
|---|---|
| `GetParam(name, default)` / `GetParams(keys)` | values of `All()` |
| `All()`, `Query`, `Post` | the query string merged with the body (the query string wins), or one bag |
| `Body`, `GetJson()`, `IsJson` | the raw body, the body decoded as JSON |
| `RawBody`, `Uploads` | the body bytes, the uploaded files |
| `LoadBodyAsync()`, `IsBodyLoaded` | reads the body of an HTTP request, see [Request body](#request-body) |
| `GetHeader(name)`, `Headers`, `Cookies`, `Ip`, `Method`, `Path` | the request line and its context |
| `Validate()`, `ValidateAsync()`, `IsValid()`, `Validated()`, `Validated<T>(key)`, `Only(keys)` | the validation, memoized |

`GetValidatedSource()` chooses what the rules see: `Merged` (default), `Body` (the body alone, a
JSON list included) or `RawBody` (the raw string).

### Query rules

`GetQueryRules()` validates the query string on its own, beside the body: use it when the rules
read the body only, or for a route documented with a body, where `GetRules()` describes that body.
Its errors join those of the body in the same `422`:

```csharp
public sealed class ImportProductsRequest : Request
{
    public override RequestSource GetValidatedSource() => RequestSource.Body;

    public override Rule GetRules() => Param.Array(Param.Integer());

    public override ObjectParam GetQueryRules() => Param.Object(new()
    {
        ["agency_id"] = Param.Integer(),
        ["dry_run"] = Param.Boolean().Default(false),
    });
}

static Response Import(ImportProductsRequest request)
{
    var agencyId = request.ValidatedQuery<long>("agency_id");   // POST /products/import?agency_id=12
    var ids = request.Validated();                              // the body, [1, 2]
    ...
}
```

`ValidateQuery()`, `ValidateQueryAsync()` and `ValidatedQuery(key)` read that validation;
`IsValid()` and `AssertValid()` check both.

| Rule | Accepts |
|---|---|
| `Param.String(trim, nullable)` | any scalar, as a trimmed string |
| `Param.Integer()`, `Param.Float()` | a number or a numeric string, as `long` or `double` |
| `Param.Boolean()` | `true`, `"on"`, `"true"`, `"yes"`, `"1"` as `true`; `false`, `"off"`, `"false"`, `"no"`, `"0"` as `false` (any case); refuses any other value |
| `Param.Email()`, `Uuid()`, `Date()`, `Datetime(addTimeIfMissing)` | a string in that format, kept as is |
| `Param.Url(nullable, schemes)` | an `http` or `https` URL of at most 2048 characters, or one without a scheme (`example.org/page`), kept as is; `schemes: ["ftp"]` replaces the accepted schemes |
| `Param.Object(rules)`, `Param.Array(rule)`, `Param.AnyKeyObject(rule)` | an object, a list, a map with unknown keys |

A rule is required unless `.Optional()`, and refuses `null` unless `nullable`. Rules chain
`.Default(value)`, `.InArray(...)`, `.IsBetween(min, max)`, `.WithCondition(check, "{key} must be even")`,
`.WithValueCondition(...)` (lets `null` through) and `.WithTransformer(...)`. Objects add `With`,
`Without`, `WithOptionalKeys` and `WithRequiredKeys`, lists `MinSize`, `MaxSize` and `Size`.
In a message, `{key}` names the field. `{value}` repeats the value received: keep it out of the
messages of a field that may be large or secret.

An HTML form only sends strings. A checked checkbox sends `on` and an unchecked one sends nothing,
so give its rule a default. `Integer`, `Float`, `Boolean`, `Uuid`, `Date` and `Datetime` read the
word `"null"` (any case) as `null`; `Param.String()` keeps it as the text `"null"`:

```csharp
public sealed class SubscribeRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["newsletter"] = Param.Boolean().Default(false),                // checkbox: "on", or absent
        ["referrer_id"] = Param.Integer(nullable: true).Optional(),     // hidden input: "12" or "null"
    });
}
```

A route validates its request with `ValidateAsync()`, so `Param.Model()` and `Param.Exists()` read
the database without holding a thread; `Validate()` runs the same rules synchronously. A step of
your own reaching I/O takes both paths, the way the framework's do:

```csharp
Param.String().WithStep(ValidationStep.Checker(
    async (value, async) => async ? await Coupons.ExistsAsync(value) : Coupons.Exists(value),
    "{key} must be a known coupon"));
```

## Request body

cube-cs reads the body of an HTTP request only once a route matches, just before its middlewares
run: a request that ends in `404` never pays for its body. A body larger than
`RouterConfiguration.MaxBodySize` answers `413`, before the handler runs:

```csharp
new RouterConfiguration(maxBodySize: 50 * 1024 * 1024);   // 4 MiB by default, uploads included
```

A body cube-cs cannot read answers `400`, before the handler runs as well: a multipart form with no
boundary or a truncated part, a form over the ASP.NET Core form limits (1024 values, 2048-byte
keys...), or a request whose content ends before its announced length.

Reading `Body`, `RawBody`, `Post` or `Uploads` before that throws; `await request.LoadBodyAsync()`
reads it, and `IsBodyLoaded` tells whether it is read. A `Request` you build yourself, in a test,
holds its body already.

## Uploads

A multipart form gives its files as `Upload`s, written to temporary files that are deleted when the
request ends, unless `Move()` took them:

```csharp
public sealed class StoreInvoiceRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["reference"] = Param.String(),
        ["scan"] = new UploadRule().WithMaxSize(2 * Upload.MB).WithMimeType("application/pdf"),
        ["attachments"] = Param.Array(new UploadRule()).Optional(),   // "attachments[]" inputs
    });
}

var path = request.Validated<Upload>("scan")!.Move("Invoices", $"{reference}.pdf");   // Storage/Invoices, null on failure, logged
```

`GetUpload(name)` and `GetUploads(name)` read them without validation. `UploadRule.FromBase64()`
reads a base64 string or a data URI, whose declared type must match the content, and
`UploadRule.FromRawBody()` reads the whole body of a request validating `RequestSource.RawBody`,
bytes untouched. `WithMimeType()` checks the type found in the content, from its first bytes:
images, PDF, ZIP, gzip, MP3, Ogg, FLAC, MP4, and text.

## Large uploads

A file larger than `MaxBodySize` is sent in chunks. `LargeUploadManager` opens a transfer with an
unguessable token, stores each chunk as it arrives, and assembles them into one `Upload` when the
client says how many it sent. cube-cs declares no route for it: your controller does.

```csharp
public sealed class FinishTrackUploadRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["chunks"] = Param.Integer().IsBetween(1L, 10_000L),
        ["filename"] = Param.String(),
    });
}

public sealed class TrackUploadController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(
        Route.Post("/track-uploads", Start),
        Route.Put("/track-uploads/{token}/{int:chunk}", AddChunk),
        Route.Post("/track-uploads/{token}/finish", Finish));

    static object Start(Request request, LargeUploadManager uploads) => new { token = uploads.Start().Token };

    // The chunk is the raw body, sent as application/octet-stream
    static async Task<Response> AddChunk(Request request, string token, int chunk, LargeUploadManager uploads)
    {
        if (uploads.Find(token) is not { } upload)
            return Response.NotFound("Unknown upload");

        return await upload.AddChunkAsync(chunk, request.RawBody) switch
        {
            LargeUploadStatus.Ok => Response.NoContent(),
            LargeUploadStatus.TooLarge => Response.ContentTooLarge("The track is too large"),
            _ => Response.UnprocessableContent("Invalid chunk"),
        };
    }

    static async Task<Response> Finish(FinishTrackUploadRequest request, string token, LargeUploadManager uploads)
    {
        if (uploads.Find(token) is not { } upload)
            return Response.NotFound("Unknown upload");

        var result = await upload.FinishAsync((int)request.Validated<long>("chunks"), request.Validated<string>("filename")!);
        if (result.Upload is not { } track)
            return Response.UnprocessableContent(result.Status.ToString());

        return Response.Created(new { path = track.Move("Tracks") });   // Storage/Tracks, like any upload
    }
}
```

The client cuts the file into chunks smaller than `MaxBodySize` and numbers them from `0`. The
index decides the order, not the arrival, so chunks may be sent in parallel, and a chunk sent again
replaces the first one: a failed chunk is retried without starting over.

| Member | Does |
|---|---|
| `LargeUploadManager.Start()` | opens a transfer, `Token` to give to the client |
| `Find(token)` | the transfer, or `null` for an unknown, malformed or expired token |
| `AddChunkAsync(index, content)` | stores a chunk: `Ok`, `InvalidChunk` (index outside `0` to `MaxChunks - 1`) or `TooLarge` (the chunks would exceed `MaxSize`), nothing written then |
| `FinishAsync(chunkCount, filename)` | assembles chunks `0` to `chunkCount - 1` into an `Upload` and removes the transfer, or answers `MissingChunks`, `InvalidChunk` or `TooLarge` without an upload |
| `Size`, `Delete()` | the bytes received so far; abandons the transfer |
| `DeleteExpired()` | removes the expired transfers, answers how many |

The assembled `Upload` is named after `filename` (without its directories) and deleted when the
request ends unless `Move()` took it, as a form upload. Its `Type` comes from its first bytes when
they are a known signature (image, PDF, ZIP, gzip, MP3, Ogg, FLAC, MP4), otherwise from the extension of
`filename`: a `.csv` is `text/csv`, a `.wav` is `audio/wav`. A finish sent twice at once assembles
two separate files, so neither loses its upload. Its chunks live in
`Storage/LargeUploads/<token>`, readable by the application's user only. A transfer expires when no
chunk arrived for its `Lifetime`: `Start()` deletes the expired ones, and a
[schedule](./27-schedules.md) calling `DeleteExpired()` cleans up when uploads are rare.
`FinishAsync()` checks the size again: chunks sent in parallel may each pass `MaxSize` on their
own.

```csharp
new LargeUploadManagerConfiguration(
    storageName: "LargeUploads",          // the Storage child holding the transfers
    maxSize: 2 * Upload.GB,               // 1 GiB by default
    maxChunks: 10_000,                    // indexes 0 to 9999
    lifetime: TimeSpan.FromHours(6));     // a day by default
```

[← Routing and middlewares](./10-routing-and-middlewares.md) · [Contents](./README.md) · [Controllers and responses →](./12-controllers-and-responses.md)
