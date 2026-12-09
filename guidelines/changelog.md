# Changelog

[`CHANGELOG.md`](../CHANGELOG.md) tells the maintainer of an application what changed between two
versions of cube-cs, and above all what to change in their own code when they upgrade. It is
written and maintained by hand, with an agent, not generated from the commits.

## When to write an entry

- A commit that changes what an application sees gets an entry: a feature, a fix, a changed
  default, a removed or renamed member, a new dependency. Its type is usually `feat`, `fix`, `perf`,
  or any type with `!`.
- A commit that an application cannot notice gets none: `docs`, `test`, `ci`, `build` and `chore`,
  and a `refactor` without `!`.
- An entry names its commit by hash, which only exists once the commit is made: write the entries
  in a separate commit right after, `docs: update the changelog`. Never amend a commit to add its
  own hash.

## Structure

The newest entries come first, under the version they ship in. Entries not released yet go under
`## Unreleased`, which becomes `## v<version>` when the maintainer tags the version.

```markdown
## Unreleased

55d5b9be6 - Password hashing with the ASP.NET Core PasswordHasher [breaking]

- [breaking] `PasswordAuthentication` hashes with the `PasswordHasher` of ASP.NET Core Identity:
  bcrypt hashes (`$2y$`) no longer verify, so users with one must reset their password.
- [breaking] A hash is 84 characters long: widen the password column if it is shorter.
- [breaking] `PasswordAuthentication` loses its `saltField` parameter, and `HashPassword()` its
  `salt` parameter: the hasher salts every hash itself.
- The `BCrypt.Net-Next` dependency is removed.
```

- **Heading line**: the commit hash, 9 characters (`git rev-parse --short=9 <commit>`), ` - `, a
  title, then ` [breaking]` when at least one item of the entry is breaking. The title names the
  change for a reader of the application side, not the commit header.
- **Items**: one per change an application can notice, starting with what changed in present tense
  and naming the class or member.
- **`[breaking]`** prefixes every item that requires a change in an application's code, data or
  configuration. Such an item ends with what to do: the member to call instead, the column to
  widen, the setting to add. A reader upgrading should be able to apply the breaking items without
  reading the code of cube-cs.
- Several commits forming one change share one entry, headed by the last of them.

## Writing style

- English, as the rest of the repository; *you* is the application developer.
- Name members in backticks, as they are written in code.
- No implementation details an application cannot see: say what it gets, not how cube-cs does it.
