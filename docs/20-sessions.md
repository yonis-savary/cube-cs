[← Storage and caching](./19-storage-and-caching.md) · [Contents](./README.md) · [Authentication →](./21-authentication.md)

# Sessions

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
cookie cannot fixate a session. An id is 64 lowercase hexadecimal characters: a cookie of any
other shape is ignored without asking the store, and the request starts a new session.

| `SessionConfiguration` option | Default | Does |
|---|---|---|
| `namespace` | `"cube"` | the namespace of `Session.Get()` and `Set()` |
| `store` | `MemorySessionStore.Instance` | where sessions live: in the process, `new DatabaseSessionStore()` or `new RedisSessionStore()` |
| `cookieName` | `"cube_session"` | the cookie holding the id, `HttpOnly`, on path `/` |
| `sameSite` | `SameSiteMode.Lax` | its `SameSite` attribute |
| `secureCookie` | `null` | `Secure` attribute; `null` sets it when `IsProduction()` and on HTTPS requests |

A request is HTTPS when its scheme is, or when a trusted proxy of the `RouterConfiguration` sent
`X-Forwarded-Proto: https`: the header is ignored from any other address, as a client could send it.
Behind a proxy that terminates TLS, list it in `trustedProxies` or set `secureCookie: true`.

Every store takes a `lifetime`, one hour by default, counted from the last request that used the
session: `new SessionConfiguration(store: new RedisSessionStore(lifetime: TimeSpan.FromHours(8)))`. The memory store loses its sessions when the process stops, and is not shared
between two instances of the application: use `DatabaseSessionStore` or `RedisSessionStore` behind
a load balancer. The database store creates its `__cube_session` table on first use, through the
`Plan` of the database, and purges expired rows when it stores a new session. The Redis store keeps
each session under `cube_session:<id>` with the lifetime as its expiry, and reads
`SESSION_REDIS_HOST` (`redis`) and `SESSION_REDIS_PASSWORD` when no host or password is given.

A store implements `Read`, `Create`, `Update` and `Destroy`. Their `Async` twins, which the server
calls, default to the synchronous methods: a store doing network I/O should override them, as the
database and Redis stores do.

[← Storage and caching](./19-storage-and-caching.md) · [Contents](./README.md) · [Authentication →](./21-authentication.md)
