# Roadmap

What is left to build in cube-cs, features first, then tests.

## Features

- **Application test harness**: port `CubeTestCase` (a fresh database per test), `ResponseAssert`
  and the `Get()`/`Post()`/`GetJson()` helpers, calling `Router.Route()` without an HTTP server.
- **`DateTimeConfiguration`**: dates stored in UTC and the application timezone, as Cube PHP now
  does. Today cube-cs stays in UTC and the scheduler follows the local time of the server.
- **`cube:dispatch`** and **`unix:serve`**.
- **A relay between instances** for the websocket `Emit()`, which only reaches the clients of its
  own process.
- **Queue workers and the scheduler inside the web process**, next to the `cube:queue` and
  `routine:launch` commands.
- **An async API** for `Database` and `Query`.
- **Documentation**: one page per subsystem in `docs/`, following the rules of Cube's, out of the
  README.
- **NuGet**: a GitHub Action running `dotnet pack`, once the API is stable.

## Tests

- **A sample application tested in-process**: a `Cube.IntegrationApp` project (controllers, models,
  migrations, queues, schedules, channels), driven by a test project through the router and the
  harness above. It checks discovery and behaviour end to end, and runs with `make test`.
- **An installation test**: copy an application skeleton referencing the framework into a
  temporary directory, then run `dotnet build`, `./App migrate:migrate`, `./App models:generate`
  and `./App web:serve` answered over HTTP. Slower, so in its own target (`make test-install`).
- **CI**: a GitHub Actions workflow starting the `compose.yml` services and running `make test`,
  then the installation test. The repository has none yet.
