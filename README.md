# cube-cs

**A database-first, back-end web framework for .NET 10, where everything is discovered from your
code.**

[![CI](https://github.com/yonis-savary/cube-cs/actions/workflows/ci.yml/badge.svg)](https://github.com/yonis-savary/cube-cs/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](./LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

> [!WARNING]
> cube-cs is a pre-release. It comes with no guarantee and is not production-ready: its API can
> change in any version, breaking changes included.

## Why cube-cs

- **Database-first.** Your database is the reference: start from an existing schema and generate
  its models, without renaming a table, a column or a key.
- **Discovered, not registered.** A controller, a migration, a queue or a schedule works because it
  exists: there is no list to keep in sync.
- **Typed configuration.** Configuration is C# objects, checked by the compiler.
- **Full IDE support, without magic.** Routes point to methods, services are resolved by their
  type and configuration is made of classes: the compiler and the IDE see all of it.
- **One binary.** The same executable serves the web, runs the migrations and processes the
  queues.

## A taste

A migration describes a table:

```csharp
public sealed class M2026_12_01_090100_CreateProduct : Migration
{
    public override void Up(Plan plan, Database database) =>
        plan.Create("product", [
            ModelField.Id(),
            ModelField.String("name", 100).NotNull().Unique(),
            ModelField.Decimal("price", 10, 2).NotNull(),
            ModelField.Integer("stock").NotNull().Default(0),
        ]);

    public override void Down(Plan plan, Database database) => plan.DropTable("product");
}
```

`./App migrate:migrate` applies it, then generates the `Product` model from the schema. A request
declares its rules, and a controller is discovered because it exists:

```csharp
public sealed class StoreProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price"] = Param.Float().IsBetween(0.0, 100_000.0),
        ["stock"] = Param.Integer().IsBetween(0L, 10_000L).Optional(),
    });
}

public sealed class ProductController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(
        Route.Get("/products", List),
        Route.Get("/products/{product}", Show),
        Route.Post("/products", Store));

    // 200, a JSON array
    static Task<IReadOnlyList<Product>> List() => Product.Select().Order("name", "ASC").FetchAsync();

    // 404 when no product has this id
    static Product Show(Request request, Product product) => product;

    // 422 with the errors when the request breaks its rules
    static async Task<Response> Store(StoreProductRequest request) =>
        Response.Created(await Product.FromDictionary(request.Only(["name", "price", "stock"])).SaveAsync());
}
```

The whole `Program.cs`:

```csharp
return Cube.Cli.CommandLine.Run(args);
```

## Features

| Area | Provides |
|---|---|
| [Kernel](./docs/03-applications-and-discovery.md) | discovery, [dependency injection](./docs/04-dependency-injection.md), [components and scopes](./docs/05-components.md), [typed configuration](./docs/02-configuration.md), [events](./docs/07-events.md), [logging](./docs/08-logging.md), [commands](./docs/09-commands.md) |
| [HTTP](./docs/10-routing-and-middlewares.md) | routes and middlewares on Kestrel, [validated requests and chunked uploads](./docs/11-requests-and-validation.md), [responses and files, with ranges for seeking](./docs/12-controllers-and-responses.md), [OpenAPI and TypeScript types](./docs/13-api-documentation.md), [an HTTP client restricted to public addresses on demand](./docs/30-http-client.md), [a unix socket server](./docs/31-unix-socket-server.md) |
| [Data](./docs/14-database-and-queries.md) | SQLite, MySQL and Postgres, sync and async; [migrations](./docs/15-migrations.md), [models generated from the schema](./docs/16-models.md), [factories and resources](./docs/17-factories-and-resources.md), [records and clients from JSON and OpenAPI](./docs/18-data-transfer-objects.md) |
| [Security](./docs/21-authentication.md) | [sessions](./docs/20-sessions.md), authentication, [remember me](./docs/23-remember-me.md), [single sign-on](./docs/24-single-sign-on.md), [rate limiting](./docs/25-rate-limiting.md), [encryption](./docs/26-encryption.md) |
| Background work | [storage and cache](./docs/19-storage-and-caching.md), [queues](./docs/28-queues.md), [schedules](./docs/27-schedules.md), [websockets relayed across instances](./docs/29-websockets.md) |
| [Testing](./docs/32-testing.md) | `Cube.Testing` calls your routes without an HTTP server |

## Getting started

cube-cs is not published to NuGet: your application embeds it as a git submodule, pinned to a
version, and builds it with your code.

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
git -C lib/cube checkout v0.1.0
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
```

```sh
./App web:serve 8000                    # serves the application on localhost:8000
./App migrate:migrate                   # applies the migrations, then generates the models
./App cube:help                         # lists the commands
```

[Installation](./docs/01-installation.md) goes further, and [the documentation](./docs/README.md)
describes every subsystem.

## Versions

Each version is a git tag. Your application's repository records the version it uses, and moves to
another by checking out its tag in the submodule. [CHANGELOG.md](./CHANGELOG.md) lists what changed
in each version, and for every breaking change what to change in your application.
[ROADMAP.md](./ROADMAP.md) says what comes next.

## Contributing and security

Read [CONTRIBUTING.md](./CONTRIBUTING.md) to build cube-cs, run its tests and propose a change.
Report a vulnerability privately, as [SECURITY.md](./SECURITY.md) explains.

## License

cube-cs is released under the [MIT license](./LICENSE).

## Coming from Cube PHP

cube-cs started as a port of [Cube](https://github.com/yonis-savary/cube), the PHP framework whose
philosophy it keeps. An application moving from Cube PHP to cube-cs keeps its database, but some
data needs a migration:

| What | Breaking change | What to do |
|---|---|---|
| Passwords | bcrypt hashes (`$2y$`) no longer verify: cube-cs hashes with PBKDF2-HMAC-SHA512, in 84 characters | widen the password column to at least 84 characters, and have every user reset their password |
| Migrations | a migration is recorded under its class name, where Cube PHP recorded its file name | rename the recorded rows (`UPDATE <migration table> SET name = 'CreateCarrier' WHERE name = '2025_12_01_120000_create_carrier.php'`), or override `Name` with the file name |
| Sessions | sessions last one hour of inactivity, instead of 24 minutes | give the store a `lifetime` to keep another duration |
| `.env` | values stay as written (`true` is no longer `"1"`, `null` no longer `""`), and process variables win over the file | compare `Env()` values with the words your `.env` holds, and remove from the process environment what the file must set |

Encrypted values keep their format: cube-cs decrypts what Cube PHP encrypted with the same `APP_KEY`.
