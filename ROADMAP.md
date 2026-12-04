# Roadmap

What is left to build in cube-cs, features first, then tests.

## Features

- **Documentation**: one page per subsystem in `docs/`, following the rules of Cube's, out of the
  README.
- **NuGet**: a GitHub Action running `dotnet pack`, once the API is stable.

## Tests

- **CI**: a GitHub Actions workflow starting the `compose.yml` services and running `make test`,
  then the installation test. The repository has none yet.
