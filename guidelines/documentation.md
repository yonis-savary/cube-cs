# Documentation

How the pages of [`docs/`](../docs) are written. They are written and maintained by hand, with an
agent, not by a script. The audience is a developer building an application **with** cube-cs, not
someone maintaining the framework.

## Files and order

- One page per subsystem, named `<two-digit number>-<kebab-case-title>.md`. The number is the
  reading order, from the foundations (installation, configuration, injection) to the most specific
  subsystems.
- A new page goes where it belongs in that order: renumber the pages after it rather than
  appending it at the end.
- The `#` title is the subject of the page, written as prose (`# API documentation`, `# Single sign-on`).
- [`docs/README.md`](../docs/README.md) is the only table of contents: a numbered list linking
  every page, in order, with its `#` title.

## Previous and next links

The pages follow each other. Every page starts and ends with the same navigation line, separated
from the content by a blank line:

```markdown
[← Dependency injection](./04-dependency-injection.md) · [Contents](./README.md) · [Collections →](./06-collections.md)
```

- The first page has no previous link, the last no next link.
- The link text is the `#` title of the target page.
- Adding, removing, renaming or moving a page updates the navigation of its neighbours and the
  table of contents in the same change.

## Page shape

1. **One or two sentences** saying what the subsystem does and which class owns it. No marketing,
   no history.
2. **The common case, as code, immediately**: the first block is something a reader can copy.
3. Then one `##` per question the reader will actually ask, the most common first.
4. End with the reference: configuration elements and their options, commands, produced
   responses.

Keep pages skimmable: short sections, tables for anything enumerable (the thing on the left, what
it does on the right), no wall of prose between two code blocks.

## Writing style

- Address the reader as *you*; call the framework *cube-cs* and name the class.
- Present tense ("Cube converts it", not "will convert it").
- A short lead-in line before a code block. A comment inside the block explains one line.
- Realistic application classes (`ProductController`, `StoreProductRequest`, `Agency`), never
  `Foo`/`Bar`. Imports are omitted.

## Code examples

- Examples are runnable and honest: check the signature in `Cube/` before writing a call.
- Never document behaviour you have not verified in the source or a test.
- When two forms exist, show the recommended one and say why.

## Keeping the docs alive

- A feature is not finished until its page says so: the change that adds or changes a capability
  updates `docs/` in the same commit, and the feature list of the root `README.md` when it belongs
  there.
- When you rename a member or change a default, search `docs/` for the old name.
- A difference with Cube PHP goes in [Differences from Cube PHP](../docs/33-differences-from-cube-php.md).
- An outdated page is worse than a missing one: fix it or delete it.
