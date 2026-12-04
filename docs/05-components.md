[← Dependency injection](./04-dependency-injection.md) · [Contents](./README.md) · [Collections →](./06-collections.md)

# Components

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

[← Dependency injection](./04-dependency-injection.md) · [Contents](./README.md) · [Collections →](./06-collections.md)
