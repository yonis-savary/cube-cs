[Contents](./README.md) · [Configuration →](./02-configuration.md)

# Installation

cube-cs is not published to NuGet: your application embeds it as a git submodule and builds it
with your code:

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
```

A Docker build then needs the submodule in its context: run `git submodule update --init` before
`docker build`, and check out submodules in your CI.

One binary serves the web and runs the commands. Here is the whole `Program.cs`:

```csharp
return Cube.Cli.CommandLine.Run(args);
```

```sh
./App                                   # serves the application, as web:serve does
dotnet run -- cube:help                 # lists the commands
dotnet run -- migrate                   # runs a command
```

[Contents](./README.md) · [Configuration →](./02-configuration.md)
