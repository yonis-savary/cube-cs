[← Controllers and responses](./12-controllers-and-responses.md) · [Contents](./README.md) · [Database and queries →](./14-database-and-queries.md)

# API documentation

`make:openapi` writes an OpenAPI 3.1 document describing every route, to `Storage/openapi.json`
unless `OpenApiConfiguration(outputFile, title, version, securityScheme)` says otherwise. It reads
what the router already knows:

| From | Gives |
|---|---|
| a typed slug `{int:id}` | its schema, a custom pattern for a regex |
| an untyped slug | the schema of the callback parameter receiving it, the primary key for a model |
| the rules of the `Request` subclass | the JSON body of a `POST`, `PUT` or `PATCH` route, the query parameters otherwise, and a `422` |
| its `GetQueryRules()` | query parameters, on any route |
| a model slug | a `404` |
| the return type | `void` or `Task`: `204`; a model: its schema, plus `204` when nullable; another type: its schema by reflection; `Response` or `object`: nothing |
| response attributes | of the middlewares, then the class, then the method, a later one replacing the same status; on one method or class, only resource responses with a `Key` share a status |

Attributes describe what the code cannot say:

```csharp
[Endpoint("Store a product", OperationId = "storeProduct")]
[ModelResponse(typeof(Product), Status = StatusCode.Created, With = ["agency"])]
public Response Store(StoreProductRequest request) => ...;

[ResourceResponse(typeof(ProductResource), IsArray = true)]
public Response List(Request request) => ...;

// {"webhook": <WebhookResource>, "secret": "whsec_abcdef"}
[ResourceResponse(typeof(WebhookResource), Key = "webhook", Json = """{"secret": "whsec_abcdef"}""", Status = StatusCode.Created)]
public Response CreateWebhook(Request request) => ...;

// {"track": <TrackResource>, "album": <AlbumResource>}
[ResourceResponse(typeof(TrackResource), Key = "track")]
[ResourceResponse(typeof(AlbumResource), Key = "album")]
public Response ShowTrack(Request request, Track track) => ...;

[RawBody("text/csv")]
[RawResponse(Status = StatusCode.Unauthorized, Json = """{"error": "expired"}""")]
public Response Import(Request request) => ...;
```

| Attribute | Does |
|---|---|
| `Endpoint(summary)` | the summary, `Description` and `OperationId` (camelCase of the summary by default) |
| `Hidden` | leaves the method or class out |
| `ModelResponse(type)` | a model, `IsArray`, with the relations of `With` loaded and typed at every level (`"agency.products"`) |
| `ResourceResponse(type)` | a resource, its schema and example made from the factory's model; with `Key`, the resource sits under that key, beside the values of `Json` and the other resources of the same `Status` |
| `ObjectResponse(type)` | any type, described by reflection |
| `RawResponse` | a JSON example (`Json` or `File`), or a binary body for another `MimeType` |
| `NoContentResponse(description)` | a `204` |
| `RawBody(mimeType)` | a binary request body |
| `QueryParameter(name, type)` | a query parameter, `Required` and `Description`, for a route without query rules to read; documented only, not validated |
| `NullableKeys(...)`, `OptionalKeys(...)`, `MapKeys(...)` | on a resource: keys its example does not show as nullable, optional or a map, `*` for array items and map values (`lines.*.note`) |

### Nullable, optional and map keys

Every key of an example is required, at every level, and typed from its value. What an example
cannot show is declared: on a resource with the attributes above, and for the `Json` of a
`RawResponse` or a `ResourceResponse` with their `NullableKeys`, `OptionalKeys` and `MapKeys`
properties. Give a nullable key a non-null value in the example, so that its type is known:

```csharp
// {"scores": {"alice": {"points": 3, "badge": null}}, "cursor": "c_42"}
[RawResponse(
    Json = """{"scores": {"alice": {"points": 3, "badge": "gold"}}, "cursor": "c_42"}""",
    MapKeys = ["scores"],                       // any player name, each value like alice's
    NullableKeys = ["scores.*.badge", "cursor"],
    OptionalKeys = ["cursor"])]
public Response Leaderboard(Request request) => ...;
```

A map is described by its first value, as `additionalProperties`. A declared key the example does
not hold, or a map key that is not an object, stops the generation.

A relation in a model schema is an array of its model for a `HasMany`, and its model or `null` for
a `HasOne`, unless its key is a non-null column with a foreign key to the target (`.NotNull().References<Product>("id")`):
that relation is never `null` once loaded.

A resource, a `RawResponse` or the `Json` of a `ResourceResponse` is described from its example: a
string written as an RFC 3339 date-time, as `DateTimeConfiguration` outputs dates by default, gets
`"format": "date-time"`. A key of a resource fed by a nullable column is nullable without
`NullableKeys`: cube-cs makes a second example with every nullable column of the model and of its
loaded relations set to `null`, and every key that turns `null` there is nullable. A `ToOutput()`
that throws on that second example, such as one reading `product.Price!.Value`, keeps the types of
the first. A declared key under a value the example leaves `null`, such as a relation the response
does not load, is not checked. Each model reached gets a component schema, with an example from its factory. Routes without
methods, `[Hidden]` routes, `Route.File()` and lambdas without `[Endpoint]` are left out and
listed in the command output. A method serving several operations, such as one route answering both `GET` and
`POST`, suffixes its `operationId` with each HTTP method (`callHookGet`, `callHookPost`). Two other operations with
the same `operationId` stop the generation.
`new BearerToken()` or `new ApiToken(headerName)` as `securityScheme` declares the authentication.

## TypeScript types

`models:to-types` writes a TypeScript type per model to `Storage/cube-types.ts`, or to the file of
`ToTypesConfiguration(outputFile)`:

```ts
export type Product = {
    id: number
    name: string
    price?: string
    release_date?: string
    agency_id?: number
    agency?: Agency
}
export type Products = Array<Product>
```

Decimals and dates are strings, as in the JSON Cube writes. A nullable field and a `HasMany` are
optional, a `HasOne` is optional when its key is nullable.

[← Controllers and responses](./12-controllers-and-responses.md) · [Contents](./README.md) · [Database and queries →](./14-database-and-queries.md)
