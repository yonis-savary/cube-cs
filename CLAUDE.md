# cube-cs

C# port of [Cube](https://github.com/yonis-savary/cube), a back-end-only web framework, targeting
.NET 10. See [README.md](./README.md) for usage and [ROADMAP.md](./ROADMAP.md) for what is planned.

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
