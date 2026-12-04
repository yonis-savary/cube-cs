# cube-cs

cube-cs is a C# port of [Cube](https://github.com/yonis-savary/cube), a back-end-only web framework.
It keeps Cube's philosophy: registration derived from the code, typed configuration, full IDE
support without magic, and short readable code. It targets .NET 10.

The project is at the proof-of-concept stage: the kernel, HTTP, data, generation and migrations, the
CLI, security, storage, queues, scheduling, websockets and the descriptor projections (OpenAPI,
TypeScript types, DTOs) are done. [ROADMAP.md](./ROADMAP.md) lists what is left to build.

## Requirements

Docker is enough: the Makefile runs the .NET 10 SDK in a container. With a local SDK, pass
`DOTNET=dotnet` to any target, and `DOTNET_WITH_SERVICES="env CUBE_TEST_DATABASES=1 dotnet"` to
`make test`.

```sh
make build                  # build the solution
make test                   # start MySQL, Postgres and Redis (compose.yml), then run the whole test suite
make test-unit              # run without the services: the MySQL, Postgres and Redis cases are skipped
make test filter=Injector   # run the test classes whose name contains "Injector"
make test DOTNET=dotnet     # use a local SDK instead of Docker
make test-install           # build an application outside the solution, migrate it, generate its models and serve it
make services-down          # stop the test services
make clean                  # remove bin/ and obj/
```

The test services listen on `127.0.0.1:9911` (MySQL), `127.0.0.1:9912` (Postgres), both on tmpfs,
and `127.0.0.1:9913` (Redis). Override them with `CUBE_TEST_MYSQL_PORT`, `CUBE_TEST_POSTGRES_PORT`,
`CUBE_TEST_REDIS_PORT` and `CUBE_TEST_DATABASE_PASSWORD` (`root`).

## Using it in an application

While cube-cs is a POC, your application embeds it as a git submodule and builds it with your code:

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
```

A Docker build then needs the submodule in its context: run `git submodule update --init` before
`docker build`, and check out submodules in your CI.

One binary serves the web and runs the commands. Here is the whole `Program.cs`:

```csharp
return Cube.Cli.CommandLine.Run(args);
```

```sh
./App                                   # serves the application, as web:serve does
dotnet run -- cube:help                 # lists the commands
dotnet run -- migrate                   # runs a command
```

## What step 1 provides

### Components and scopes

A component is a service with an ambient instance, the C# counterpart of Cube's `Component` trait.
Here is one

```csharp
public sealed class CartService(PriceCache prices) : Component<CartService>
{
    public decimal Total(IEnumerable<string> skus) => skus.Sum(prices.PriceOf);
}

var total = CartService.Instance.Total(["SKU-1", "SKU-2"]);   // built once per scope, dependencies injected
```

Cube PHP starts from scratch on every request. A .NET process lives on and serves requests
concurrently, so every instance belongs to a **scope**:

| Component | Instance |
|---|---|
| `Component<T>` | one per scope: each request gets its own |
| `[Shared] Component<T>` | one for the whole process |

```csharp
[Shared]
public sealed class PriceCache : Component<PriceCache>   // shared by concurrent requests: keep it thread-safe
{
    readonly ConcurrentDictionary<string, decimal> prices = new();

    public decimal PriceOf(string sku) => prices.GetValueOrDefault(sku);
}

await Scope.RunAsync(async () =>
{
    var cart = CartService.Instance;   // this scope's own instance, kept across awaits
    await Task.Delay(10);
    Debug.Assert(cart == CartService.Instance);
});
```

Outside any `Scope.Run`, the current scope is `Scope.Application`. An instance built there, at
startup or in a CLI command, is never seen by request scopes.

To swap an instance, in a test for example, use `WithInstance`. The replacement only lives for the
callback, so tests running in parallel do not see each other's

```csharp
var prices = new PriceCache();
var total = PriceCache.WithInstance(prices, () => CartService.Instance.Total(["SKU-1"]));
var again = prices.AsGlobalInstance(() => CartService.Instance.Total(["SKU-1"]));   // the same, from the instance
```

A component that needs a specific default instance implements `IHasDefaultInstance<T>`; otherwise
the `Injector` builds it

```csharp
[Shared]
public sealed class Clock(TimeProvider time) : Component<Clock>, IHasDefaultInstance<Clock>
{
    public static Clock GetDefaultInstance() => new(TimeProvider.System);

    public DateTimeOffset Now() => time.GetUtcNow();
}
```

### Dependency injection

`Injector` builds a class by resolving each constructor parameter, in this order:

| Step | Gives |
|---|---|
| a value provided to the injector | that value |
| a value provided in the current scope (`Scope.Current.Provide(...)`) | that value |
| a component | its ambient instance |
| a configuration element | the element, resolved from the configuration |
| any other class with a public constructor | a new instance, built the same way |
| a parameter with a default value | the default |
| otherwise | an `InvalidOperationException` naming the parameter and its type |

An optional class parameter (`PriceCache? prices = null`) is still built: only a parameter the
injector cannot resolve takes its default. When a class has several constructors, the one with the
most parameters wins, so prefer a single constructor with optional parameters.

Here is how to provide values

```csharp
Injector.Instance
    .Provide(new HttpClient())                                    // a value
    .ProvideFactory(caller => new ReportTitle(caller?.Name))      // built for the requesting class
    .Provide<IPaymentGateway, StripeGateway>();                   // an implementation for an interface

var checkout = Injector.Instance.Instanciate<Checkout>();
var sameWay = Inject<Checkout>();                                 // the same, from InjectorHelpers
```

A `params` parameter receives every class extending, or implementing, its element type, unless
`ProvideVariadic<T>()` gives the list

```csharp
public sealed class Pricing(params IPriceRule[] rules) { ... }   // every IPriceRule found
```

`GetDependencies(method, initialValues)` resolves a method's parameters the same way, after the
values you give by position. The router uses it to call route callbacks.

### Discovery

`Autoloader` scans Cube's assembly, the entry assembly and every assembly referencing Cube, once,
the first time it is asked

```csharp
Autoloader.ClassesThatExtends<ConfigurationSource>();
Autoloader.ClassesThatImplements(typeof(IHasDefaultInstance<>));   // generic definitions work too
```

Adding a class is enough to register it: nothing is listed twice.

### Configuration

A configuration element is a typed class with defaults

```csharp
public sealed class MailConfiguration(string host = "localhost", int port = 25)
    : ConfigurationElement<MailConfiguration>
{
    public string Host { get; } = host;
    public int Port { get; } = port;
}
```

Your application declares its elements in one class extending `ConfigurationSource`, the
counterpart of `cube.php`. Cube finds it by itself

```csharp
public sealed class CubeConfiguration : ConfigurationSource
{
    public override IEnumerable<ConfigurationElement> GetElements()
    {
        yield return new MailConfiguration(Env("MAIL_HOST") ?? "localhost", 587);
    }
}
```

Each subsystem then reads its element with `Resolve()`

```csharp
var mail = MailConfiguration.Resolve();
```

| Step | `Resolve()` returns |
|---|---|
| the element is in the configuration | that element |
| a default is passed: `Resolve(@default: new MailConfiguration("mail.local"))` | the given default |
| otherwise | the element built with its constructor defaults, or an exception when it has required options |

A configuration keeps one element per class, and the last one added wins. Exactly one
`ConfigurationSource` may exist: to split your configuration, have the source return the elements of
plain classes that do not extend it.

### Environment

`AppEnvironment` holds the process environment variables, overridden by the `.env` file of the
working directory. It reads the file the way Cube PHP does:

- `KEY=value` lines and `#` comments;
- quotes removed, and a quoted value kept as written;
- `true`, `on` and `yes` read as `"1"`, and `false`, `off`, `no`, `none` and `null` read as `""`;
- a missing file is ignored, and an invalid line throws a `FormatException` with its number.

Import the helpers once in your application to call them like Cube's global functions

```csharp
global using static Cube.Helpers.EnvironmentHelpers;
global using static Cube.Helpers.InjectorHelpers;
```

| Helper | Returns |
|---|---|
| `Env(key, default)` | the value of `key`, or `default` |
| `EnvironmentName()` | `env`, or else `environment` |
| `IsProduction()` | whether the environment name starts with `prod` |
| `IsDebug()` | whether the environment name is `debug`, `dev`, `development`, `local`, `test` or `testing` |
| `AppKey(key)` | the given key or `APP_KEY`, once checked to hold at least 32 bytes |
| `Inject<T>(arguments)` | `Injector.Instance.Instanciate<T>(arguments)` |

Inside a `Cube.*` namespace, `Env` names the `Cube.Env` namespace first: call
`EnvironmentHelpers.Env(...)` there.

## What step 2 provides

### Serving HTTP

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

### Unix socket server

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

### Routes

| Factory | Accepted methods |
|---|---|
| `Route.Get`, `Post`, `Put`, `Patch`, `Delete`, `Options` | that method |
| `Route.Any` | any method |
| `new Route(path, callback, ["PUT", "PATCH"])` | the methods listed, an empty list meaning any |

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

Slug values are URL-decoded. `request.SlugValues` holds them raw, and `route.BuildPath(1, 2)`
rebuilds a path from a route.

### Callback parameters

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

### Groups and middlewares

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

### Requests and validation

`Request` normalizes the input once: `"true"`/`"on"`, `"false"`/`"off"` and `"null"` (any case) in
the query string and in a form become real values, and a JSON object body fills `Post`. A request
class declares its rules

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
(`{"managers":{"1":{"email":["email must be an email, got bad"]}}}`).

| Reader | Gives |
|---|---|
| `GetParam(name, default)` / `GetParams(keys)` | values of `All()` |
| `All()`, `Query`, `Post` | the query string merged with the body (the query string wins), or one bag |
| `Body`, `GetJson()`, `IsJson` | the raw body, the body decoded as JSON |
| `GetHeader(name)`, `Headers`, `Cookies`, `Ip`, `Method`, `Path` | the request line and its context |
| `Validate()`, `ValidateAsync()`, `IsValid()`, `Validated()`, `Validated<T>(key)`, `Only(keys)` | the validation, memoized |

