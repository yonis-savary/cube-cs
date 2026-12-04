[← Installation](./01-installation.md) · [Contents](./README.md) · [Applications and discovery →](./03-applications-and-discovery.md)

# Configuration

A configuration element is a typed class with defaults

```csharp
public sealed class MailConfiguration(string host = "localhost", int port = 25)
    : ConfigurationElement<MailConfiguration>
{
    public string Host { get; } = host;
    public int Port { get; } = port;
}
```

Your application declares its elements in one class extending `ConfigurationSource`, the
counterpart of `cube.php`. Cube finds it by itself

```csharp
public sealed class CubeConfiguration : ConfigurationSource
{
    public override IEnumerable<ConfigurationElement> GetElements()
    {
        yield return new MailConfiguration(Env("MAIL_HOST") ?? "localhost", 587);
    }
}
```

Each subsystem then reads its element with `Resolve()`

```csharp
var mail = MailConfiguration.Resolve();
```

| Step | `Resolve()` returns |
|---|---|
| the element is in the configuration | that element |
| a default is passed: `Resolve(@default: new MailConfiguration("mail.local"))` | the given default |
| otherwise | the element built with its constructor defaults, or an exception when it has required options |

A configuration keeps one element per class, and the last one added wins. Exactly one
`ConfigurationSource` may exist: to split your configuration, have the source return the elements of
plain classes that do not extend it.

## Environment

`AppEnvironment` holds the process environment variables, overridden by the `.env` file of the
working directory. It reads the file the way Cube PHP does:

- `KEY=value` lines and `#` comments;
- quotes removed, and a quoted value kept as written;
- `true`, `on` and `yes` read as `"1"`, and `false`, `off`, `no`, `none` and `null` read as `""`;
- a missing file is ignored, and an invalid line throws a `FormatException` with its number.

Import the helpers once in your application to call them like Cube's global functions

```csharp
global using static Cube.Helpers.EnvironmentHelpers;
global using static Cube.Helpers.InjectorHelpers;
```

| Helper | Returns |
|---|---|
| `Env(key, default)` | the value of `key`, or `default` |
| `EnvironmentName()` | `env`, or else `environment` |
| `IsProduction()` | whether the environment name starts with `prod` |
| `IsDebug()` | whether the environment name is `debug`, `dev`, `development`, `local`, `test` or `testing` |
| `AppKey(key)` | the given key or `APP_KEY`, once checked to hold at least 32 bytes |
| `Inject<T>(arguments)` | `Injector.Instance.Instanciate<T>(arguments)` |

Inside a `Cube.*` namespace, `Env` names the `Cube.Env` namespace first: call
`EnvironmentHelpers.Env(...)` there.

[← Installation](./01-installation.md) · [Contents](./README.md) · [Applications and discovery →](./03-applications-and-discovery.md)
