# 0055: Dependabot's base-image bumps are dependency updates

**Status:** Accepted (#549). Widens the board protocol's exemption for Dependabot (AGENTS.md, "Board protocol";
`docs/adr/fabric/test-discipline-red-first.md`) by one case, decided by the owner.

## Context

- `.github/dependabot.yml` has a `docker` ecosystem entry, so Dependabot bumps the web image's base images (#328:
  `node:22.23.5-slim` to `node:26.13.0-slim` in `web/Dockerfile`).
- `dependency-update.sh` exempted a Dependabot pull request from the model review and red-first only when every file it
  changes is a dependency manifest or lockfile, or a workflow changing only its `uses:` lines. `web/Dockerfile` was
  neither, so every base-image bump failed `failing-tests-quoted`, and a version bump has no failing test to quote.
- AGENTS.md forbids widening that list to pass a check: widening it is a decision, which #549 asked for.

## Decision

- A Dependabot pull request may also change a **Dockerfile** (`Dockerfile` or `*.Dockerfile`), as long as nothing but
  its `FROM` lines change: the base image's tag and digest, which is all Dependabot's docker ecosystem writes.
- Any other changed line of a Dockerfile (`RUN`, `COPY`, `ENV`, …), a file that only looks like one, or a pull request
  by anyone but `dependabot[bot]` is reviewed as before.
- `DependencyUpdateCheckTests` pins each case against `dependency-update.sh` itself.

## Consequences

- Base-image bumps pass with the dependency note, like a package bump. The build, the unit and integration tests and
  the end-to-end tests still run on the new image, and are what catches a base image that breaks the app.
- A major bump of a base image, such as Node 22 to 26, is no longer read by a model before it merges. Whoever merges it
  reads the release notes, as for a major package bump.
- The rejected options: quoting passing tests by hand in every bump (manual work on each one, for no extra check), and
  dropping Dependabot's docker updates for `web/` (no more warning of a new base image or a security fix in one).