`GetValidatedSource()` chooses what the rules see: `Merged` (default), `Body` (the body alone, a
JSON list included) or `RawBody` (the raw string).

| Rule | Accepts |
|---|---|
| `Param.String(trim, nullable)` | any scalar, as a trimmed string |
| `Param.Integer()`, `Param.Float()` | a number or a numeric string, as `long` or `double` |
| `Param.Boolean()` | any scalar: `true`, `"on"`, `"true"`, `"yes"`, `"1"` are `true` |
| `Param.Email()`, `Url()`, `Uuid()`, `Date()`, `Datetime(addTimeIfMissing)` | a string in that format, kept as is |
| `Param.Object(rules)`, `Param.Array(rule)`, `Param.AnyKeyObject(rule)` | an object, a list, a map with unknown keys |

A rule is required unless `.Optional()`, and refuses `null` unless `nullable`. Rules chain
`.Default(value)`, `.InArray(...)`, `.IsBetween(min, max)`, `.WithCondition(check, "{key} must be even, got {value}")`,
`.WithValueCondition(...)` (lets `null` through) and `.WithTransformer(...)`. Objects add `With`,
`Without`, `WithOptionalKeys` and `WithRequiredKeys`, lists `MinSize`, `MaxSize` and `Size`.

A route validates its request with `ValidateAsync()`, so `Param.Model()` and `Param.Exists()` read
the database without holding a thread; `Validate()` runs the same rules synchronously. A step of
your own reaching I/O takes both paths, the way the framework's do:

```csharp
Param.String().WithStep(ValidationStep.Checker(
    async (value, async) => async ? await Coupons.ExistsAsync(value) : Coupons.Exists(value),
    "{key} must be a known coupon, got {value}"));
```

### Responses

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

### Claiming a request

A `WebApi` listed in `RouterConfiguration.Apis` is asked before the routes: `Handle(request)`
answers a `Response`, `ClaimRoute(request)` picks a `Route`, and both run behind the common
middlewares. `Controller` is a `WebApi` that must declare routes.

### Configuration

| Element | Options |
|---|---|
| `RouterConfiguration` | `loadControllers` (true), `apis`, `commonMiddlewares`, `commonPrefix` ("/"), `securityHeaders` |
| `CorsConfiguration` | `allowedOrigins` (`CORS_ALLOWED_ORIGINS`), `allowHeaders`, `allowCredentials`, `maxAge` (86400) |
| `LoggingConfiguration` | `factory`: an `ILoggerFactory`, a single-line console by default, ASP.NET below warning filtered out |

### Logging

`Logger` is a shared component implementing `ILogger`. Inject it, or reach it with
`Logger.Instance`

```csharp
Logger.Instance.LogInformation("Order {Order} paid by {Customer}", order.Id, customer.Email);
var payments = Logger.Instance.For<PaymentService>();   // an ILogger<PaymentService>
```

The factory comes from `LoggingConfiguration`, so you plug any `Microsoft.Extensions.Logging`
provider there: `new LoggingConfiguration(LoggerFactory.Create(builder => builder.AddJsonConsole()))`.

## What step 3 provides

### Collections

`Bunch<T>` is an immutable, typed collection with Cube's vocabulary over LINQ. Every step returns a
new `Bunch`, and it is an `IReadOnlyList<T>`, so it serializes as a JSON array.

```csharp
var total = Bunch.Wrap(order.Lines)
    .Filter(line => !line.IsGift)
    .Map(line => line.Price * line.Quantity)
    .Reduce((sum, price) => sum + price, 0m);

var byCity = Bunch.Wrap(agencies).GroupBy(agency => agency.City ?? "");   // Dictionary<string, Bunch<Agency>>
var rules = Bunch.FromImplements<IPriceRule>();                            // every class implementing it, built with its dependencies
```

### Database

`Database` is a shared component. Its default instance reads `DatabaseConfiguration`:

```csharp
new DatabaseConfiguration(DatabaseDrivers.Postgres, "shop", "db.internal", 5432, "shop", Env("DB_PASSWORD"));
new DatabaseConfiguration(DatabaseDrivers.Sqlite, "Storage/shop.sqlite");   // relative to the working directory
new DatabaseConfiguration(DatabaseDrivers.Sqlite, null);                    // in memory, for as long as the Database lives
```

Raw SQL takes `{}` placeholders, which become **bound parameters**, never interpolated text. A list
becomes `(@p0, @p1, ...)`:

```csharp
var database = Database.Instance;

database.Exec("UPDATE product SET price = {} WHERE id = {}", 12.5m, 4);
var rows = database.Query("SELECT * FROM product WHERE agency_id IN {}", [agencyIds]);   // wrap a single list in [ ]
var count = database.Scalar("SELECT COUNT(*) FROM product");
```

A placeholder inside quotes is refused, as the value would not be bound. Without values, the SQL
runs as it is, so `'{}'` in a literal is safe. `HasTable()`, `MissingTable()` and `HasField()`
read the engine's catalog.

### Transactions

```csharp
var order = database.Transaction(transaction =>
{
    var saved = Order.InsertRow(data, transaction);
    stock.Decrement(saved, transaction);
    return saved;                       // committed when the callback returns, rolled back if it throws
});

var result = database.SafeTransaction(transaction => Charge(customer, transaction));
if (!result.IsSuccessful)
    Logger.Instance.LogWarning(result.Exception, "Charge failed");
```

A transaction nested in another becomes a savepoint: it rolls back alone. The transaction belongs
to the async flow that opened it: a concurrent request on the same `Database` does not see it,
and a task started inside the callback shares it. `DryRun(() => ...)` runs a callback without
writing anything. `WithConnection(database => ...)` runs a callback on a single connection, for a
setting that holds per connection (`PRAGMA foreign_keys`, `SET FOREIGN_KEY_CHECKS`): a transaction
opened inside it uses that connection.

### Queries

`Query` is an intermediate representation, rendered by the builder of the connection's engine.
Values are always bound; tables, columns, operators and join types are validated.

```csharp
var cheap = Product.Select()
    .Where("price", 20, "<")
    .WhereGroup(group => group.Where("agency_id", null).Or().Where("in_stock", true))
    .Where("name", $"%{Query.EscapeLike(search)}%", "LIKE")
    .Order("name", "ASC")
    .WithLimit(20, 40)
    .Fetch();

Query.Update("product").Set("in_stock", false).Where("id", soldOut).Execute();   // soldOut is a list: IN (...)
var total = Product.Select().Where("agency_id", 2).Count();
```

| Call | Renders |
|---|---|
| `Where(field, list)` | `IN (...)`, `<>` gives `NOT IN`; an empty list gives `1=0` (`1=1` for `NOT IN`) |
| `Where(field, null)` | `IS NULL`, `<>` gives `IS NOT NULL` |
| `Where(field, query, "IN")` | a subquery; on MySQL, one reading the written table goes through a derived table |
| `"LIKE"` operators | always declare `ESCAPE '\'`, to pair with `Query.EscapeLike()` |
| `WithLimit(offset: 10)` | the unbounded limit of the engine: `-1`, `ALL`, `18446744073709551615` |
| `Delete(...).WithLimit(n)` | goes through `rowid` (SQLite) or `ctid` (Postgres), which have no `DELETE ... LIMIT` |

`Fetch()`, `First()`, `ToBunch()` and `Chunk()` read a select; `Execute()` runs a write and
answers the number of rows written. `Query.Select("table")` reads `Row` models, which accept any
column.

### Models

A model is a descriptor: its table, its primary key and its fields, as static members. Properties
read and write `Data` through `Get<T>()` and `Set()`, which converts the value to the field's type.

```csharp
public sealed partial class Product : Model<Product>, IModelDescriptor
{
    public static string Table => "product";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.Decimal("price", 10, 2),
        ModelField.Boolean("in_stock").NotNull().Default(true),
        ModelField.Datetime("created_at"),
        ModelField.Integer("agency_id").References<Agency>("id"));

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public decimal? Price { get => Get<decimal?>("price"); set => Set("price", value); }

    public HasOne<Agency> Agency => HasOne<Agency>("agency", fromColumn: "agency_id", toColumn: "id");
}

public sealed partial class Agency : Model<Agency>, IModelDescriptor
{
    // ...
    public HasMany<Product> Products => HasMany<Product>("products", fromColumn: "id", toColumn: "agency_id");
}
```

Here is the lifecycle of a model:

```csharp
var desk = new Product { Name = "Desk", Price = 120m }.Save();   // inserted, then reloaded with its id and defaults
desk.Price = 99m;
desk.Save();                                                     // updates the changed fields only

var found = Product.Find(desk.Id);
var lyon = Agency.FindOrCreate(new Dictionary<string, object?> { ["name"] = "Lyon" }, out var created);
found?.Destroy();
```

| Static | Does |
|---|---|
| `Select(params with)`, `Insert()`, `Update()`, `Delete()` | a `Query<TModel>` on the table |
| `Find(id, with, database)`, `FindWhere(conditions, ...)` | the first match, or `null` |
| `Exists(id)`, `ExistsWhere(conditions)`, `Last(key)` | |
| `FindOrCreate(conditions, out created, extras)` | finds, or inserts conditions and extras; extras are saved either way |
| `InsertRow(data)`, `UpdateRow(id, data)`, `DeleteId(id)`, `DeleteWhere(conditions)` | write from a dictionary |
| `FromDictionary(data)` | a new, unsaved model, relations included |
| `ToObjectParam()`, `FromRequest(request, forced)` | the validation rule of the model, and a model built from a valid request |

An instance has `Save()`, `Destroy()`, `Reload()`, `Patch(data)`, `Merge(data or request)` (known
fields only), `Replicate()` (without its primary key), `ToDictionary()`, and `Data`, `Original`
and `IsPersisted`.

