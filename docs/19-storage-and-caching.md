[← Data transfer objects](./18-data-transfer-objects.md) · [Contents](./README.md) · [Sessions →](./20-sessions.md)

# Storage and caching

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

On Linux and macOS, the files and directories `Storage` creates are readable by the user running
the application only (`0600` and `0700`), so another account of the machine cannot read them; a file
or directory that already exists keeps its permissions. The entries of `LocalDiskCacheDriver` and the
temporary files holding uploads, [large uploads](./11-requests-and-validation.md#large-uploads)
included, are created the same way. A process running as another user, such
as a web server serving files from `Storage/`, needs its permissions granted explicitly.

`Storage.WithInstance(new Storage(dir), ...)` points a test, or a part of the application, at another
directory.

## Cache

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

[← Data transfer objects](./18-data-transfer-objects.md) · [Contents](./README.md) · [Sessions →](./20-sessions.md)
