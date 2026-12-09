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
images, PDF, ZIP, gzip, MP3, Ogg, MP4, and text.

[← Routing and middlewares](./10-routing-and-middlewares.md) · [Contents](./README.md) · [Controllers and responses →](./12-controllers-and-responses.md)
