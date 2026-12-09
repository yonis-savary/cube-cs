# Security policy

## Supported versions

cube-cs is a pre-release. Only the latest version receives security fixes: upgrade to it before
reporting, and expect fixes to ship in a new version rather than as patches of older ones.

## Reporting a vulnerability

Do not open a public issue. Report the vulnerability privately through
[GitHub's private vulnerability reporting](https://github.com/yonis-savary/cube-cs/security/advisories/new),
with:

- the version or commit of cube-cs concerned;
- what an attacker can do, and under which configuration;
- the steps or a minimal application that reproduce it.

You get an answer as soon as the maintainer can read it. Once a fix is released, the advisory is
published and [CHANGELOG.md](./CHANGELOG.md) lists the fix.

## Scope

A vulnerability of cube-cs itself is in scope: routing, request reading, validation, sessions,
authentication, encryption, the HTTP client, websockets and the other subsystems. A vulnerability
of an application built with cube-cs is not, unless the framework causes it or documents a usage
that leads to it.
