[← Single sign-on](./24-single-sign-on.md) · [Contents](./README.md) · [Encryption →](./26-encryption.md)

# Rate limiting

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

[← Single sign-on](./24-single-sign-on.md) · [Contents](./README.md) · [Encryption →](./26-encryption.md)
