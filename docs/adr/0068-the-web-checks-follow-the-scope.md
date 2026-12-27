# 0068: The web checks and the end-to-end tests follow the scope, ahead of the generator

**Status:** Accepted (#786). Ahead of the generator under D2 of
[ADR 0066](0066-a-pull-requests-ci-runs-what-its-change-affects.md): the gating of `frontend` and `e2e` is
smartsolutionslab/software-fabric#980, `e2e.sh`'s arguments and the tags are smartsolutionslab/software-fabric#983. The
release that carries both replaces this ADR but for what "Not byte-identical" lists (#747).

## Context

- `e2e` set the length of every run: 12 minutes, 6 of them Playwright's 100 tests on 2 workers. `frontend` took 5.
  Both ran for any change, a document's included.
- `changes` already says whether a change reaches the web app (`web`) and the end-to-end tests (`e2e`), which modules it
  touches and which specs it changes. Nothing read `e2e` or `e2e-specs`.

## Decision

- **Taken byte-identical** to what the generator's main (b67a5ec6) writes for this project's `fabric.yaml`: the `e2e`
  job's `needs`, `if` and its step "End-to-end tests", `web/app/src/e2e.test.ts`, and the line on tags in `AGENTS.md`.
- **`e2e` runs when the change reaches it, and only the tests it reaches:** those tagged with a module in scope, and
  the changed specs. Everything runs on a full run, and when a web change outside the modules lists every spec.
- **Every end-to-end test carries a tag** for each module it uses through the host, or `@app` for the shell, the sign-in
  and `mvp1-register-to-certificate`, the journey across modules. As with the integration tests' traits (ADR 0066), the
  modules a test's set-up calls or waits for count: a test that registers a pharmacy waits for Compliance to know the
  member. A module whose answer the test mocks does not count, nor do the start page's own reads after signing in. A
  test of the shell on a module's page carries both.
- **A module without a tagged test fails `frontend`** (`web/app/src/e2eModules.test.ts`). The step gives Playwright
  `--pass-with-no-tests`, so such a module's change would run no end-to-end test and be green.
- **Playwright keeps 2 workers**, its own choice on a runner of 4 cores, so `playwright.config.ts` names no count. More
  workers save less than a minute; see the measurement below.

**Not byte-identical**, so the upgrade merges them:

- **`frontend` is skipped only when `web` is `false`.** The generator's `if: needs.changes.outputs.web == 'true'` would
  skip it when `changes` failed, and cannot fail it when `web-image` did (#568). Here it needs both and has
  `always() && needs.changes.outputs.web != 'false'`: with a failed `changes`, `web` is empty, `web-image` is skipped,
  `frontend` runs and its first step fails.
- **`e2e.sh`** takes the generator's two lines (its usage comment and `pnpm e2e "$@"`) and keeps the project's own
  argument that turns the demo seed off (ADR 0056).
- **`affected.sh` stays the project's**, with one row changed: a changed spec sets `web` too (row 6), as the generator's
  does, since `frontend` lints, formats and type-checks the specs and checks their tags. The generator's whole script
  finds more readers of a document, and would start the backend for changes that need none here; #747 takes it.

`WebChecksFollowTheScopeTests` holds the two jobs' conditions and runs their steps.

### The worker count, measured

One full run of #786's pull request ran the 100 tests in seven jobs beside each other, on 2026-12-27. For 2 workers, the
last six green runs on `main` and #785's pull request are listed too; they logged no memory.

| Workers | Playwright, minutes | Median | Least memory available | Highest load (4 cores) |
|---|---|---|---|---|
| 2, `main` and #785 | 5.9, 5.9, 6.1, 6.2, 6.4, 7.1, 9.0 | 6.2 | not logged | not logged |
| 2 | 8.7 | | 5.0 GB | 13.7 |
| 3 | 5.5, 5.7, 6.7 | 5.7 | 3.9 GB | 16.6 |
| 4 | 5.6, 5.9, 6.5 | 5.9 | 3.7 GB | 20.9 |

- Every job passed 100 of 100 tests (no retries are configured), and the kernel stopped nothing. Memory pressure
  (`some avg10`) stayed under 2 %.
- All eight runs with 2 workers have a median of 6.3 minutes, so 3 workers save 0.6 and 4 save 0.4, while the same 2
  workers take from 5.9 to 9.0 depending on the run. Already with 2 the load is over three times the 4 cores.
- That is not worth more load and less free memory beside the services (#543, #580). Measure again when the runner has
  more cores or the application needs less of them.

## Consequences

- A change to a document no test reads runs neither `frontend` nor `e2e`; one inside a module's backend runs no
  `frontend`.
- A test tagged `@app` alone, the MVP 1 journey included, runs on a change to the shell and on full runs, not on a
  module's change. A break that only it shows is found on `main`.
- Set-up counts, so a change to Editorial or Organisation runs a third to two fifths of the tests; Assistant's or
  Assessment's a few.
- `e2e` is skipped when `changes` fails, as `unit` and `integration` are; `backend` and `frontend` fail then.

## Alternatives considered

- **Tags for what a test checks alone, without its set-up:** fewer tests per change, but a module's change that breaks
  another module's set-up would show only on `main`.
- **Tags on files instead of tests:** Playwright has none; a `describe` around each file indents it all the same.
- **The generator's `affected.sh` now:** see above.
