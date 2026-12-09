# Roadmap

Where cube-cs stands, and where it is going. [CHANGELOG.md](./CHANGELOG.md) says what already
shipped.

## Known limitations

- **The API is not stable.** Any `0.x` version can bring breaking changes; the changelog marks
  them and says what to change in your application.
- **Distribution by git submodule only.** Nothing is published to NuGet: see
  [Installation](./docs/01-installation.md).
- **No performance measurements yet.** cube-cs has no benchmarks: measure your own load before
  relying on it.
- **No third-party security audit.** The framework has its own tests for malformed requests and
  forged input, but no external review.
- **Migrations are not atomic on MySQL**, which commits before every schema change; SQLite and
  Postgres roll a failed migration back entirely.
- **The memory session store is local to its process**: behind a load balancer, use
  `DatabaseSessionStore` or `RedisSessionStore`.

## Towards 1.0

- **A stable API**, after which breaking changes wait for a major version.
- **NuGet**: on hold. Nothing is published while the API is unstable, and only the maintainer
  decides when it is: applications use cube-cs from a git submodule, see
  [guidelines/distribution.md](./guidelines/distribution.md).
