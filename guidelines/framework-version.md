# The cube-cs version of an application

This file is for agents working on an **application** that uses cube-cs, not on cube-cs itself.
Include it from the application's `CLAUDE.md` (the path is the submodule's):

```markdown
@lib/cube/guidelines/framework-version.md
```

## How the application gets cube-cs

- cube-cs is **not on NuGet**. The application embeds it as a **git submodule** and references
  `Cube/Cube.csproj` (and `Cube.Testing/Cube.Testing.csproj` from its tests) with a
  `ProjectReference`. Never replace that by a NuGet package.
- A version is a **git tag** (`v0.1.0`). The application's repository records the exact commit of
  the submodule, so the version changes only through a commit of the application.
- The submodule is a dependency: **never edit a file inside it**. A bug or a missing feature of
  cube-cs is reported to the user, to be fixed upstream.
- Versions `v0.x` are pre-releases: the API is unstable and any version may carry breaking changes.

The examples below use `lib/cube`; find the actual path in `.gitmodules`:

```sh
git config -f .gitmodules --get-regexp '\.path$'
```

## Which version is used

```sh
git -C lib/cube describe --tags                 # the version checked out, e.g. v0.1.0
git -C lib/cube fetch --tags                    # fetch the versions published since
git -C lib/cube tag --sort=-v:refname           # every version, newest first
```

A `describe` answering `v0.1.0-3-gabc1234` means the submodule is 3 commits past a tag, not on a
version: tell the user rather than assuming which version it is. An empty `lib/cube` folder means
the submodule is not initialized: run `git submodule update --init`.

## Where the changelogs are

- **`CHANGELOG.md`** at the root of the submodule lists, newest first, one `## v<version>` section
  per version. Each item marked **[breaking]** requires a change in the application's code, data
  or configuration, and ends with what to do.
- The checked-out file only knows the versions up to the current one. Read the changelog of a
  newer version from its tag, without checking it out:

  ```sh
  git -C lib/cube show v0.2.0:CHANGELOG.md
  ```

- The changes between two versions are the sections **after** the current version, **up to and
  including** the target one.
- **`docs/`** in the submodule documents the version checked out: prefer it to your own memory of
  cube-cs, which may describe another version. `git -C lib/cube diff v0.1.0 v0.2.0 -- docs/` shows
  what changed in the documentation.

## Changing the version

Only change the version when the user asks, and to the version they name (the latest tag if they
say "the latest"). Never check out a branch or an untagged commit unless they ask for it.

1. Read the changelog sections between the current version and the target one, and list the
   **[breaking]** items to the user with what each requires in the application.
2. Check out the tag:

   ```sh
   git -C lib/cube fetch --tags
   git -C lib/cube checkout v0.2.0
   ```

3. Apply every **[breaking]** item: code, migrations for data or column changes, configuration.
4. Build and run the application's tests.
5. Commit the submodule pointer together with the adaptations, so every commit of the application
   builds, following the application's commit conventions:

   ```sh
   git add lib/cube <adapted files>
   git commit -m "build: upgrade cube-cs to v0.2.0"
   ```

Going back to an earlier version is the same procedure with the earlier tag: the **[breaking]**
items of the versions left behind are then to be undone.
