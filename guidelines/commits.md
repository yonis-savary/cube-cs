# Commits

Commit messages follow [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/).
The key words "MUST", "MUST NOT", "REQUIRED", "SHALL", "SHALL NOT", "SHOULD", "SHOULD NOT",
"RECOMMENDED", "MAY" and "OPTIONAL" are to be interpreted as described in
[RFC 2119](https://www.rfc-editor.org/rfc/rfc2119).

## Structure

```
<type>[(<scope>)][!]: <description>

[body]

[footer(s)]
```

## Rules

### Header

- A commit MUST be prefixed with a type, a noun such as `feat` or `fix`, followed by the OPTIONAL
  scope, the OPTIONAL `!`, and the REQUIRED terminal colon and space.
- The type `feat` MUST be used when a commit adds a new feature.
- The type `fix` MUST be used when a commit represents a bug fix.
- Types other than `feat` and `fix` MAY be used, e.g. `docs: update ref docs`.
- A scope MAY be provided after a type. A scope MUST consist of a noun describing a section of the
  codebase, surrounded by parentheses, e.g. `fix(parser):`.
- A description MUST immediately follow the colon and space after the type/scope prefix. It is a
  short summary of the code changes, e.g.
  `fix: array parsing issue when multiple spaces were contained in string`.

### Body

- A longer body MAY be provided after the description, giving additional context about the
  changes. The body MUST begin one blank line after the description.
- The body is free-form and MAY consist of any number of newline-separated paragraphs.

### Footers

- One or more footers MAY be provided one blank line after the body. Each footer MUST consist of a
  word token, followed by either a `: ` or ` #` separator, followed by a string value (inspired by
  the git trailer convention).
- A footer's token MUST use `-` in place of whitespace characters, e.g. `Acked-by`. An exception is
  made for `BREAKING CHANGE`, which MAY also be used as a token.
- A footer's value MAY contain spaces and newlines; parsing MUST terminate when the next valid
  footer token/separator pair is observed.

### Breaking changes

- Breaking changes MUST be indicated in the type/scope prefix, or as an entry in the footer.
- As a footer, a breaking change MUST consist of the uppercase text `BREAKING CHANGE`, followed by
  a colon, a space and a description, e.g.
  `BREAKING CHANGE: environment variables now take precedence over config files`.
- In the prefix, a breaking change MUST be indicated by a `!` immediately before the `:`. If `!` is
  used, `BREAKING CHANGE:` MAY be omitted from the footer, and the description SHALL describe the
  breaking change.
- `BREAKING-CHANGE` MUST be synonymous with `BREAKING CHANGE` when used as a footer token.

### Case

- The units of information that make up a Conventional Commit MUST NOT be treated as
  case-sensitive by implementors, with the exception of `BREAKING CHANGE`, which MUST be uppercase.

## In this repository

- Types: `feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `build`, `ci`, `chore`.
- Scopes name the part of the repository the change lives in: the lowercase name of a top-level
  folder of `Cube/` (`core`, `web`, `data`, `security`, `cli`, `queues`, `routines`, `env`,
  `events`, `helpers`), or `testing` for the `Cube.Testing` project. Omit the scope when a change
  spans several of them.
- Types and scopes are written in lowercase; the description starts lowercase, uses the imperative
  mood and has no trailing period.
- One concern per commit. The body explains *why* the change is made, not what the diff already
  shows.

## Examples

```
feat(security): add a Redis session store
```

```
fix(data): quote reserved column names in Postgres inserts

Columns named after reserved words such as "order" made the generated INSERT fail
on Postgres, which unlike MySQL rejects them unquoted.
```

```
refactor(web)!: resolve route handlers through the injector

BREAKING CHANGE: handlers registered as delegates must now be methods of a controller class.
```