### Relations

```csharp
var products = Product.Select("agency").Fetch();              // a HasOne is a LEFT JOIN
var agencies = Agency.Select("products").Fetch();             // a HasMany is one extra query for every row
var product = Product.Find(4, ["agency.products"]);           // nested, with dots

var name = product.Agency.Value?.Name;                        // throws when the relation is not loaded
product.LoadMissing("agency");                                // Load() reloads, LoadMissing() skips what is loaded
product.IsLoaded("agency.products");
```

A joined `HasOne` without a matching row is `null`. `Bind(model)` attaches a related model, saved
when its owner is saved: `Agency.FromDictionary` with a `products` list binds them this way.

### In routes and requests

A callback parameter typed as a model is found by its primary key, `404` when the key is unknown
or does not convert. In a request, `Param.Model<Agency>()` turns a key into the model, and
`Param.Exists<Agency>()` only checks it:

```csharp
router.AddRoutes(Route.Get("/products/{id}", (Request request, Product product) => product));

public sealed class AttachProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["agency"] = Param.Model<Agency>(),                   // validated value: the Agency
        ["supplier_id"] = Param.Exists<Supplier>(nullable: true).Optional(),
    });
}
```

A model returned by a callback, alone or in a list, is written as JSON by `ToDictionary()`:

