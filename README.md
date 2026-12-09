# cube-cs

cube-cs is a C# port of [Cube](https://github.com/yonis-savary/cube), a back-end-only web framework.
It keeps Cube's philosophy: database-first, registration derived from the code, typed
configuration, full IDE support without magic, and short readable code. It targets .NET 10.

> [!WARNING]
> cube-cs is a pre-release. It comes with no guarantee and is not production-ready: its API can
> change in any version, breaking changes included.

[ROADMAP.md](./ROADMAP.md) lists what is left to build, and [the documentation](./docs/README.md)
describes every subsystem.

## Quick start

cube-cs is not published to NuGet: your application embeds it as a git submodule and builds it
with your code:

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
```

One binary serves the web and runs the commands. Here is the whole `Program.cs`, and a controller,
discovered because it exists:

```csharp
return Cube.Cli.CommandLine.Run(args);

public sealed class ProductController : Controller
{
    public override void Routes(Router router) => router.AddRoutes(
        Route.Get("/products", List),
        Route.Get("/products/{int:id}", Read));

    static Task<IReadOnlyList<Product>> List() => Product.Select().FetchAsync();   // 200, a JSON array

    static Product Read(Request request, Product product) => product;              // 404 when no product has this id
}
```

```sh
./App web:serve 8000                    # serves the application on localhost:8000
./App migrate:migrate                   # applies the migrations, then generates the models
./App cube:help                         # lists the commands
```

[Installation](./docs/01-installation.md) goes further.

## Features

| Area | Provides |
|---|---|
| [Kernel](./docs/03-applications-and-discovery.md) | discovery, [dependency injection](./docs/04-dependency-injection.md), [components and scopes](./docs/05-components.md), [typed configuration](./docs/02-configuration.md), [events](./docs/07-events.md), [logging](./docs/08-logging.md), [commands](./docs/09-commands.md) |
| [HTTP](./docs/10-routing-and-middlewares.md) | routes and middlewares on Kestrel, [validated requests](./docs/11-requests-and-validation.md), [responses and files](./docs/12-controllers-and-responses.md), [OpenAPI and TypeScript types](./docs/13-api-documentation.md), [an HTTP client restricted to public addresses on demand](./docs/30-http-client.md), [a unix socket server](./docs/31-unix-socket-server.md) |
| [Data](./docs/14-database-and-queries.md) | SQLite, MySQL and Postgres, sync and async; [migrations](./docs/15-migrations.md), [models generated from the schema](./docs/16-models.md), [factories and resources](./docs/17-factories-and-resources.md), [records and clients from JSON and OpenAPI](./docs/18-data-transfer-objects.md) |
| [Security](./docs/21-authentication.md) | [sessions](./docs/20-sessions.md), authentication, [remember me](./docs/23-remember-me.md), [single sign-on](./docs/24-single-sign-on.md), [rate limiting](./docs/25-rate-limiting.md), [encryption](./docs/26-encryption.md) |
| Background work | [storage and cache](./docs/19-storage-and-caching.md), [queues](./docs/28-queues.md), [schedules](./docs/27-schedules.md), [websockets relayed across instances](./docs/29-websockets.md) |
| [Testing](./docs/32-testing.md) | `Cube.Testing` calls your routes without an HTTP server |

## Building cube-cs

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

## Contributing

- Every feature or fix ships with a test in `Cube.Tests`, which mirrors the `Cube` folders.
  AI-assisted code is welcome, as long as its tests exist and pass.
- A feature or a changed behaviour updates its page in `docs/`, following
  [guidelines/documentation.md](./guidelines/documentation.md).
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
