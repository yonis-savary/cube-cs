# Distribution

cube-cs is still in development and its API is unstable: **nothing is published to NuGet**.

- Do not add a NuGet package, a `dotnet pack` or `dotnet nuget push` step, a release workflow or
  package metadata meant for publishing, and do not suggest one, until the maintainer decides the
  API is stable. An agent never makes that call.
- A client application uses cube-cs from a **git submodule**, referencing `Cube/Cube.csproj` (and
  `Cube.Testing/Cube.Testing.csproj` for its tests) with a `ProjectReference`, as
  [Installation](../docs/01-installation.md) shows.
- Breaking changes are therefore allowed: flag them in the commit (see [commits.md](./commits.md))
  rather than avoiding them for compatibility's sake.
