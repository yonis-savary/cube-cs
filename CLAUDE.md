# cube-cs

A database-first, back-end web framework for .NET 10, where everything is discovered from the
code. It started as a port of [Cube](https://github.com/yonis-savary/cube), the PHP framework whose
philosophy it keeps. See [README.md](./README.md) for usage and [ROADMAP.md](./ROADMAP.md) for its
known limitations and what is planned.

## Commands

The Makefile runs the .NET SDK in Docker; pass `DOTNET=dotnet` to use a local SDK.

```sh
make build                  # build the solution
make test                   # start MySQL, Postgres and Redis, then run the whole test suite
make test-unit              # run without the services
make test filter=Injector   # run the test classes whose name contains "Injector"
make test-install           # build an application skeleton outside the solution, migrate, generate its models and serve it
```

## Guidelines

The [`guidelines/`](./guidelines) folder holds the rules for AI agents working on this repository.

- Commits: @guidelines/commits.md
- Changelog: @guidelines/changelog.md
- Documentation: @guidelines/documentation.md
- Distribution (nothing on NuGet, used from a submodule): @guidelines/distribution.md

[`guidelines/framework-version.md`](./guidelines/framework-version.md) is not for this repository:
applications include it so that their agents know how to change their version of cube-cs. Keep it
in step with [Installation](./docs/01-installation.md).
