[← Configuration](./02-configuration.md) · [Contents](./README.md) · [Dependency injection →](./04-dependency-injection.md)

# Applications and discovery

`Autoloader` scans Cube's assembly, the entry assembly and every assembly referencing Cube, once,
the first time it is asked

```csharp
Autoloader.ClassesThatExtends<ConfigurationSource>();
Autoloader.ClassesThatImplements(typeof(IHasDefaultInstance<>));   // generic definitions work too
```

Adding a class is enough to register it: nothing is listed twice.

[← Configuration](./02-configuration.md) · [Contents](./README.md) · [Dependency injection →](./04-dependency-injection.md)
