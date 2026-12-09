# Contributing to cube-cs

Thank you for helping. The rules below keep the framework consistent; the
[`guidelines/`](./guidelines) folder details the commits, the documentation and the changelog.

## Building and testing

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

## Rules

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
