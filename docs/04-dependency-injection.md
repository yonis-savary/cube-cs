[← Applications and discovery](./03-applications-and-discovery.md) · [Contents](./README.md) · [Components →](./05-components.md)

# Dependency injection

`Injector` builds a class by resolving each constructor parameter, in this order:

| Step | Gives |
|---|---|
| a value provided to the injector | that value |
| a value provided in the current scope (`Scope.Current.Provide(...)`) | that value |
| a component | its ambient instance |
| a configuration element | the element, resolved from the configuration |
| any other class with a public constructor | a new instance, built the same way |
| a parameter with a default value | the default |
| otherwise | an `InvalidOperationException` naming the parameter and its type |

An optional class parameter (`PriceCache? prices = null`) is still built: only a parameter the
injector cannot resolve takes its default. When a class has several constructors, the one with the
most parameters wins, so prefer a single constructor with optional parameters.

Here is how to provide values

```csharp
Injector.Instance
    .Provide(new HttpClient())                                    // a value
    .ProvideFactory(caller => new ReportTitle(caller?.Name))      // built for the requesting class
    .Provide<IPaymentGateway, StripeGateway>();                   // an implementation for an interface

var checkout = Injector.Instance.Instanciate<Checkout>();
var sameWay = Inject<Checkout>();                                 // the same, from InjectorHelpers
```

A `params` parameter receives every class extending, or implementing, its element type, unless
`ProvideVariadic<T>()` gives the list

```csharp
public sealed class Pricing(params IPriceRule[] rules) { ... }   // every IPriceRule found
```

`GetDependencies(method, initialValues)` resolves a method's parameters the same way, after the
values you give by position. The router uses it to call route callbacks.

[← Applications and discovery](./03-applications-and-discovery.md) · [Contents](./README.md) · [Components →](./05-components.md)
