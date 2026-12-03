# Roadmap: rebuilding Cube in C#

This document sums up the study of a port of Cube (PHP) to C#, what a proof of concept validated,
and the biggest changes ahead. For now cube-cs is a POC: a client application embeds it as a git
submodule and builds it with its own code.

## Why C#

Rust, Go and C# were weighed against Cube's four rules: back-end only, no useless abstraction
layer, full IDE support without magic, short readable code.

| | For | Against |
|---|---|---|
| **Go** | Very large standard library, static binary, fast builds | No generic methods: `Bunch.Map<U>()` is impossible. No runtime discovery, so code generation is mandatory. |
| **Rust** | The best generic typing, compile-time injection through traits | No reflection, complex async, hundreds of crates, slow builds |
| **C#** | Reflection (discovery and an `Injector` almost as they are), reified generics, `partial class`, static abstract members (`TSelf.Table`), large standard library | An image of about 180 MB, a runtime to keep up to date |

C# is the most faithful port: discovery by scanning, injection by reflection and the model as a
descriptor carry over without changing the philosophy.

## What the POC validated

The POC runs on .NET 10 (LTS until November 2028), in an `aspnet:10.0-alpine` image. Kestrel is only
the HTTP transport: routing, injection and validation are Cube's own.

| Cube PHP | POC |
|---|---|
| `Autoloader::classesThatExtends()` | `Core/Autoloader`: scans the application and framework assemblies |
| `Injector` | `Core/Injector`: same resolution order, a validated `Request` (422), a `Model` found by slug (404) |
| `Component`, `getInstance()`, `withInstance()` | `Component<TSelf>`: one `Instance` per request, `[Shared]` for one per process |
| *(PHP starts from scratch on every request)* | `Core/Scope`: one `AsyncLocal` scope per request, which survives `await` |
| `Bunch` | `Bunch<T>`: `Map<TResult>`, `GroupBy<TKey>`, `Reduce<TResult>`, typed end to end |
| `Model` + `ModelField` | `Model<TSelf>` + `IModelDescriptor`, `partial class`: generated `Product.g.cs`, hand-written `Product.cs` |
| `Query` + `QueryBuilder` | `Data/Sql`: `SelectStatement`, `InsertStatement`, `UpdateStatement` rendered by `SqliteQueryBuilder` |
| `Http\Rules\Param` | `Web/Http/Rules`: validation steps, composite `ObjectParam`/`ArrayParam`, a `Missing` sentinel |
| `Route::get(..., [X::class, 'm'])` | `Route.Get(..., Method)`: a method group checked at compile time |

The Docker build takes about 4 s once packages are cached. The POC's only NuGet dependency is
`Microsoft.Data.Sqlite`.

### Measurements

The measurements compare against Cube PHP tuned as in production: php-fpm, opcache, APCu, cached
autoloader, 16 workers. Each server was capped at 4 CPUs and loaded with `wrk`, the same
application running on both sides.

| Scenario | Cube PHP | Cube PHP, persistent PDO connections | POC |
|---|---|---|---|
| `ping`, requests/s | 3,167 | – | 120,858 |
| nested JSON validation, requests/s | 1,705 | – | 82,964 |
| SQLite, read by id, requests/s | 1,290 | 1,448 | 58,390 |
| SQLite, list of 50 rows, requests/s | 828 | 930 | 15,319 |
| SQLite, insert, requests/s | 94 | 366 | 104 |
| latency of a single read by id | 1.28 ms | 0.83 ms | 0.07 ms |
| memory after the load | 40 MB | | 42 to 48 MB |

- **The gain is real in capacity**, 10 to 50 times more requests per CPU. A user barely notices it,
  since a single Cube request takes about 1 ms.
- **Much of the gap comes from php-fpm**, which reruns the bootstrap on every request, more than
  from the language.
