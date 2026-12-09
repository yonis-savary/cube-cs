[← Testing](./32-testing.md) · [Contents](./README.md)

# Differences from Cube PHP

cube-cs keeps the concepts of [Cube](https://github.com/yonis-savary/cube), not its exact API. Here is
what a Cube PHP developer looks for, and its counterpart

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
| a `Response` factory for every status, `1xx`, `305` and `306` included | none for `1xx`, `305` and `306`, which cannot be the final answer of a route; `NotModified()` takes no content |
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
| overriding the Ratchet `subscribe()`, `unsubscribe()` and `dispatch()` | `OnSubscribe()`, `OnUnsubscribe()` and `Deliver()` per subscriber |
| `lockParams()`, `redirect()` | dropped: `GetPath()` builds a path, and the websocket origin is the application |
| a refused origin or an unknown path closes the connection | answers `403` or `404` before the upgrade |
| `HttpClient`, `fetch()` returning a `Response` | `HttpFetcher`, `Get()` and `Send()` returning an `HttpFetchResult`: `HttpClient` would clash with `System.Net.Http` |
| `withPublicOnly()`, addresses pinned with `CURLOPT_RESOLVE` | `IsPublicOnly` overridden, addresses checked at each connection the handler opens |
| redirections followed up to `MAX_REDIRECTIONS`, a `RuntimeException` past it | `HandleRedirection()` decides; past `MaxRedirections` the redirection response is returned |
| curl errors and a refused address throw | `HttpFetchResult.Failure`: `NonPublicAddress`, `Unreachable`, `Timeout`, `TooLarge`, `InvalidUrl` |
| `baseURL()`, `baseHeaders()`, the JSON verbs, `fetchAsync()`, `DEBUG_*` flags | not ported yet |
| `HttpMockServer`, `MockServers` by client class | `HttpMocks`, `MockHttp<TFetcher>(routes)` in `CubeTestCase` |
| `ModelAPI` | not ported |
| `$model::factory()`, Faker | `Product.Factory()`, Bogus; a discovered `ModelFactory<TModel>` subclass replaces the generic one |
| `ModelResource::of()`, static | `Of()` on an injected resource |
| `Cube\Data\OpenAPI`, `OpenAPIGenerator` | `Cube.Web.OpenApi`, `OpenApiGenerator`: it reads the routes |
| `#[Nullable]`, `#[Optional]` on a resource | `[NullableKeys]`, `[OptionalKeys]`: `Nullable` would hide `System.Nullable` |
| `#[ObjectResponse]` given a `DataToObject` class | `[ObjectResponse(typeof(T))]`, any type, described by reflection |
| `#[ObjectResponse]` given an array whose values may name a resource class | `[ResourceResponse(type, Key = "...", Json = "...")]`: one resource under a key, beside the values of `Json` |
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

[← Testing](./32-testing.md) · [Contents](./README.md)
