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

Your application declares its elements in one class extending `ConfigurationSource`. Cube finds it
by itself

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

`AppEnvironment` holds the process environment variables, completed by the `.env` file of the
working directory: a variable of the process wins over the file, so a forgotten `.env` never hides
the configuration of a container. The file follows the format of dotenv and Docker Compose, and
every value stays the string written:

```sh
# a comment
export DB_HOST=db.local           # "export" is ignored, and so is a comment after a space
HOME_URL=http://shop.test/#top    # a "#" without a space before it is part of the value
GREETING="Hello\nworld"           # double quotes read \n, \r, \t, \" and \\
PATTERN='C:\no\escape'            # single quotes keep everything as written
JWT_KEY="-----BEGIN PRIVATE KEY-----
MIIEvQIBADANBgkqhkiG9w0BAQEFAASC
-----END PRIVATE KEY-----"         # a quoted value spans several lines
```

A missing file is ignored. An invalid line, or a quote never closed, throws a `FormatException`
with its line number but without its content, which may be a secret. Booleans are read by the
configuration that uses them: `CorsConfiguration` takes `1`, `true`, `on` or `yes` as true.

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
