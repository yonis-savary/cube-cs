[Contents](./README.md) · [Configuration →](./02-configuration.md)

# Installation

cube-cs is not published to NuGet: your application embeds it as a git submodule and builds it
with your code:

```sh
git submodule add https://github.com/yonis-savary/cube-cs lib/cube
git -C lib/cube checkout v0.1.0                                         # a version is a git tag
dotnet add App/App.csproj reference lib/cube/Cube/Cube.csproj
dotnet add App.Tests/App.Tests.csproj reference lib/cube/Cube.Testing/Cube.Testing.csproj   # for your tests
git add .gitmodules lib/cube
git commit -m "build: add cube-cs v0.1.0"
```

Your repository records the exact commit of cube-cs it uses, so every clone and every CI run
builds against the same version.

## Upgrading

Read the entries of [CHANGELOG.md](../CHANGELOG.md) between your version and the new one, and apply
every item marked **[breaking]**. Then check out the new tag and commit it:

```sh
git -C lib/cube fetch --tags
git -C lib/cube checkout v0.2.0
git add lib/cube
git commit -m "build: upgrade cube-cs to v0.2.0"
```

`git -C lib/cube describe --tags` tells which version a checkout uses.

## Agents

[guidelines/framework-version.md](../guidelines/framework-version.md) tells an AI agent working on
your application how to read and change the version of cube-cs, and where the changelogs are.
Include it from your application's `CLAUDE.md`:

```markdown
@lib/cube/guidelines/framework-version.md
```

## Building

Clone your application with `git clone --recurse-submodules`, or run `git submodule update --init`
in a clone made without it. A Docker build needs the submodule in its context: initialize it before
`docker build`, and check out submodules in your CI.

## Running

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
