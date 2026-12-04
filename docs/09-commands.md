[← Logging](./08-logging.md) · [Contents](./README.md) · [Routing and middlewares →](./10-routing-and-middlewares.md)

# Commands

A command is a class extending `Command`: it is discovered, built with its dependencies, and
called by its full identifier `scope:name`, or by its name alone when no other command shares it.

```csharp
namespace App.Commands;

public sealed class ImportProducts : Command                   // app:import-products
{
    public override string Description => "Import the products of a CSV file (app:import-products products.csv)";

    public override int Execute(Args args)
    {
        if (args.GetValue() is not { } file)
            return Abort("A CSV file is needed");                // printed on the error output, exit code 1

        var dryRun = args.Has("n", "dry-run");                  // -n or --dry-run
        Terminal.Print(dryRun ? $"Checking {file}..." : $"Importing {file}...");
        return 0;
    }
}
```

The name is the class name in kebab-case, and the scope the first segment of its namespace:
override `Scope` or `Name` to choose them. `Manual` is printed by `cube:help <identifier>`, and
`Command.Call<ImportProducts>(args)` runs a command from another one.

`Args` reads `value`, `-x`, `--long value` and `--long=value`. Everything after `--` is a value.
`GetValues()` without a name answers the values given before any option. Commands write through
`Terminal`, a component that a test replaces with `Terminal.WithInstance(new Terminal(output, error), ...)`.

## Available commands

| Command | Does |
|---|---|
| `cache:clear` | removes every entry of the application cache |
| `cube:dispatch -e <event>` | dispatches an `Event` subclass, found by its full name or its end (`PostDeployment`), built by the injector |
| `cube:help [identifier]` | lists the commands, or prints the manual of one |
| `cube:queue -q <queue> [--flush]` | processes a queue until stopped, or empties it |
| `cube:hello-world` | prints `Hello World !` |
| `key:generate` | prints a random `APP_KEY` |
| `make:dto <sample> --name <Record>` | writes C# records from a JSON sample (file, URL or JSON text) |
| `make:integration <document>` | writes a typed client and its records from an OpenAPI 3 document |
| `make:migration <Name>` | writes an empty `M<yyyy_MM_dd_HHmmss>_<Name>` migration in `Migrations/` |
| `make:openapi` | writes the OpenAPI document of the routes to `Storage/openapi.json` |
| `migrate:migrate [-s]` | applies the pending migrations, then runs `models:generate` out of production unless `--skip-generation` |
| `migrate:rollback [--steps=1] [-s]` | reverts the last migrations, then regenerates the models the same way |
| `models:generate` | writes one `.g.cs` model per table in `Models/` |
| `models:to-types` | writes a TypeScript type per model to `Storage/cube-types.ts` |
| `routine:generate` | prints the crontab line running `routine:launch` |
| `routine:launch` | starts the scheduled tasks due now, each in its own process |
| `routine:run <class> <method> [--without-lock]` | runs one scheduled task |
| `unix:serve <path>` | serves the routes `SocketServerSetup` listeners declare on a unix socket |
| `web:serve [port]` | serves the application, on `localhost:<port>` when given, otherwise where `ASPNETCORE_URLS` says |

`make:migration` and `models:generate` write in your sources. They find your project from the
binary: `dotnet run` builds it in `<project>/bin/...`, so the first `<Assembly>.csproj` above it is
the project, and its `RootNamespace` (or its name) gives the namespace. `--directory` and
`--namespace` override both; a directory inside the project gets its namespace from its path, as
rule IDE0130 wants. A deployed binary has no `.csproj` next to it, so these commands stop with an
error there.

[← Logging](./08-logging.md) · [Contents](./README.md) · [Routing and middlewares →](./10-routing-and-middlewares.md)
