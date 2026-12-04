[← Components](./05-components.md) · [Contents](./README.md) · [Events →](./07-events.md)

# Collections

`Bunch<T>` is an immutable, typed collection with Cube's vocabulary over LINQ. Every step returns a
new `Bunch`, and it is an `IReadOnlyList<T>`, so it serializes as a JSON array.

```csharp
var total = Bunch.Wrap(order.Lines)
    .Filter(line => !line.IsGift)
    .Map(line => line.Price * line.Quantity)
    .Reduce((sum, price) => sum + price, 0m);

var byCity = Bunch.Wrap(agencies).GroupBy(agency => agency.City ?? "");   // Dictionary<string, Bunch<Agency>>
var rules = Bunch.FromImplements<IPriceRule>();                            // every class implementing it, built with its dependencies
```

[← Components](./05-components.md) · [Contents](./README.md) · [Events →](./07-events.md)