- **On SQLite writes, the disk is the limit.** The POC is even slower than PHP with persistent
  connections (see [Open leads](#open-leads)).

## The biggest changes ahead

Ordered from the most structural to the most mechanical.

### 1. From one process per request to a long-lived process

This change needs the most thought. In PHP, every state vanishes at the end of the request. In C#,
it survives, and concurrent requests share it.

- **Every `Component` must be classified**: owned by one request (`Session`, the authenticated
  user, `Request`) or shared (`Router`, `Database`, `Logger`, caches). `[Shared]` marks the second
  kind. Every shared component must be thread-safe.
- **Static state must be hunted down**, as it no longer resets between requests. In PHP a
  `static $cache` is harmless. In C# it leaks between requests, or races between threads.
- **The per-request scope relies on `AsyncLocal`.** Two concurrent requests each keep their own
  instances, across `await` too.
- **`withInstance()` opens a child scope** instead of replacing a global instance, which keeps
  parallel tests apart.

### 2. Discovery and applications

- **Discovery reflects over assemblies.** The class index cache and its APCu snapshot are no longer
  needed: the scan runs once, at startup.
- **`new Applications('App')` becomes one assembly per module**: each module is a project the
  application references.
- **Only `Assets/` stays read by path**, as real files copied next to the binary at build time.
  `Routes/`, `Requires/` and `Migrations/` become compiled classes.
- **In C# the folder does not set the namespace**, unlike PSR-4. To keep "folder = namespace =
  concern", rule IDE0130 is enabled as an error in `.editorconfig`.
- **Native AOT restricts reflection.** Should it become desirable, discovery would have to move to
  source generators. It is not planned.

### 3. Injection

- **The constructor with the most parameters wins.** The POC showed the consequence: a
  `Database(string path)` next to a `Database()` breaks injection. Cube's rule therefore applies:
  one constructor, optional nullable parameters, defaults resolved at the top of the body.
- **Route callbacks keep Cube's convention**: the request first, then one parameter per slug. A
  misplaced parameter raises an error stating what is expected.

### 4. Models and generation

- **`partial class`**: `models:generate` rewrites `Product.g.cs` entirely, and `Product.cs`
  belongs to the developer. Everything `Table::generateInto()` does today to keep hand-written code
  goes away: recovering methods without `#[Generated]`, recovering traits, keeping the order of
  `use` statements. The `#[Generated]` attribute goes with it.
- **Properties become real and typed**, nullability included. They replace `__get`/`__set` and the
  `@property` docblocks. The data stays in `Data` and `Original` for change tracking.
- **Every generated file must start with `#nullable enable`.** C# treats `.g.cs` files as generated
  and disables nullability in them by default.
- **`IModelDescriptor` is made of static abstract members** (`Table`, `PrimaryKey`, `Fields`), which
  gives `Query<TModel>` and `Product.Find()` without casts.
- **Relations become generic**: `HasOne<Agency>` and `HasMany<Product>`. `with()`,
  `load()`/`loadMissing()` and `RelationTree` remain to port.
- **`ModelField` stays the single descriptor**, projected into validation (`ToObjectParam()`, done
  in the POC), the migration schema, the TypeScript types and OpenAPI.

### 5. SQL

- **One builder per engine.** SQLite is done in the POC; MySQL and Postgres remain, each answering
  `Supports(driver)` as today.
- **Each engine adds a dependency**: `Microsoft.Data.Sqlite`, `MySqlConnector`, `Npgsql`. The .NET
  standard library has no driver.
- **Ported in steps 3 and 4**: joins, nested transactions, migration dry runs (`DryRunPlan`) and
  `Migration\Plan` for the three engines.
- **Decimals must be coerced on the way out**: `Microsoft.Data.Sqlite` binds a `decimal` as `TEXT`.
  cube-cs converts it to `double` in `SqliteBuilder`.
- **A class must not be named after its namespace.** A `Database` class inside `Cube.Data.Database`
  makes the name ambiguous elsewhere: the POC puts everything in `Cube.Data.Sql`.

### 6. Configuration

- **`cube.php` becomes a compiled `ConfigurationSource`** returning the same list of
  `ConfigurationElement`. It is typed, and there is no configuration cache to invalidate anymore:
  `configuration:cache` goes away.
- **`env()` stays the source of environment-specific values.**

### 7. Websockets

This is where the architecture simplifies the most. They run **inside the HTTP process**.

- **Kestrel handles websockets natively**, in the same process and on the same port as HTTP.
  Ratchet and ReactPHP, two of Cube's five dependencies, go away.
- **`emit()` becomes an in-memory call.** `BroadcastConfiguration`, the shared secret, the internal
  HTTP port and `LocalBroadcast` go away.
- **Each connection is an asynchronous loop.** A slow `OnMessage()` or `Authorize()` no longer
  blocks every client, as it does in Ratchet's event loop.
- **Several instances need a shared relay** (Redis pub/sub, or Postgres `LISTEN/NOTIFY`), since an
  in-memory `emit()` only reaches the local instance.
- **A deployment drops the connections.** Clients must reconnect. The Tower connector already does;
  the front end remains to check.
- **Plain websockets rather than SignalR**, to keep the current JSON protocol without rewriting the
  clients (Tower's front end, `tower-connector.pyz`).

### 8. CLI, queues, scheduling

- **One binary** replaces `Public/index.php` and `do`: `./App` serves the web, `./App cube:help`
  runs the CLI.
- **Commands stay discovered** by extending `Command`, with the same `scope:name` naming derived
  from the namespace.
- **Queue workers and the scheduler** can run in the background of the same process, or stay
  commands run in a dedicated container.

### 9. The rest to rewrite

- **Application security**: sessions, CSRF, `Authentication`, uploads and `StaticServer` are done
  (step 6); `RememberMe`, the cache, events, encryption, rate limiting and single sign-on followed
  (step 6b).
  - Password hashing uses BCrypt.Net-Next: the standard library has PBKDF2, but not bcrypt, which
    the hashes stored by Cube PHP need.
  - For `encrypt`/`decrypt`, `AesGcm` is in the standard library.
- **Global helpers** (`Cube\env`, `debug`…): static classes, with `global using static` to keep
  calls short.
- **Views**: none. Cube is back-end first: a response is data, or at most an asset file (HTML, CSS,
  JS) served as it is. No templating.
- **Logger**: `Microsoft.Extensions.Logging`, the industry standard, shipped with ASP.NET. Its
  templated messages with a context map are what Cube's logger already does.
- **Events, OpenAPI, DTOs, `models:to-types`**: projections of the descriptor, to port once models
  are stable. `ModelAPI` is not ported.

### 10. Tests and documentation

- **xUnit v3**, on Microsoft.Testing.Platform. Test classes run in parallel natively, which
  replaces ParaTest.
- **The `CubeTestCase` harness** (a fresh database per test, `get()`/`post()` returning a
  `ResponseAssert`) can call `Router.Route()` directly, without an HTTP server.
- **Documentation** is written in English, in the README for now, then page by page in `docs/`
  with the same rules as Cube's.

## Distribution

While cube-cs is a POC, the client application embeds it as a **git submodule** and builds it with
its own code:

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
```

- **The framework is changed and tested in place**, from the application.
- **The Docker build needs the submodule in its context**: `git submodule update --init` before
  `docker build`, and `submodules: true` in the CI checkout.
- **NuGet comes once the API is stable.** A GitHub Action will run `dotnet pack` then
  `dotnet nuget push` on a tag. Two points to plan for:
  - a published version is immutable, there is no equivalent of `dev-main`;
  - the name `Cube` is probably taken, hence a prefix such as `YonisSavary.Cube`.

  The application will only have to replace its project reference with a package reference.

Here is the target layout of a client application:

```
my-project/
├── lib/cube/                   # cube-cs submodule
├── App/
│   ├── App.csproj              # references lib/cube/Cube/Cube.csproj
│   ├── Program.cs              # web and CLI, one binary
│   ├── CubeConfiguration.cs    # the ConfigurationSource, ≈ cube.php
│   ├── Controllers/  Requests/  Commands/  Channels/  Migrations/
│   ├── Models/                 # Product.g.cs (generated) + Product.cs (hand-written)
│   └── Assets/                 # copied next to the binary
├── App.Tests/
├── Storage/                    # a volume, never in the image
├── Dockerfile                  # sdk → publish, then aspnet
└── compose.yml
```

## Security and operations

- **Kestrel has its own vulnerabilities**, such as CVE-2025-55315 (request smuggling, scored 9.9),
  but it is managed code: memory corruption, possible in nginx and php-fpm which are written in C,
  is practically ruled out.
- **The runtime lives in the base image**: rebuilding it every month, after Patch Tuesday, picks up
  the fixes without touching the code. An AOT or self-contained build would also require
  recompiling the application.
- **Keep `TreatWarningsAsErrors`.** The NuGet audit blocked the POC build on
  `Microsoft.Data.Sqlite` 10.0.0, because of CVE-2025-6965 in its native SQLite. 10.0.15 fixes it.
- **Keep a reverse proxy in front**, for TLS and rate limiting, and keep Kestrel's default limits
  (request body, headers, timeouts).

## To report on Cube PHP

These were found while measuring. They concern today's Cube, regardless of the port.

- **`Database` always prefixes the SQLite path with `Storage`**, even an absolute one:
  `/data/cube.sqlite` gave `unable to open database file`. To fix, or to document if intended.
- **Persistent PDO connections matter a lot with SQLite.** Without them, each request closes the
  last connection, and SQLite checkpoints then deletes its WAL every time. With
  `pdoOptions: [PDO::ATTR_PERSISTENT => true]`, an insert drops from 21 ms to 4.3 ms. Worth
  documenting, or enabling by default for SQLite.

- **A `{datetime:...}` slug never matches a real client.** Its format holds a space, which a client
  sends as `%20`, and `Route::match()` compares the raw `REQUEST_URI`. cube-cs decodes the path
  before matching, except `%2F` and `%25`.
- **A raw-regex slug with its own groups shifts the slug values**, from reading the code (not run):
  `matchPath()` reads the captures by position, so `{(fr|en):lang}` adds a group and the next slug
  receives the wrong value. cube-cs names its groups.
- **A `405` carries no `Allow` header**, which RFC 9110 requires. cube-cs sends it.
- **`AnyKeyObjectParam` keys its errors `"{key}.{subKey}"`**, where `ObjectParam` uses the child key
  alone: the two shapes answer differently-keyed errors.
The five below come from reading the PHP source while porting step 3, not from running it.

- **`HasOne::bind()` reloads the bound model before saving it**: binding an unsaved model, as
  `new Product(['agency' => [...]])` does, throws on `reload()`. cube-cs saves it directly.
- **`Model::reload()` reloads every referenced model**, unsaved ones included, which throws. cube-cs
  skips the models that are not persisted.
- **`HasOne::load()` with a null foreign key runs `WHERE id IS NULL`**, which can match a row whose
  key is null. cube-cs answers `null` without a query.
- **`Param::model()` reports `got null`**: its transformer runs before its check, so the message
  shows the missing model instead of the key. cube-cs checks the key first.
- **`UPDATE ... LIMIT` is rendered for every engine**, while only MySQL accepts it (and SQLite when
  compiled for it). The same goes for the multi-table `UPDATE a, b` of a joined update.

These come from reading the PHP source while porting step 4, not from running it.

- **`PostgreSQL::alterColumn()` renders `ALTER COLUMN x SERIAL`** for an auto-increment primary
  key, which Postgres refuses: `SERIAL` only exists in a column definition. cube-cs alters the type
  to `INTEGER`, which keeps the sequence as the default.
- **The Postgres adapter generates a `DECIMAL` column as a float**: Postgres reports it as
  `numeric`, which `SQLITE_TYPES` maps to `FLOAT`.
- **The Postgres adapter finds a primary key only by a default naming an `id_seq` sequence**: a
  key without a sequence (a uuid, a code) is missed, and so is a sequence named otherwise. cube-cs
  reads the `PRIMARY KEY` constraint.
- **The SQLite adapter leaves stored generated columns out**: it keeps `hidden` 0 and 2 from
  `PRAGMA table_xinfo`, while a `STORED` generated column is `hidden` 3.
- **The MySQL plan wraps only a `JSON` default in parentheses**: MySQL, from its documentation,
  also refuses a literal default on a `TEXT` column. cube-cs wraps both.
- **The adapters read neither the length of a `VARCHAR` (SQLite, MySQL), nor the precision of a
  `DECIMAL`, nor the `ON DELETE` of a foreign key**: a regenerated model loses them. cube-cs reads
  them.

## Open leads

- **SQLite inserts slower than PHP with persistent connections** (7.6 ms against 4.3 ms
  sequentially, 104 against 366 requests/s under load). What is verified: a single flush per insert
  on both sides, but the SQLite bundled by the .NET driver calls `fsync`, Debian's calls
  `fdatasync`. That is probably not the whole explanation. Under load, the way the driver waits for
  the write lock is suspect, but unverified. Two leads: a single write lock in `Database`, or the
  system SQLite.
- **Websockets are not measured**: measure against Ratchet the latency of an `emit()` to 1,000 then
  10,000 connected clients, and the memory per connection.
- **FrankenPHP worker mode is not tested.** It would keep Cube PHP in memory between requests, and
  close part of the performance gap without rewriting the framework.

## Decisions

| Question | Decision |
|---|---|
| Views | No templating. Responses are data, or at most asset files (HTML, CSS, JS). |
| Test framework | xUnit v3, on Microsoft.Testing.Platform |
| Websockets | Inside the HTTP process |
| Logger | `Microsoft.Extensions.Logging` |
| AI | Allowed, as long as tests are written and pass |
| Language | Code and documentation in English |
| Sessions | In memory by default, in the database with `DatabaseSessionStore` |
| Password hashing | BCrypt.Net-Next, to keep verifying the hashes of Cube PHP |
| CSRF | `SameSite=Lax` cookies and an `Origin` / `Sec-Fetch-Site` check, no token |
| Queue items | Typed (`JobQueue<TItem>`), stored as JSON |
| Queue drivers | In memory by default, database and Redis |
| Queue workers, scheduler | Commands, as in Cube PHP: `cube:queue`, `routine:launch` from the crontab |
| Scheduled tasks | Declared by discovered `Schedule` classes |
| Cache drivers | In memory by default, local disk and Redis |
| Event listeners | Discovered `EventListener` classes, registered on the default `EventDispatcher` |
| Remember-me cookie | Returned explicitly: `Register(user, response)`, no cookie queued behind the caller's back |
| Encryption format | Cube PHP's `v2:` (AES-256-GCM, HKDF key), without the legacy CBC decryption |
| `ModelAPI` | Not ported |
| DTOs | Plain records read by `System.Text.Json`, no base class |
| Fake values | Bogus |
| TypeScript dates | `string`, as the JSON holds them |

## Order

1. **Kernel** — *done*: `Autoloader`, `Scope`, `Component`, `Injector`, typed configuration
   (`ConfigurationElement`, `ConfigurationSource`), `AppEnvironment` and the environment helpers,
   with their tests.
2. **HTTP** — *done*: `Server` on Kestrel, `Request`, `Response`, `Router`, `Route`, `RouteGroup`,
   middlewares (`RouterCallStack`), `WebApi` and `Controller`, validation rules, CORS and security
   headers, error handling, `Logger` on `Microsoft.Extensions.Logging`, with their tests. Left for
   later: a `Model` slug and `Param.Model()`/`Param.Exists()` (step 3), uploads, `Response.File()`,
   `Route.File()` and the trusted proxies (step 6). Dropped: the route cache and routes files, since
   routes are compiled and held in memory.
3. **Data** — *done*: `Bunch`, `Database` over a pooled `DbDataSource` with bound parameters,
   transactions and savepoints per async flow, `DryRun`, `Query` and the SQLite, MySQL and Postgres
   builders, `ModelField`, `Model<TSelf>`, `HasOne`/`HasMany` with `With()`, `Load()` and the
   resolver, a `Model` slug and `Param.Model()`/`Param.Exists()`, with their tests on the three
   engines (`compose.yml`). Left for later: `DateTimeConfiguration` (dates stay in UTC),
   `ModelFactory`, `ping()`/`keepAlive()` (the pool reconnects), and an async API.
4. **Generation and migrations** — *done*: `Plan` and its SQLite (table rebuild), MySQL and
   Postgres implementations, `DryRunPlan`, `Migration` named by its class (`Name` can answer the
   file name of a migration ported from Cube PHP), `RawSqlMigration`, `MigrationManager`, and
   `ModelGenerator` writing one `partial` `.g.cs` model per table, with its tests on the three
   engines. `Database.WithConnection()` pins a connection for the settings SQLite and MySQL hold
   per connection. Left for step 5: the `models:generate`, `migrate`, `migration:create` and
   `migration:rollback` commands.
5. **CLI** — *done*: `Command` (identifier derived from the class, `Description`, `Manual`),
   `Args`, `Terminal`, `CommandLine.Run()` as the single entry point of the binary (no argument
   serves the web), and the commands `cube:help`, `cube:hello-world`, `key:generate`,
   `make:migration`, `migrate:migrate`, `migrate:rollback`, `models:generate` and `web:serve`,
   with their tests. The source-writing commands find the project above the binary
   (`<Assembly>.csproj`, its `RootNamespace`), or take `--directory` and `--namespace`. Left for
   their own steps: `cache:clear`, `cube:dispatch`, the queue, routine and websocket commands,
   `unix:serve`, `make:openapi`, the DTO commands and `models:to-types`.
6. **Security** — *done*: `Session` with `MemorySessionStore` (the default) and
   `DatabaseSessionStore`, `Authentication` with `ModelAuthentication` and `PasswordAuthentication`
   (BCrypt.Net-Next, which verifies Cube PHP's `$2y$` hashes), bearer tokens, the
   `AuthenticationMiddleware<TSelf>` permission guard, `CrossOriginProtection` with `SameSite=Lax`
   cookies against CSRF, `Upload` and `UploadRule`, `Response.File()`, `Route.File()`,
   `StaticServer`, `AssetServer` and the trusted proxies, with their tests on the three engines.
6b. **Security, the rest** — *done*: `Cache` with the memory (default), local disk and Redis
   drivers and `cache:clear`; `Event`, `EventDispatcher` and discovered `EventListener` classes,
   with the authentication events and `RememberedUser`; `Encryption` on `AesGcm`, reading and
   writing Cube PHP's `v2:` format; `RememberMe` as a middleware, `Register(user, response)`
   returning the cookie; `RateLimiter`, `RequestRateLimiter` and `Throttle<TLimiter>`;
   `SingleSignOn` with `AuthorizationCodeProvider` (PKCE) and `OpenIdConnectProvider`;
   `UserComponent<TSelf>` and `UserStorage<TSelf>`, with their tests on Redis. Left out:
   `LegacyEncryption` (the CBC format before `v2:`) and `SignedPayload`, which only signed the Redis
   entries PHP unserialized.
7. **Storage, queues, scheduler, websockets** — *done*: `Storage` (confined paths, now the default
   destination of `Upload.Move()`), `JobQueue<TItem>` with JSON items, `RetryLater` and `OnError()`,
   the memory (default), database and Redis drivers (StackExchange.Redis), `cube:queue`;
   `CronExpression`, discovered `Schedule` classes, `Scheduler` running each due task in its own
   process with a lock file, `routine:launch`, `routine:run` and `routine:generate`; `Channel`,
   `ChannelSubscriber` and `WebsocketRouter` inside the HTTP process, with origin check, message
   validation, rate and size limits. Tested on the three engines and Redis (`compose.yml`). Left
   for later: a relay between instances for `Emit()`, and queue workers or the scheduler running
   in the web process.
8. **Descriptor projections** — *done*: `ModelFactory<TModel>` on Bogus and `ModelResource<TModel>`;
   `OpenApiGenerator` and `make:openapi`, reading the routes, request rules, return types and response
   attributes, with model schemas and examples from the factories; `models:to-types`; `make:dto`
   writing records from a JSON sample; `make:integration` writing input and output records and an
   async client from an OpenAPI document, with their tests. Dropped: `ModelAPI`.
9. **Documentation**, then NuGet.
