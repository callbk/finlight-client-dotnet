# Changelog

## 1.0.2

Docs only: pinned install line, README fixes; no code changes.

- The install line pins `--version "[1.0.1,2.0.0)"`. Without it, `dotnet add package` installs 2.x,
  which speaks API v3 only.
- A note at the top says that 1.x speaks finlight API v2 and points to 2.x and the migration guide.
- The custom WebSocket options example has the missing `using Finlight;`.

## 1.0.1

README: link to docs.finlight.me.

## 1.0.0

First release.
