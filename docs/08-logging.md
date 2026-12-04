[← Events](./07-events.md) · [Contents](./README.md) · [Commands →](./09-commands.md)

# Logging

`Logger` is a shared component implementing `ILogger`. Inject it, or reach it with
`Logger.Instance`

```csharp
Logger.Instance.LogInformation("Order {Order} paid by {Customer}", order.Id, customer.Email);
var payments = Logger.Instance.For<PaymentService>();   // an ILogger<PaymentService>
```

The factory comes from `LoggingConfiguration`, so you plug any `Microsoft.Extensions.Logging`
provider there: `new LoggingConfiguration(LoggerFactory.Create(builder => builder.AddJsonConsole()))`.

## Configuration

| Element | Options |
|---|---|
| `LoggingConfiguration` | `factory`: an `ILoggerFactory`, a single-line console by default, ASP.NET below warning filtered out |

[← Events](./07-events.md) · [Contents](./README.md) · [Commands →](./09-commands.md)
