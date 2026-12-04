[← Collections](./06-collections.md) · [Contents](./README.md) · [Logging →](./08-logging.md)

# Events

An event is a class extending `Event`. `EventDispatcher.Instance` holds the listeners of the
application, registered by discovered `EventListener` classes:

```csharp
public sealed class OrderShipped(Order order) : Event
{
    public Order Order { get; } = order;
}

public sealed class ShippingListener(Mailer mailer) : EventListener
{
    public override void Register(EventDispatcher events) =>
        events.On<OrderShipped>(shipped => mailer.SendTracking(shipped.Order));
}

new OrderShipped(order).Dispatch();                             // false when a listener prevented it
```

A listener calling `Prevent()` stops the following ones, and the dispatcher then dispatches a
`PreventedEvent`. `CustomEvent(name, data)` and `On(name, ...)` cover events without a class. An
object can own its dispatcher: `new EventDispatcher()` has no listener.

`Authentication` dispatches `FailedAuthentication` (with the identifier tried), `AuthenticatedUser`
and `LoggedInUser` on login, and `LoggedOutUser`. `RememberMe` dispatches `RememberedUser`. They are
in `Cube.Security.Events`.

[← Collections](./06-collections.md) · [Contents](./README.md) · [Logging →](./08-logging.md)