| Field type | C# value | JSON output |
|---|---|---|
| `String` | `string` | string |
| `Integer`, `Float`, `Boolean` | `long`, `double`, `bool` | number, boolean |
| `Decimal` | `decimal` | string, with the scale of the field: `"120.00"` on every driver |
| `Date` | `DateOnly` | `"2026-04-15"` |
| `Datetime`, `Timestamp` | `DateTime`, UTC | `"2026-03-01T10:30:00+01:00"`, in the application timezone, see [Dates and timezone](#dates-and-timezone) |
| `Json`, `Jsonb` | dictionaries, lists and scalars | as is |

### Dates and timezone

The database stores UTC and a model holds a `DateTime` of kind `Utc`. The application works in its
own timezone, set with `DateTimeConfiguration`, UTC without one

```csharp
new DateTimeConfiguration(timezone: Env("APP_TIMEZONE"));   // APP_TIMEZONE=Europe/Paris
new DateTimeConfiguration(outputFormat: "yyyy-MM-dd HH:mm:ss");   // how a date with a time is answered, RFC 3339 by default
```

A name that is not a timezone identifier (`Europe/Paris`, `UTC`) throws when the configuration is
built. The timezone applies at the edges, never to what a model holds:

| Where | What happens |
|---|---|
| a model field is given a string or a `DateTime` without offset nor kind | read in the application timezone, kept in UTC |
| a model field is given a value with an offset, a `DateTime` of kind `Utc` or `Local` | converted to UTC |
| a model is read from the database | the stored time is read as UTC |
| a model, a `DateTime` or a `DateTimeOffset` is written in a JSON response or a websocket message | converted to the application timezone, written with `outputFormat` |
| the scheduler matches its cron expressions | against the time of the application timezone |

```csharp
// APP_TIMEZONE=Europe/Paris
meeting.StartsAt = new DateTime(2026, 12, 1, 10, 0, 0);   // 10:00 in Paris, held as 09:00 UTC
meeting.Save();                                           // stored 2026-12-01 09:00:00
Response.Json(meeting);                                   // "starts_at": "2026-12-01T10:00:00+01:00"
DateTimeConfiguration.Resolve().Now();                    // the current time in Paris
DateTimeConfiguration.Resolve().ToApplicationTime(meeting.StartsAt!.Value);   // a DateTimeOffset in Paris
```

A time that a daylight saving change skips is moved forward, as PHP does: 02:30 on the last Sunday of
March in Paris becomes 03:30. An `outputFormat` that is not RFC 3339 (`yyyy-MM-dd'T'HH:mm:sszzz`,
`yyyy-MM-dd'T'HH:mm:ss.fffzzz`, `o`) answers model times as plain strings in the OpenAPI document.

What is left to you:

- `Where()` and `Set()` of a query write a `DateTime` without kind as is, as the stored UTC time; a
  raw query answers the stored UTC time without kind.
- a SQL date function groups by UTC days (`DATE(starts_at)`): prefer bounds computed in C#.
- a `Date` field is a calendar day and is never converted.

### Engines

| Driver | Package | Notes |
|---|---|---|
| `sqlite` | `Microsoft.Data.Sqlite` | foreign keys on; a `decimal` is bound as a `double` |
| `mysql` | `MySqlConnector` | `utf8mb4`; an `UPDATE` answers the rows it changed, as PDO does |
| `pgsql` | `Npgsql` | session in UTC; a string is bound untyped, so the server infers it as it does a literal |

Another engine costs one class: extend `QueryBuilder` and answer `Supports(driver)`.

### Async calls

Every call reaching the database has an `Async` twin, which takes an optional
`CancellationToken`. Prefer it in a route: a synchronous call holds a thread of the pool while the
database answers.

```csharp
public static async Task<Response> Place(PlacePurchaseRequest request)
{
    var product = await Product.FindAsync(request.Validated<long>("product_id"));
    var purchase = await Database.Instance.TransactionAsync(async transaction =>
    {
        product!.Stock -= 1;
        await product.SaveAsync(transaction);
        return await Purchase.FromDictionary(request.Only(["quantity"])).SaveAsync(transaction);
    });

    return Response.Created(purchase);
}
```

| Synchronous | Async |
|---|---|
| `Query()`, `Exec()`, `Scalar()`, `Insert()`, `HasTable()` | `QueryAsync()`, `ExecAsync()`, `ScalarAsync()`, `InsertAsync()`, `HasTableAsync()` |
| `Transaction()`, `WithConnection()` | `TransactionAsync()`, `WithConnectionAsync()`, with an async callback |
| `Fetch()`, `First()`, `ToBunch()`, `Chunk()`, `Exists()`, `Count()`, `Execute()` | `FetchAsync()`, `FirstAsync()`, `ToBunchAsync()`, `ChunkAsync()`, `ExistsAsync()`, `CountAsync()`, `ExecuteAsync()` |
| `Find()`, `FindWhere()`, `FindOrCreate()`, `Last()`, `Exists()` | `FindAsync()`, `FindWhereAsync()`, `FindOrCreateAsync()`, which returns `(Model, Created)`, `LastAsync()`, `ExistsAsync()` |
| `Save()`, `Patch()`, `Destroy()`, `Reload()`, `Load()`, `LoadMissing()` | `SaveAsync()`, `PatchAsync()`, `DestroyAsync()`, `ReloadAsync()`, `LoadAsync()`, `LoadMissingAsync()` |
| `InsertRow()`, `UpdateRow()`, `DeleteId()`, `DeleteWhere()` | `InsertRowAsync()`, `UpdateRowAsync()`, `DeleteIdAsync()`, `DeleteWhereAsync()` |

Both go through the same code, so they build the same SQL. A model given to a route by its slug
is found asynchronously, and so are the models `Param.Model()` and `Param.Exists()` check while a
route validates its request, and the users the providers of `Authentication` look for. Migrations
and plans stay synchronous: they run from the command line.

## What step 4 provides

### Migrations

A migration is a class extending `Migration`. Its name is its identity and its order: name it
after its creation time, and `MigrationManager.CreateMigration()` writes an empty one this way.

```csharp
public sealed class M2026_03_01_120000_CreateSupplier : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("supplier", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull().Unique(),
            ModelField.Boolean("active").NotNull().Default(true),
            ModelField.Integer("agency_id").References<Agency>("id").OnDeleteCascade(),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("supplier");
}
```

`MigrationManager` finds every class extending `Migration`, sorts them by `Name`, and records the
applied ones in the `__cube_migration` table:

```csharp
var manager = new MigrationManager();                         // the ambient Database
manager.ExecuteAllMigrations();                               // the number applied; throws FailedMigrationException
manager.Rollback(2);                                          // reverts the last two, with Down()
manager.ListPendingMigrations();

MigrationManager.CreateMigration("CreateCourier", "App/Migrations", "App.Migrations");
```

Before it runs, each migration is played on a `DryRunPlan`: the plan checks every table, column
and foreign key against the schema and the changes made before them, and writes nothing. A
migration that fails there touches nothing. A migration that passes it then runs in a transaction:
on SQLite and Postgres a failure rolls it back entirely, while MySQL commits before every schema
change.

A migration ported from Cube PHP keeps its file name, so that a database which applied it does not
run it again:

```csharp
public sealed class CreateCarrier : Migration
{
    public override string Name => "2025_12_01_120000_create_carrier.php";

    public override void Up(Plan plan, Database database) => plan.Create("carrier");
}
```

A migration written in SQL extends `RawSqlMigration` and answers `UpScript`, and optionally
`DownScript`.

### Plans

`Plan.ForDatabase(database)` answers the plan of the engine:

| Method | Does |
|---|---|
| `Create(table, fields, additionalSql)` | creates the table, its foreign keys included; an `id` alone without fields |
| `AddColumn(table, field)` | adds the column and its foreign key |
| `AlterColumn(table, column, field)` | renames the column when the field has another name, then changes its type, nullability and default |
| `AddForeignKey(table, column, foreignTable, foreignColumn, onDelete)` | adds a foreign key |
| `AddUniqueIndex(table, columns)` | creates `idx_{table}_{columns}` |
| `RenameField`, `RenameTable` | renames |
| `DropColumn`, `DropConstraint`, `DropTable` | drops; `DropConstraint` also drops an index on SQLite |

SQLite alters little in place: changing a column, adding a foreign key, dropping a column or a
constraint rebuild the table, as SQLite documents. So does adding a column that `ADD COLUMN`
refuses: unique, with an expression as default, or `NOT NULL` without a default. The
rebuild keeps the rows, the indexes, the triggers and the autoincrement sequence, runs with foreign
keys off, then checks they still hold. Inside a transaction of your own it refuses to run while
foreign keys are enforced, since dropping the old table would cascade.

A `DEFAULT` is written as a literal for the engine, never as a bound parameter. MySQL takes a
default on a `JSON` or `TEXT` column only as an expression: the plan puts it in parentheses.

### Model generation

`ModelGenerator` reads the schema of a database and writes one `partial` model per table:

```csharp
ModelGenerator.GenerateInto("App/Models", "App.Models");      // Agency.g.cs, Product.g.cs...
```

`Product.g.cs` is rewritten entirely on every generation, and anything hand-written goes in
`Product.cs`, the other half of the same `partial class`:

```csharp
// <auto-generated />
#nullable enable

public partial class Product : Model<Product>, IModelDescriptor
{
    public static string Table => "product";

    public static string? PrimaryKey => "id";

    public static IReadOnlyDictionary<string, ModelField> Fields { get; } = ModelField.Collect(
        ModelField.Id(),
        ModelField.String("name", 100).NotNull(),
        ModelField.Decimal("price", 10, 2),
        ModelField.Boolean("in_stock").NotNull().Default(true),
        ModelField.Integer("agency_id").References<Agency>("id").OnDeleteSetNull());

    public long Id { get => Get<long>("id"); set => Set("id", value); }

    public string Name { get => Get<string>("name"); set => Set("name", value); }

    public decimal? Price { get => Get<decimal?>("price"); set => Set("price", value); }

    // ...

    public HasOne<Agency> Agency => HasOne<Agency>("_agency_id", "agency_id", "id");
}
```

- **Relations keep the names Cube PHP generates**, so that `With()` and the JSON keys stay the
  same in a ported application: a `HasOne` is named after its column with a leading `_`
  (`_agency_id`), a `HasMany` after the referencing class without the owner's name, in the plural
  (`AgencyUser` on `User` gives `agencies`).
- **Properties are in PascalCase.** A `HasOne` property drops the `_id` of its column. A name
  taken by the class, a column or a member of `Model` gets a suffix: `Value` for a column (a
  `data` column gives `DataValue`), `Relation` for a relation.
- The migration table is left out. The generator reads lengths, decimal precisions, defaults
  (literals and expressions), generated columns and the `ON DELETE` of foreign keys.

## What step 5 provides

### Commands

A command is a class extending `Command`: it is discovered, built with its dependencies, and
called by its full identifier `scope:name`, or by its name alone when no other command shares it.

```csharp
namespace App.Commands;

public sealed class ImportProducts : Command                   // app:import-products
{
    public override string Description => "Import the products of a CSV file (app:import-products products.csv)";

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } file)
            return Abort("A CSV file is needed");                // printed on the error output, exit code 1

        var dryRun = args.Has("n", "dry-run");                  // -n or --dry-run
        Terminal.Print(dryRun ? $"Checking {file}..." : $"Importing {file}...");
        return 0;
    }
}
```

The name is the class name in kebab-case, and the scope the first segment of its namespace:
override `Scope` or `Name` to choose them. `Manual` is printed by `cube:help <identifier>`, and
`Command.Call<ImportProducts>(args)` runs a command from another one.

`Args` reads `value`, `-x`, `--long value` and `--long=value`. Everything after `--` is a value.
`GetValues()` without a name answers the values given before any option. Commands write through
`Terminal`, a component that a test replaces with `Terminal.WithInstance(new Terminal(output, error), ...)`.

### Available commands

| Command | Does |
|---|---|
| `cache:clear` | removes every entry of the application cache |
| `cube:dispatch -e <event>` | dispatches an `Event` subclass, found by its full name or its end (`PostDeployment`), built by the injector |
| `cube:help [identifier]` | lists the commands, or prints the manual of one |
| `cube:queue -q <queue> [--flush]` | processes a queue until stopped, or empties it |
| `cube:hello-world` | prints `Hello World !` |
| `key:generate` | prints a random `APP_KEY` |
| `make:dto <sample> --name <Record>` | writes C# records from a JSON sample (file, URL or JSON text) |
| `make:integration <document>` | writes a typed client and its records from an OpenAPI 3 document |
| `make:migration <Name>` | writes an empty `M<yyyy_MM_dd_HHmmss>_<Name>` migration in `Migrations/` |
| `make:openapi` | writes the OpenAPI document of the routes to `Storage/openapi.json` |
| `migrate:migrate [-s]` | applies the pending migrations, then runs `models:generate` out of production unless `--skip-generation` |
| `migrate:rollback [--steps=1] [-s]` | reverts the last migrations, then regenerates the models the same way |
| `models:generate` | writes one `.g.cs` model per table in `Models/` |
| `models:to-types` | writes a TypeScript type per model to `Storage/cube-types.ts` |
| `routine:generate` | prints the crontab line running `routine:launch` |
| `routine:launch` | starts the scheduled tasks due now, each in its own process |
| `routine:run <class> <method> [--without-lock]` | runs one scheduled task |
| `unix:serve <path>` | serves the routes `SocketServerSetup` listeners declare on a unix socket |
| `web:serve [port]` | serves the application, on `localhost:<port>` when given, otherwise where `ASPNETCORE_URLS` says |

`make:migration` and `models:generate` write in your sources. They find your project from the
binary: `dotnet run` builds it in `<project>/bin/...`, so the first `<Assembly>.csproj` above it is
the project, and its `RootNamespace` (or its name) gives the namespace. `--directory` and
`--namespace` override both; a directory inside the project gets its namespace from its path, as
rule IDE0130 wants. A deployed binary has no `.csproj` next to it, so these commands stop with an
error there.

## What step 6 provides

### Sessions

`Server` gives every request a `Session`, read asynchronously from its cookie before the route
runs and saved asynchronously after it, so that using it in the route does no I/O. A session that
stays empty is never stored and sets no cookie.

```csharp
Route.Post("/cart", (Request request) =>
{
    var cart = Session.Instance.Namespace("cart");          // keys of its own, apart from the others
    cart.Set("desk", cart.Get<long>("desk") + 1);
    return cart.Values;
});
```

`Get`, `Set`, `Has`, `Unset` and `Clear` on the session itself use the configured namespace
(`cube`). Values go through JSON between two requests: a number comes back as a `long` or a
`double`, an object as a `Dictionary<string, object?>`. `RegenerateId()` moves the values to a new id; the
stored session is destroyed when the response is saved, or when the request fails. An id the store does not know is never adopted, so a planted
cookie cannot fixate a session.

| `SessionConfiguration` option | Default | Does |
|---|---|---|
| `namespace` | `"cube"` | the namespace of `Session.Get()` and `Set()` |
| `store` | `MemorySessionStore.Instance` | where sessions live: in the process, `new DatabaseSessionStore()` or `new RedisSessionStore()` |
| `cookieName` | `"cube_session"` | the cookie holding the id, `HttpOnly`, on path `/` |
| `sameSite` | `SameSiteMode.Lax` | its `SameSite` attribute |
| `secureCookie` | `null` | `Secure` attribute; `null` sets it on HTTPS requests, `X-Forwarded-Proto` included |

Both stores take a `lifetime` (24 minutes, PHP's default), counted from the last request that
used the session. The memory store loses its sessions when the process stops, and is not shared
between two instances of the application: use `DatabaseSessionStore` or `RedisSessionStore` behind
a load balancer. The database store creates its `__cube_session` table on first use, through the
`Plan` of the database, and purges expired rows when it stores a new session. The Redis store keeps
each session under `cube_session:<id>` with the lifetime as its expiry, and reads
`SESSION_REDIS_HOST` (`redis`) and `SESSION_REDIS_PASSWORD` when no host or password is given.

A store implements `Read`, `Create`, `Update` and `Destroy`. Their `Async` twins, which the server
calls, default to the synchronous methods: a store doing network I/O should override them, as the
database and Redis stores do.

### Authentication

`Authentication` keeps the logged user in its own session namespace. Declare its provider in your
configuration:

```csharp
new AuthenticationConfiguration(new PasswordAuthentication(typeof(Customer), ["email", "login"], "password"))
```

Then, in a controller:

```csharp
public async Task<Response> Login(LoginRequest request)
{
    if (!await Authentication.Instance.AttemptAsync(request.Validated<string>("login")!, request.Validated<string>("password")))
        return Response.Unauthorized("Wrong login or password");

    return Response.Json(Authentication.Instance.User<Customer>());
}
```

`Login(user)` and `LoginById(id)` log a user in without credentials, `Logout()` forgets them, and
both regenerate the session id. `IsLogged()`, `User()`, `User<TUser>()` and `UserId()` read the
logged user back, rebuilt from the session without a query: the credential fields of the provider
are never stored.

| Provider | Does |
|---|---|
| `ModelAuthentication(typeof(Customer))` | finds users by primary key, checks nothing |
| `PasswordAuthentication(model, loginFields, passwordField, saltField?)` | `Attempt()` checks a bcrypt hash, salted with `saltField` when given |
| your class implementing `IVerifiesBearerTokens` | `UserByBearerToken()` answers the user of a token |

`Attempt()`, `AttemptBearerToken()` and `LoginById()` have `Async` twins, which `BearerAuthentication`
and `RememberMe` use: the built-in providers then read the database without holding a thread. A
provider of your own implements `UserById`, `Attempt` and `UserByBearerToken`; `UserByIdAsync`,
`AttemptAsync` and `UserByBearerTokenAsync` default to them. A subclass of `ModelAuthentication`
changes how a user is found by overriding `UserByIdCore(async, id)`.

`PasswordAuthentication` verifies the `$2y$` hashes of PHP's `password_hash()`, and
`PasswordAuthentication.HashPassword(password, salt?)` makes new ones. An unknown login still runs
one verification, so a response time does not tell which logins exist.

### Middlewares

| Middleware | Does |
|---|---|
| `BearerAuthentication` | logs in the user of an `Authorization: Bearer` token for this request only; a refused token answers `401` with `WWW-Authenticate: Bearer error="invalid_token"` |
| `CrossOriginProtection` | refuses `POST`, `PUT`, `PATCH` and `DELETE` sent from another site, `403` |
| `AuthenticationMiddleware<TSelf>` | your permission check, with `Guard()` |

`CrossOriginProtection` lets a request through when `Sec-Fetch-Site` says `same-origin` or
`none`, or when its `Origin` is listed in `CrossOriginProtectionConfiguration(trustedOrigins)`.
Without `Sec-Fetch-Site`, it compares `Origin` with `Host`, and lets through the clients that send
no `Origin` at all. Together with the `SameSite=Lax` session cookie, it replaces CSRF tokens.

A permission middleware answers the permissions of the current user, and the response for those
missing:

```csharp
public sealed class StaffOnly : AuthenticationMiddleware<StaffOnly>
{
    public override IEnumerable<string> GetUserPermissions() => Authentication.Instance.User<Staff>().Permissions;

    public override Response GetErrorResponse(IReadOnlyList<string> missingPermissions) => Response.Forbidden();
}

StaffOnly.Guard(["products.read"], router =>
{
    router.AddRoutes(Route.Get("/products", List));
    StaffOnly.Guard(["products.write"], nested => nested.AddRoutes(Route.Post("/products", Store)), router);
});                                                          // POST /products needs both permissions
```

### Uploads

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

### Files

| Call | Does |
|---|---|
| `Response.File(path, status, attachmentFile?)` | sends a file, typed from its extension |
| `Response.Download(path, status, attachmentFile?)` | sends it as an attachment, named after the file unless given |
| `Route.File("/robots.txt", "Public/robots.txt")` | a `GET` route serving one file, `404` when it is missing |
| `new StaticServer("Public")` | a `WebApi` serving the files of a directory, `index.html` on `/` |
| `new AssetServer("/assets/{file}", ["Assets"])` | serves the first file whose path ends with the slug |

`StaticServer` refuses a path leaving its directory and, unless `secure: false`, any segment
starting with a dot except `.well-known`. `RegisterFallbackRoute(router)` serves `index.html` for
every other path, for a single-page application. Relative paths are read from the working
directory.

### Trusted proxies

`request.GetClientIp()` answers the address of the client: `Ip`, or what the trusted proxies of the
`RouterConfiguration` wrote in `X-Forwarded-For`, read from the right while the previous hop is
trusted.

```csharp
new RouterConfiguration(trustedProxies: ["10.0.0.0/8", "fd00::/8", "192.168.1.10"])
```

## What step 6b provides

### Cache

`Cache` stores JSON values under string keys, in memory by default. Every entry lives a month
unless you give it a time to live; `Cache.Permanent` never expires.

```csharp
var cache = Cache.Instance.Child("reports");                    // keys prefixed "reports-"
var report = cache.GetOrSet("week-49", () => BuildReport(), TimeSpan.FromHours(1));
var visits = cache.Increment("visits");                          // atomic, starts at 0
cache.Delete("week-49");
```

| Method | Does |
|---|---|
| `Get<T>(key, default)`, `Get(key, default)` | the value typed, or as dictionaries, lists and scalars |
| `Set(key, value, timeToLive)` | stores the value and returns it |
| `GetOrSet(key, factory, timeToLive)` | computes the value only when the key is missing |
| `Has`, `Delete`, `Increment(key, by)` | the usual; `Increment` keeps the time to live of an existing counter |
| `Child(name)`, `Clear()` | another prefix; `Clear()` removes the entries of this prefix only |

The driver comes from `CacheConfiguration`:

| Driver | Shared between |
|---|---|
| `MemoryCacheDriver` (default) | nothing: one process |
| `LocalDiskCacheDriver(storage)` | the processes of one machine, files in `Storage/Cache` |
| `RedisCacheDriver(identifier, host, port, password)` | every instance; the host and password default to `CACHE_REDIS_HOST` and `CACHE_REDIS_PASSWORD` |

`cache:clear` empties the cache. With the memory driver it only clears the cache of its own
process, never the one of the running web server.

Every method has an `Async` twin: `GetAsync`, `SetAsync`, `GetOrSetAsync` (with a factory
returning a `Task`), `HasAsync`, `DeleteAsync`, `IncrementAsync` and `ClearAsync`. Use them in
routes when the cache is shared: the Redis driver answers them without holding a thread, where a
synchronous call blocks one until Redis answers, and under load starves the thread pool that
StackExchange.Redis needs to send the calls. A driver of your own implements the synchronous
methods; the async ones default to them, and should be overridden when the driver does network
I/O.

### Events

An event is a class extending `Event`. `EventDispatcher.Instance` holds the listeners of the
application, registered by discovered `EventListener` classes:

```csharp
public sealed class OrderShipped(Order order) : Event
{
    public Order Order { get; } = order;
}

public sealed class ShippingListener(Mailer mailer) : EventListener
{
    public override void Register(EventDispatcher events) =>
        events.On<OrderShipped>(shipped => mailer.SendTracking(shipped.Order));
}

new OrderShipped(order).Dispatch();                             // false when a listener prevented it
```

A listener calling `Prevent()` stops the following ones, and the dispatcher then dispatches a
`PreventedEvent`. `CustomEvent(name, data)` and `On(name, ...)` cover events without a class. An
object can own its dispatcher: `new EventDispatcher()` has no listener.

`Authentication` dispatches `FailedAuthentication` (with the identifier tried), `AuthenticatedUser`
and `LoggedInUser` on login, and `LoggedOutUser`. `RememberMe` dispatches `RememberedUser`. They are
in `Cube.Security.Events`.

### Encryption

`Encryption.Encrypt()` and `Decrypt()` use AES-256-GCM with a key derived from `APP_KEY`, or from
the key you give. The format is the one of Cube PHP, so each framework decrypts what the other
encrypted. `SecurityHelpers.Encrypt()` and `Decrypt()` are the same, for `using static`.

```csharp
var stored = Encryption.Encrypt(iban);                          // "v2:..."
var iban = Encryption.Decrypt(stored);                          // CryptographicException when tampered
```

### Remember me

`RememberMe` keeps a user logged across sessions with a cookie. Register the user when they log
in, and put the middleware on the routes that should recognize them:

```csharp
public Response Login(LoginRequest request, Authentication authentication, RememberMe rememberMe)
{
    if (!authentication.Attempt(request.Validated<string>("email")!, request.Validated<string>("password")))
        return Response.Unauthorized();

    return rememberMe.Register(authentication.User(), Response.Ok());
}

router.Group("/", [typeof(RememberMe)], function: routes => { /* ... */ });
```

On a request without a logged user, the middleware reads the cookie, logs its user back in and,
by default, replaces the token with a new one. `Forget(request, response)` drops the token of a
request and expires its cookie; `ForgetUser(user)` invalidates every token of a user, on every
device. Tokens are kept in the `Cache`, hashed. `RegisterAsync()`, `ForgetAsync()` and
`ForgetUserAsync()` do the same with the async cache, which the middleware uses.

| `RememberMeConfiguration` option | Default |
|---|---|
| `cookieName` | `remember-me-token` |
| `cookieDuration` | 14 days |
| `refreshTokenOnRemember` | `true` |
| `cookieSecure`, `cookieHttpOnly` | `true` |
| `cookiePath`, `cookieSameSite` | `/`, `Lax` |

### Rate limiting

A rate limiter allows `Limit` attempts per `Window`, counted in the `Cache` with a sliding window.
`Throttle<TLimiter>` puts a `RequestRateLimiter` in front of routes, counting per client address:

```csharp
public sealed class LoginRateLimiter : RequestRateLimiter
{
    protected override int Limit => 5;

    protected override TimeSpan Window => TimeSpan.FromMinutes(1);
}

Route.Post("/login", Login, [typeof(Throttle<LoginRateLimiter>)]);
```

A refused request gets `429` with `Retry-After`. Every response carries the `RateLimit-Policy` and
`RateLimit` headers. Outside HTTP, use the limiter directly:

| Method | Does |
|---|---|
| `Attempt(key, cost)` | counts the attempt when it fits, and returns a `RateLimit` (`Allowed`, `Remaining`, `RetryAfter`) |
| `Wait(key, cost, timeout)` | waits until the attempt fits, `RateLimitTimeoutException` past the timeout |
| `AvailableIn(key, cost)` | the delay before such an attempt fits, without counting it |
| `Clear(key)` | forgets the attempts of a key |

`AttemptAsync()`, `AttemptRequestAsync()`, `AvailableInAsync()` and `ClearAsync()` use the async
cache; `Throttle` and `Wait()` go through them. Override `KeyOf(request)` to count per user rather than per address.

### Single sign-on

`SingleSignOn` logs users in through an OAuth 2 authorization code flow with PKCE.
`OpenIdConnectProvider` reads the endpoints from the discovery document of its issuer (cached a
day) and the identity from the userinfo endpoint:

```csharp
new SingleSignOnConfiguration(
    OpenIdConnectProvider.Google(Env("GOOGLE_CLIENT_ID")!, Env("GOOGLE_CLIENT_SECRET")!, "https://shop.test/sso/google/callback"))

public Task<Response> Redirect(Request request, SingleSignOn sso) => sso.Redirect("google");

public async Task<Response> Callback(Request request, SingleSignOn sso, Authentication authentication)
{
    if (await sso.Callback(request, "google") is not { EmailVerified: true } identity)
        return Response.Unauthorized();

    var customer = Customer.FindOrCreate(new() { ["email"] = identity.Email });
    authentication.Login(customer);
    return Response.Found("/");
}
```

`Callback()` answers `null` when the state does not match the one kept in the session, when the
code is missing or when the provider refuses it, and throws when the provider answers anything
else. A provider without discovery extends `AuthorizationCodeProvider` with its endpoints and
`IdentityOf()`. An unknown provider name answers `404`.

### User storage

A `UserStorage<TSelf>` is a `Storage` directory per logged user, under
`Storage/<namespace>/<class>/<hash of the user id>`:

```csharp
public sealed class AvatarStorage(Storage storage) : UserStorage<AvatarStorage>(storage);

request.GetUpload("avatar")!.Move(AvatarStorage.Instance.Storage);
```

It throws when nobody is logged. `UserComponent<TSelf>` is the same mechanism for any component
that depends on the user: implement `GetUserInstance(userId, userHash)`.

## What step 7 provides

### Storage

`Storage` is the files directory of the application, `Storage/` in the working directory by
default. Every path is read inside its root: `..` stops at it, so a path built from user input
cannot leave it.

```csharp
var reports = Storage.Instance.Child("Reports");                // Storage/Reports, created
reports.Write("2026/week-49.csv", "id,total\n1,42");
var lines = reports.Read("2026/week-49.csv");
```

| Method | Does |
|---|---|
| `GetPath(path)` | the absolute path of `path`, confined to the root |
| `Write`, `Append`, `Read`, `ReadBytes` | file content, creating the missing directories |
| `Exists`, `IsFile`, `IsDirectory`, `Delete`, `MakeDirectory` | the usual checks, `Delete` also removes a directory |
| `Files`, `Directories`, `ExploreFiles`, `ExploreDirectories` | absolute paths, one level or recursive, sorted |
| `Child(path)`, `Parent()` | another `Storage` |

`Storage.WithInstance(new Storage(dir), ...)` points a test, or a part of the application, at another
directory.

### Queues

A queue is a class extending `JobQueue<TItem>`: its items are stored as JSON and handed to
`Handle()`. Inject it where items are produced:

```csharp
public sealed record InvoiceToSend(long InvoiceId, string Email);

public sealed class SendInvoices(Mailer mailer) : JobQueue<InvoiceToSend>
{
    public override async Task Handle(InvoiceToSend item)
    {
        if (!mailer.IsReady)
            throw new RetryLater(TimeSpan.FromMinutes(1));      // pushed back, Attempt + 1

        await mailer.Send(item.Email, item.InvoiceId);
    }

    // A failed item is dropped, unless this answers a delay before retrying it
    protected override TimeSpan? OnError(Exception exception, InvoiceToSend item) =>
        Attempt < 3 ? TimeSpan.FromSeconds(30) : null;
}

public Response Store(StoreInvoiceRequest request, SendInvoices queue)
{
    queue.Push(new InvoiceToSend(42, "ada@shop.test"));
    queue.PushIn(TimeSpan.FromDays(1), new InvoiceToSend(42, "ada@shop.test"));
    return Response.Created();
}
```

`php do cube:queue` becomes `./App cube:queue -q SendInvoices`: it processes items until `SIGTERM`
or Ctrl+C, finishing the current one first; the web process can run it too, see
[In the web process](#in-the-web-process). `--flush` deletes every item. `ProcessNext()`,
`Loop()`, `Stop()` and `Flush()` do the same from code.

The driver comes from `QueueConfiguration(driver)`, or from `GetDriver()` overridden by one queue:

| Driver | Stores items | Shared between processes |
|---|---|---|
| `MemoryQueueDriver.Instance` (default) | in the process | no: only a worker of the same process sees them |
| `new DatabaseQueueDriver()` | in a `__cube_queue` table, created on first use | yes |
| `new RedisQueueDriver(host, port, password)` | in a Redis list, delayed items in a sorted set | yes |

The memory driver suits tests and work done within one process. A worker run by `cube:queue`
needs the database or Redis driver. `RedisQueueDriver` reads `QUEUE_REDIS_HOST` (`redis`) and
`QUEUE_REDIS_PASSWORD` when not given, and connects on first use.

`PushAsync()`, `PushInAsync()` and `FlushAsync()` push without holding a thread, which a route
should prefer; the worker takes and retries items asynchronously. A driver of your own implements
`Push`, `Next` and `Flush`; `PushAsync`, `NextAsync` and `FlushAsync` default to them.

### Scheduling

A class extending `Schedule` declares tasks, and is discovered like a controller:

```csharp
public sealed class ReportSchedule : Schedule
{
    public override void Tasks(Scheduler scheduler) => scheduler
        .Add("0 7 * * 1-5", Reports.SendDaily)                       // a static method
        .Add(CronExpression.EveryHour(2), Inventory.Refresh)         // or an instance method, built by the Injector
        .Add("*/5 * * * *", Imports.Run, locked: false);             // may overlap its previous run
}
```

A task is a public method of a class, whose parameters are injected; a lambda is refused, since
`routine:run` finds the task by its name. Run `routine:launch` every minute from the crontab
(`routine:generate` prints the line): it starts each due task in its own process, through
`routine:run <class> <method>`. A locked task is skipped while its previous run still holds its lock
file, in `Storage/Scheduler`.

`CronExpression` reads five fields (minute, hour, day of the month, month, day of the week), each
`*`, a value, a list `1,15`, a range `9-17` or a step `*/5`. Sunday is `0` or `7`, and when both
day fields are given a day matching either is enough, as crontab does. Times are those of the
application timezone, see [Dates and timezone](#dates-and-timezone).

### In the web process

A deployment with one container can run its workers and its scheduler next to Kestrel instead of
through `cube:queue` and a crontab. Nothing runs there unless `WebProcessRunnersConfiguration` says so:

```csharp
new WebProcessRunnersConfiguration(queues: [typeof(SendInvoices), typeof(ArchiveOrders)], scheduler: true);
```

| Runner | Does |
|---|---|
| `QueueRunner`, one per queue | runs `Loop()` until the server stops, the current item being finished first; a failure of the driver is logged and the loop restarts 5 seconds later |
| `SchedulerRunner` | wakes at the start of each minute and does what `routine:launch` does, each task in its own process |

Every web instance runs the configured runners. Workers share a queue as `cube:queue` processes do,
which needs the database or Redis driver. The scheduler claims each minute in the `Cache` before
launching it, so with several instances and a shared cache (`RedisCacheDriver`) only one launches
the tasks of a minute; with the memory cache, each instance launches its own. Keep the crontab line
off a server whose web process already runs the scheduler.

### Websockets

Websockets run in the HTTP process, on the same port. A channel is a class extending `Channel`,
discovered at startup:

```csharp
public sealed class OrderChannel : Channel
{
    public override string Route => "/orders/{int:order}";

    // null accepts the subscription, a string refuses it and is sent to the client
    public override Task<string?> Authorize(IReadOnlyDictionary<string, string> slugs, Request request) =>
        Task.FromResult(Authentication.Instance.IsLogged() ? null : "Login first");

    // Without a rule, messages sent by clients are ignored
    public override Rule? GetMessageRule() => Param.Object(new() { ["note"] = Param.String() });

    public override Task OnMessage(ChannelSubscriber from, object? data) =>
        Emit(new { note = ((IReadOnlyDictionary<string, object?>)data!)["note"] }, from.Slugs["order"]);
}
```

`Authorize()` gets the handshake as a `Request`, and runs in its scope: `Session.Instance` and
`Authentication.Instance` are those of the browser. A channel is built once, at startup: read
per-request components through `Instance`, not through its constructor. Emit from anywhere in the
application:

```csharp
await new OrderChannel().Emit(new { status = "shipped" }, order.Id);   // to every client of /orders/{id}
```

`Emit()` serializes the data once, as a response would, and hands it to the relay. A client sending
invalid JSON, a message failing the rule, or a message whose `OnMessage()` throws receives
`{"error": ...}` and stays connected.

| `WebsocketConfiguration` option | Default | Does |
|---|---|---|
| `allowedOrigins` | the `CorsConfiguration` ones | origins a browser may connect from, `*` for any; a connection without `Origin` is accepted |
| `maxMessagesPerMinute` | `600` | messages one client may send, `null` for no limit |
| `maxMessageSize` | `65536` | bytes of one message; a larger one closes the connection |
| `keepAliveInterval` | 30 seconds | ping interval |
| `relay` | a `LocalWebsocketRelay` | how an emit reaches the processes holding the clients |

A connection to a path no channel answers gets `404`, one from a refused origin `403`.

The relay carries each emit to the processes holding the clients. `LocalWebsocketRelay` stays in the
process: an emit from a queue worker or a command reaches nobody. `RedisWebsocketRelay` publishes on
Redis, and every web instance delivers to its own clients, so it works behind a load balancer and
from any process:

```csharp
new WebsocketConfiguration(relay: new RedisWebsocketRelay("shop"));   // WEBSOCKET_REDIS_HOST, WEBSOCKET_REDIS_PASSWORD
```

Applications sharing a Redis are kept apart by their identifier. A process subscribes to the relay
when its first client connects, and tries again on the next client when Redis was unreachable; an
emit published while it was unreachable is lost, as Redis keeps no pub/sub history. With a relay, an
emit cannot know how many clients it reached: `WebsocketRouter.Dispatch(signal)` answers how many
clients of this process received a signal. Another relay implements `IWebsocketRelay`:
`Publish(signal)` and `Subscribe(deliver)`.

## What step 8 provides

### Factories

`Product.Factory()` makes models with fake values (Bogus), one per field, respecting its type,
length and uniqueness. A class extending `ModelFactory<TModel>` is discovered and replaces the
generic one, to give some fields realistic values:

```csharp
public sealed class AgencyFactory : ModelFactory<Agency>
{
    protected override IReadOnlyDictionary<string, object?> Definition(Faker faker) =>
        new Dictionary<string, object?> { ["city"] = faker.PickRandom("Lyon", "Nantes", "Lille") };
}

var draft = Product.Factory().Make();                                   // not saved
var desk = Product.Factory().Create(new Dictionary<string, object?> { ["name"] = "Desk" });
var lyon = Agency.Factory().With("products").Create();                 // saved with a saved product
var same = Product.Factory().WithSeed(42).Make();                       // the same values on every run
```

`Bogus` declares a `Database` type: alias it (`using Faker = Bogus.Faker;`) rather than importing
the whole namespace next to `Cube.Data.Sql`.

### Resources

A resource is how a model leaves the API when its raw fields are not the right shape. It is
injected like any service, and `Of()` presents one model or many:

```csharp
public sealed class ProductResource : ModelResource<Product>
{
    public override object ToOutput(Product product) => new
    {
        id = product.Id,
        label = product.Name.ToUpperInvariant(),
        available = product.InStock,
    };
}

Route.Get("/products/{id}", (Request request, Product product, ProductResource resource) => resource.Of(product));
```

### OpenAPI

`make:openapi` writes an OpenAPI 3.1 document describing every route, to `Storage/openapi.json`
unless `OpenApiConfiguration(outputFile, title, version, securityScheme)` says otherwise. It reads
what the router already knows:

| From | Gives |
|---|---|
| a typed slug `{int:id}` | its schema, a custom pattern for a regex |
| an untyped slug | the schema of the callback parameter receiving it, the primary key for a model |
| the rules of the `Request` subclass | the JSON body of a `POST`, `PUT` or `PATCH` route, the query parameters otherwise, and a `422` |
| a model slug | a `404` |
| the return type | `void` or `Task`: `204`; a model: its schema, plus `204` when nullable; another type: its schema by reflection; `Response` or `object`: nothing |
| response attributes | of the middlewares, then the class, then the method, a later one replacing the same status |

Attributes describe what the code cannot say:

```csharp
[Endpoint("Store a product", OperationId = "storeProduct")]
[ModelResponse(typeof(Product), Status = StatusCode.Created, With = ["agency"])]
public Response Store(StoreProductRequest request) => ...;

[ResourceResponse(typeof(ProductResource), IsArray = true)]
public Response List(Request request) => ...;

[RawBody("text/csv")]
[RawResponse(Status = StatusCode.Unauthorized, Json = """{"error": "expired"}""")]
public Response Import(Request request) => ...;
```

| Attribute | Does |
|---|---|
| `Endpoint(summary)` | the summary, `Description` and `OperationId` (camelCase of the summary by default) |
| `Hidden` | leaves the method or class out |
| `ModelResponse(type)` | a model, `IsArray`, with the relations of `With` loaded |
| `ResourceResponse(type)` | a resource, its schema and example made from the factory's model |
| `ObjectResponse(type)` | any type, described by reflection |
| `RawResponse` | a JSON example (`Json` or `File`), or a binary body for another `MimeType` |
| `NoContentResponse(description)` | a `204` |
| `RawBody(mimeType)` | a binary request body |
| `NullableKeys(...)`, `OptionalKeys(...)` | on a resource: keys its example does not show as nullable or optional, `*` for array items (`lines.*.note`) |

Each model reached gets a component schema, with an example from its factory. Routes without
methods, `[Hidden]` routes, `Route.File()` and lambdas without `[Endpoint]` are left out and
listed in the command output. Two operations with the same `operationId` stop the generation.
`new BearerToken()` or `new ApiToken(headerName)` as `securityScheme` declares the authentication.

### TypeScript types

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

### Records from a JSON sample

`make:dto` turns a payload you receive into C# records, read by `System.Text.Json`:

```sh
./App make:dto https://api.shop.test/orders/1 --name Order --header "Authorization: Bearer abc"
./App make:dto '{"id": 4, "customer": {"name": "Ada"}}' --name Order -d Integration/Dtos
```

```csharp
public sealed record Order(
    [property: JsonPropertyName("id")] long? Id,
    [property: JsonPropertyName("customer")] OrderCustomer? Customer);

var order = JsonSerializer.Deserialize<Order>(json);
```

Each nested object gets its own record, named after its parent and its key (`OrderCustomer`,
`OrderCustomerAddress`). Every property is nullable, since a sample shows one value of each key.
The records go to `Integration/Dtos` in your project unless `--directory` and `--namespace` say
otherwise.

### Clients from an OpenAPI document

`make:integration` reads an OpenAPI 3 document (a file or a URL) and writes a typed client:

```sh
./App make:integration https://api.pets.test/openapi.json --client-name PetStore
```

| Written | Holds |
|---|---|
| `Refs/Output/*.cs` | a record per object schema, to read responses (`writeOnly` properties left out) |
| `Refs/Input/*.cs` | a record per schema a request sends (`readOnly` left out), an optional property left null is not sent |
| `Http/Requests`, `Http/Responses` | the inline bodies and the query strings of each operation |
| `PetStoreConfiguration.cs` | the URL, the server variables and one credential per security scheme |
| `PetStoreClient.cs` | one async method per operation |

```csharp
var client = new PetStoreClient(new PetStoreConfiguration(apiKey: "secret"));
var pets = await client.ListPetsAsync(new ListPetsRequest(Limit: 20));
var created = await client.CreatePetAsync(new Refs.Input.Pet("Rex"));
using var deleted = await client.DeletePetAsync(7);                    // no JSON answer: the HttpResponseMessage
```

The client is injected like any service, its configuration resolved from yours. A JSON answer that
is not a success throws an `HttpRequestException` carrying its status. Its second constructor
parameter, an `HttpMessageHandler`, lets a test answer in place of the API.

| Option | Does |
|---|---|
| `--endpoint <operationId or "METHOD /path">` | only this operation and the schemas it uses (repeatable) |
| `--lenient` | every property optional and nullable, whatever the document requires |
| `--client-name <Name>` | `<Name>Client`, `<Name>Configuration`, the last segment of the namespace by default |
| `--header "Name: value"` | sent when fetching the document |

The default directory is `Integration/<document title>`. `oauth2` and `openIdConnect` schemes are
not run: the configured credential is sent as a bearer token.

## What step 9 provides

### Testing your application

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
| `AssertModelExists<T>()`, `AssertModelMissing<T>()` | look for a row matching the conditions |
| `Cookies`, `Database`, `Storage` | what the test's requests use |
| `Migrations()`, `Router` | override them to test with other migrations or another router |

`ResponseAssert` gives `AssertStatus()`, the common statuses (`AssertOk()`, `AssertCreated()`,
`AssertNotFound()`, `AssertUnprocessableContent()`, ...), `AssertRedirect()`, `AssertHeader()`,
`AssertCookie()`, `AssertIsJson()`, `AssertJson()` and `AssertBodyContains()`, each returning the
assertion to chain. A wrong status fails with the body, which usually tells why. `Json()` and
`Json<T>()` read the body for finer checks.

## Differences from Cube PHP

| Cube PHP | cube-cs |
|---|---|
| `use Component` | `: Component<TSelf>`, plus `[Shared]` for a process-wide instance |
| overriding `getDefaultInstance()` | implementing `IHasDefaultInstance<TSelf>` |
| `cube.php`, cached by `configuration:cache` | a compiled `ConfigurationSource`, nothing to cache |
| `Import`, `GenericElement` | not ported: return the elements of another class, and prefer a typed element |
| `new Applications('App')` | not needed: every assembly referencing Cube is scanned |
| class index cached in APCu | scanned once per process |
| `Injector::provide(class, value)` | `Provide<T>()`, `ProvideFactory<T>()`, `Provide<TContract, TImplementation>()`, typed at compile time |
| a missing `.env` logs a warning | ignored: the logger reads its configuration, which reads the environment |
| `Logger`, CSV files in `Storage/Logs` | `Logger` over `Microsoft.Extensions.Logging`, on the console by default |
| `Middleware::handle()`, static | `IRouteMiddleware.Handle()`, on an instance built with its dependencies |
| `Route::get('/x', [X::class, 'm'])` | `Route.Get("/x", M)`: a method group, checked at compile time |
| `$request->param()`, `params()` | `GetParam()`, `GetParams()`: a `Param` member would hide the `Param` rules in a request class |
| `WebAPI::handle()` returning a `Response` or a `Route` | `Handle()` for a response, `ClaimRoute()` for a route |
| `Param::string()` keeps a number as a number | converts any scalar to a string |
| a slug typed `int $id` is coerced by PHP | converted with its type converter, `404` when it fails |
| the path is matched raw | decoded first, except `%2F` and `%25`: `{datetime:...}` and accented paths match |
| `CORSConfiguration`, `withCORSHeaders()` | `CorsConfiguration`, `WithCorsHeaders()`, the .NET casing |
| routes files, the route cache | dropped: routes are compiled and held in memory |
| values quoted with `PDO::quote()` into the SQL | bound parameters; a `{}` inside quotes is refused |
| one PDO connection per `Database` | a pooled connection per statement, or the one of the current transaction |
| the transaction depth on the `Database` | per async flow: concurrent requests never share a transaction |
| `hasTable()` probes with a failing query | reads the catalog: it does not abort a Postgres transaction |
| the SQLite path is always prefixed with `Storage` | relative to the working directory, or absolute |
| `Bunch` mutates on `push()` | every `Bunch` step returns a new one |
| `insertArray()`, `fromArray()` | `InsertRow()`, `FromDictionary()` (not validated: use `FromRequest()` for input) |
| `hasMany(name, model, toColumn, fromColumn)` | `HasMany<T>(name, fromColumn, toColumn)`, the same order as `HasOne` |
| `$product->agency` | `product.Agency.Value`, which throws when not loaded |
| loading an unknown relation logs an error | throws, listing the relations of the model |
| a `HasOne` bound with an unsaved model fails on `reload()` | saved after its owner |
| `limit()`, `FieldComparaison` | `WithLimit()`, `FieldComparison` |
| `ping()`, `keepAlive()`, `fromPDO()` | not ported; the pool replaces the reconnection |
| `DateTimeConfiguration(outputFormat, timezone, storageTimezone)` | `DateTimeConfiguration(timezone, outputFormat)`: a .NET format string, the storage always in UTC, and models holding UTC rather than the application timezone |
| migration files returning an anonymous class, ordered by file name | classes extending `Migration`, ordered by `Name`, which defaults to the class name |
| `RawSQLMigration` built with its scripts | an abstract `RawSqlMigration` answering `UpScript` and `DownScript` |
| `setLoggingFunction()` on the migration manager | the `Logger` |
| `MigrationManagerConfiguration::$directoryName` | not needed: migrations are discovered |
| `models:generate` rewrites `Product.php`, keeping its methods without `#[Generated]` | `Product.g.cs` is rewritten entirely, hand-written code lives in `Product.cs` |
| a `@property` docblock per field | a typed property, nullable when the column is |
| `php do <command>`, `Public/index.php` | one binary: `./App` serves, `./App <command>` runs a command |
| `Cube\Console`, `getHelp()` | `Cube.Cli`, `Description`: a `Cube.Console` namespace would hide `System.Console` inside Cube |
| `Console::print()`, colors, prompts | `Terminal.Print()`, `PrintError()`, `Table()`; no colors, and no prompt: a missing argument aborts |
| `Console::chooseApplication()` | the project found above the binary, or `--directory` and `--namespace` |
| `web:serve` runs `php -S` | runs Kestrel in the same process |
| `unix:serve`, one request at a time with `RequestContext` | concurrent requests, each in its own scope; `Router::require()` files are routes declared in C# |
| `configuration:cache`, `test` | dropped: nothing to cache, and `dotnet test` runs the tests |
| `PHPGlobalSession` (PHP's own sessions, by default), `RedisSession` | `MemorySessionStore` by default, `DatabaseSessionStore`, `RedisSessionStore` |
| `MemorySession`, a session per request | `new Session()` outside a request is that: nothing stored without a cookie |
| the session cookie named after the project path | `cube_session`, set by `SessionConfiguration(cookieName)` |
| `Straw`, `HasScopedSession` | `Session.Namespace(name)` |
| `LocalDiskCache` by default, `RedisCache` | `MemoryCacheDriver` by default, `LocalDiskCacheDriver`, `RedisCacheDriver` |
| cached values `serialize()`d, Redis entries signed with `SignedPayload` | JSON, not signed: deserializing into a type cannot instantiate other classes |
| `Cache::getReference()`, `try()`, a creation date given to `set()` | dropped: a value is a JSON copy, and `Get(key, false)` is `try()` |
| `Events` with listeners declared in `Requires/` files | `EventDispatcher.Instance`, with listeners in discovered `EventListener` classes |
| `SomeEvent::on($callback)` | `events.On<SomeEvent>(callback)` |
| `LegacyEncryption`, the AES-256-CBC format before `v2:` | not ported: only the `v2:` format is read |
| `RememberMe::register()` calls `setcookie()`, often from a `LoggedInUser` listener | `Register(user, response)` returns the response with its cookie |
| `forget($request)` | `Forget(request, response)` |
| `UserRegisterConfiguration`, durations in seconds | `RememberMeConfiguration`, `TimeSpan` |
| a `Throttle` subclass per limiter | `Throttle<TLimiter>`, nothing to subclass |
| `limit()`, `window()` in seconds | `Limit`, `Window` as a `TimeSpan` |
| `IdentityProvider`, `GrantType`, `ResponseType`, `IdentityProviderClient` | `AuthorizationCodeProvider` alone, its `HttpClient` from `CreateClient()` |
| `authorize()`, `identify()`, `callback()` | asynchronous: they call the provider over HTTP |
| `UserStorage extends Storage`, the trait `UserComponent` in `Env` | `UserStorage<TSelf>` holding its `Storage`, `UserComponent<TSelf>` in `Security`, which `Env` must not know |
| the user directory named after the MD5 of the user id | after its SHA-256 |
| `password_verify()` | BCrypt.Net-Next, which reads the same `$2y$` hashes |
| `AuthenticationProvider`, `VerifiesCredentials`, `VerifiesBearerTokens` | `IAuthenticationProvider`, `IVerifiesCredentials`, `IVerifiesBearerTokens` |
| `userId()` answers `false` when nobody is logged | `UserId()` answers `null` |
| `AuthenticationMiddleware`, static, `getUserPermission()` | `AuthenticationMiddleware<TSelf>`, an instance, `GetUserPermissions()` |
| no CSRF protection | `CrossOriginProtection` and `SameSite=Lax` |
| `Upload->error`, PHP's upload error codes | none: a broken or oversized form fails the request before the route runs |
| `Upload->move()` into `Storage/Uploads` by default | the same; `Move(directory)` is a child of `Storage`, `Move(storage)` any `Storage` |
| `getUploads()`, `upload()`, `uploads()` | `Uploads`, `GetUpload()`, `GetUploads()` |
| MIME types from `finfo` | from the extension, or from the first bytes of a known format |
| `StaticServer` refuses `.php` files | refuses dot segments only: a .NET application ships no sources there |
| `Autoloader::getAssetsFiles()` | the `directories` of the `AssetServer`, `Assets` by default |
| `Storage` over a `StorageDriver`, `LocalDiskDriver` | `Storage` on the local disk: no second driver, so no abstraction |
| `Queue`, `__invoke(...$args)`, `serialize()` | `JobQueue<TItem>`, `Handle(TItem)`, JSON: `Queue<T>` would clash with `System.Collections.Generic` |
| `Queue::queue()`, `queueIn()` static | `Push()`, `PushIn()` on an injected queue |
| `onError()` answering `true`, a number or `false` | `OnError()` answering `TimeSpan.Zero`, a delay or `null` |
| `LocalDiskQueueDriver` by default | `MemoryQueueDriver` by default, `DatabaseQueueDriver`, `RedisQueueDriver`; no disk driver |
| Redis jobs signed with `SignedPayload` | not signed: JSON into a typed item cannot instantiate other classes |
| `cube:queue --log` | the `Logger`, always |
| `schedule()`, `everyMinute()` in `Schedules/` files | a discovered `Schedule` class calling `scheduler.Add()` |
| a task `[Class::class, 'method']` or an invokable class | a method group, static or instance |
| times in the application timezone | local time of the server |
| `websocket:serve`, Ratchet on its own port, `Broadcast` over HTTP | the HTTP process and port, `Emit()` through a relay: in memory, or Redis across instances |
| `BroadcastConfiguration`, `broadcastSecret`, the internal HTTP port | `WebsocketConfiguration(relay)`: Redis carries the emits, no port to open |
| `Channel::authorize()` with the PSR request | `Authorize()` with a `Request`, returning a `Task` |
| `lockParams()`, `redirect()` | dropped: `GetPath()` builds a path, and the websocket origin is the application |
| a refused origin or an unknown path closes the connection | answers `403` or `404` before the upgrade |
| `ModelAPI` | not ported |
| `$model::factory()`, Faker | `Product.Factory()`, Bogus; a discovered `ModelFactory<TModel>` subclass replaces the generic one |
| `ModelResource::of()`, static | `Of()` on an injected resource |
| `Cube\Data\OpenAPI`, `OpenAPIGenerator` | `Cube.Web.OpenApi`, `OpenApiGenerator`: it reads the routes |
| `#[Nullable]`, `#[Optional]` on a resource | `[NullableKeys]`, `[OptionalKeys]`: `Nullable` would hide `System.Nullable` |
| `#[ObjectResponse]` given a `DataToObject` class | `[ObjectResponse(typeof(T))]`, any type, described by reflection |
| `#[RawResponse]` given a PHP array | `[RawResponse(Json = "...")]`, a JSON text |
| closures are left out of the document | lambdas too, unless they carry `[Endpoint]` |
| `models:to-types` names a type after its table, dates as `Date` | after its class, dates and decimals as `string`, as the JSON holds them |
| `CubeTestCase` copies a migrated SQLite file, `TestContext` swaps the global instances | an in-memory copy, provided in the test's own scope: tests can run in parallel |
| `$this->get()` returns a `ResponseAssert` | `await Get()`: the router is asynchronous |
| an assertion per status code | the common statuses, `AssertStatus()` for the others; a failure shows the body instead of logging it |
| each request starts without cookies | the cookies a response sets are sent with the next requests |
| `DataToObject`, `AutoDataToObject`, `#[ArrayOf]` | plain records read by `System.Text.Json`: nothing to inherit |
| nested DTO classes in a sub-namespace per parent | records named after their parent and key, in one namespace: a namespace cannot share a type's name |
| `make:dto` asks the sample and the name when missing | aborts: there are no prompts |
| the generated client extends `HttpClient`, returns a `Response` for lists and scalars | a class over `System.Net.Http.HttpClient`, async, typed for every JSON answer |
| an endpoint class extending the schema class | the schema record itself: a record is sealed |
| server variable enums | strings in the configuration |

## Contributing

- Every feature or fix ships with a test in `Cube.Tests`, which mirrors the `Cube` folders.
  AI-assisted code is welcome, as long as its tests exist and pass.
- The build treats warnings as errors, and a namespace that does not match its folder fails it
  (rule IDE0130).
- Tests run in parallel: swap ambient instances with `WithInstance`, never by changing the
  application scope.
- Test routing through `new Router(new RouterConfiguration(loadControllers: false))` and
  `router.Route(new Request(...))`: no HTTP server is needed. `Server.Handle()` takes a
  `DefaultHttpContext`.
- `Cube.IntegrationApp` is a small shop (customers, products, purchases) using every discovered
  part of the framework: controllers, a configuration source, migrations, generated models, a
  middleware, requests, an event listener, a queue, a schedule and a channel.
  `Cube.IntegrationApp.Tests` drives it through `Cube.Testing`, end to end. A change to a feature
  an application relies on should show there too. Its `Models/*.g.cs` are those `models:generate`
  writes from its migrations, and a test fails when they drift apart: after changing a migration,
  run `dotnet run --project Cube.IntegrationApp -- migrate:migrate` from an empty directory.
- Database tests take the `TestDatabases` class fixture: `databases.Get(driver)` answers a database
  of its own with a fresh schema, created under a random name and dropped after the class. Theories
  over `TestDatabases.Drivers` run on the three engines, and skip MySQL and Postgres in
  `make test-unit`.
