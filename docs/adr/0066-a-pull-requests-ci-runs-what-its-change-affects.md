# 0066: A pull request's CI runs what its change affects

**Status:** Accepted (#782). `.github/scripts/affected.sh` is built here ahead of the generator, under the name and path
smartsolutionslab/software-fabric#980 gives it (U6 of [docs/plans/fabric-alignment.md](../plans/fabric-alignment.md)).
The release that carries #980 replaces it, and this ADR's job wiring with it.

## Context

- **Every push ran every job of `ci`**, whatever it changed: `unit`, three `integration` shards, `backend`, `frontend`,
  `web-image` and `e2e`. Together with the other workflows, one push started about 16 jobs.
- **The runners, not the jobs, were the bottleneck.** The organisation is on GitHub's Free plan: 20 jobs at a time,
  shared with software-fabric, whose own CI runs 30 test shards per run. On 2026-12-10 no job took more than 14.4
  minutes, but runs took 14 to 58 minutes from their first job to their last, waiting for runners.
- **A change confined to one module cannot break another's code.** Modules never reference each other and talk only
  through `src/Contracts`, which is shared; `ServicesDoNotReferenceEachOther` and `EveryServiceHostRunsExactlyOneModule`
  enforce it.
- **`ci.yml` is generated, partly.** The template (`base/core`'s `ci.yml.sbn`) writes `backend`, `frontend` and `e2e`.
  `unit`, `integration`, `web-image` and the aggregating `backend` are this project's edits (#519, #568). `test.sh`,
  `format.sh`, `e2e.sh` and the integration tests' fixture are generated too.
- **Upstream asks for the same.** software-fabric#980 asks the template for a `changes` job and `affected.sh`; #981 to
  #984 for the format check per changed file, `test.sh` in parallel and per module, `e2e.sh`'s arguments and spec tags,
  and integration test classes that declare their modules.

## Decision

### D1 to D3

- **D1. A pull request runs what it affects.** A push to `main`, the nightly run, a run by hand (`workflow_dispatch`)
  and a pull request labelled `ci:full` run everything. A shared path, or one the scope table does not know, makes the
  run full. An indirect break that a pull request's scope misses shows on `main` at the latest.
- **D2. The project's own files change at once; generated files change in the template first.** The project's own
  files are its jobs (`unit`, `integration`, `web-image`, `backend`), `publish.yml`, `integration-shard.sh` and new
  scripts. A generated file (`frontend`, `e2e`, `test.sh`, `format.sh`, `e2e.sh`, the fixture) changes here only once
  its template change is merged upstream, and then byte-identical to software-fabric#980 to #984, ahead of the release,
  with an ADR naming the upstream issue. This extends U3 of
  [docs/plans/fabric-alignment.md](../plans/fabric-alignment.md) to these CI changes; the template is not reformatted
  or rewritten here otherwise.
- **D3. Parallel inside a runner, in few jobs.** No job is split only to shorten one run, since every extra job waits
  for one of the 20 runners. This decision adds one job, `changes`, of seconds.

### The scope of a change

`bash .github/scripts/affected.sh <base-ref>` diffs the base and `HEAD` with
`git -c core.quotePath=false diff --no-color --name-only --no-renames -z`, so a rename counts at its old path and its
new one and a deletion counts too. For each changed path the first row that matches decides. `M` is a directory of
`src/Modules/` at `HEAD`, found when the script runs; no module is listed anywhere.

| # | Changed path | backend | web | e2e | adds to |
|---|---|---|---|---|---|
| 1 | `src/Modules/<M>/…` | true | | true | `modules` += M |
| 2 | `src/Services/<M>/…` | true | | true | `modules` += M |
| 3 | `tests/Modules/<M>.Tests/…` | true | | | `modules` += M |
| 4 | `tests/Integration.Tests/<Name>Tests.cs`, directly in that folder | true | | | `integration-classes` += `<Name>Tests` |
| 5 | `web/app/src/modules/<m>/…`, `<m>` being M ignoring case and `-` | | true | true | `modules` += M |
| 6 | `web/app/e2e/<name>.spec.ts`, directly in `e2e/` | | | true | `e2e-specs` += the spec |
| 7 | `web/app/openapi.json` | | true | | |
| 8 | any other path under `web/` | | true | true | `e2e-specs` += every `web/app/e2e/*.spec.ts` |
| 9 | `*.md` at the root or under `docs/` | what its readers run | | | `doc-tests` += its readers |
| 10 | anything else | full | | | |

- **Row 10** covers shared code and everything unknown: a file directly in `src/Modules/`, a module folder with no
  module at `HEAD` (deleted or renamed), the integration tests' helpers, `shard-weights.txt` and project file, other
  test projects, `src/Kernel`, `BuildingBlocks*`, `Contracts`, `Host`, `Edge`, `AppHost`, `ServiceDefaults`,
  `MigrationRunner`, `DemoSeeder`, `tests/Fakes`, `Directory.*`, `global.json`, `.config/`, `.github/`, `.claude/`,
  `build/`, `.editorconfig`, `fabric.yaml` and anything under `docs/` that is not Markdown.
- **Row 9: how a test reads a document.** A test source is a tracked file under `tests/`, or a tracked
  `web/**/*.test.ts` or `web/**/*.spec.ts`, at `HEAD`. It reads a document when it holds the document's file name
  between matching quotes (`"name"`, `'name'`, `` `name` ``), or after a `/` and before one of them (`"docs/name"`).
  A mention anywhere else, in a comment or a message (`(AGENTS.md)`, `docs/adr/0059`), is not a read. A reader under
  `tests/` sets `backend`, a spec under `web/app/e2e/` sets `e2e` and joins `e2e-specs`, any other web test sets `web`.
  Today only `README.md` is read this way, so a change to `AGENTS.md`, `CLAUDE.md` or an ADR runs nothing.
- **Rows 1 and 2 set `e2e`, row 3 does not:** a module's end-to-end specs see its code change, not a change to its unit
  tests alone.
- **Rows 4 and 9 set `backend`,** because `unit` and `integration` run only when it is set: otherwise a pull request
  that changes only an integration test class, or a document a .NET test reads, would never run that test.

**The outputs** are eight `key=value` lines on stdout, in this order, which the job's step appends to `$GITHUB_OUTPUT`:

```
scope=none|partial|full
backend=true|false
web=true|false
e2e=true|false
modules=["Billing","Shipping"]
integration-classes=["BillingInvoicesTests"]
e2e-specs=["web/app/e2e/billing.spec.ts"]
doc-tests=["tests/Architecture.Tests/Rules/ReadmeRule.cs"]
```

- A list is compact JSON on one line, sorted by code point and without duplicates, `[]` when empty. `modules` holds
  names as spelled under `src/Modules/`, `integration-classes` class names, and the other two repository-relative paths.
- A list names only files at `HEAD`: a deleted test file still sets its row's flag but lists nothing, since a test
  filter that matches no test fails.
- **`full`** sets every flag, lists every module at `HEAD` and leaves the other three lists empty, so a consumer reads
  `scope` first. **`none`** means no path selected anything (Markdown no test reads, or an empty diff): every flag
  false, every list empty. Anything else is **`partial`**.
- On stderr the script names every changed path and what it selects (`affected.sh: <path>: <what it selects>`), and why
  a run is full. The `changes` job's log shows it.
- `--full` selects everything without a diff. Any other argument, none or two exit 2 with the usage; a base that is not
  a commit, or a directory that is not a repository, exits 1 and prints nothing on stdout. The script reads the
  repository it is run in, and runs on bash 3.2 (macOS) as on GNU bash.

`tests/Integration.Tests/AffectedScopeTests.cs` builds a throwaway repository with two modules for every row and edge
(renames both ways, a deleted module, a deleted spec, a commit the base branch gained meanwhile, an empty change, bad
arguments) and runs the script on a merge made as GitHub makes a pull request's merge ref.

### The jobs

- **`changes` runs first.** On a pull request it runs `affected.sh HEAD^1`: actions/checkout checks out the merge ref,
  and with `fetch-depth: 2` its first parent is the base branch as GitHub merged it, so `HEAD^1..HEAD` is exactly the
  pull request's change. `origin/<base>` would need a second fetch and, once the base branch moves, count its newer
  commits; the event's `base.sha` can predate commits merged since (`PullRequestChecksDiffAgainstTheCurrentBase`). Any
  other event runs `affected.sh --full`, so a trigger added later is full too.
- **The label `ci:full` is read when the run starts**, from the REST `pulls/{number}` endpoint, with
  `pull-requests: read` given to `changes` alone. The event's own labels would be stale on a re-run, which reuses the
  event. Nothing triggers on `labeled`: with `cancel-in-progress`, adding any other label would cancel the running CI.
  To ask for a full run, add the label, then **Re-run all jobs** or push again; **Re-run failed jobs** reuses a
  succeeded `changes` job's outputs.
- **`unit` and `integration` need `changes` and run only when `backend` is `true`.**
- **`web-image` needs `changes` and always runs, but builds the image only when `web` is `true`;** otherwise its first
  step says so. `frontend` is generated and fails unless `web-image` succeeded, so skipping `web-image` as a job would
  fail every pull request that does not reach the web app.
- **`backend`, the check to read, needs `changes`, `unit` and `integration`, and runs `always()`.** Its first step fails
  unless `changes` succeeded; with `backend=true`, unless both test jobs succeeded; with `backend=false`, if either was
  cancelled or failed (skipped or succeeded passes). Its coverage gate runs only when `backend=true`, since it needs the
  test jobs' reports. `BackendFailsWithoutAScope` keeps this shape: a skipped required check counts as passed, so a
  scope that could not be computed must fail `backend` rather than skip it.
- **Fail-closed.** A failed label read, a base that is not a commit or any other failure fails `changes`. `unit` and
  `integration` are then skipped, `backend` fails, `web-image` is skipped and `frontend` fails.
- **`frontend` and `e2e` are unchanged** and run on every push until #786 takes their gating from software-fabric#980.
- **The nightly run** starts at 00:41 UTC, before software-fabric's nightly matrix (02:23 UTC) on the same runners.

## Consequences

- A pull request that changes only documents no test reads runs `changes`, `web-image` (building nothing), `backend`
  (in seconds), `frontend` and `e2e`; `unit` and `integration` are skipped. Once #786 lands, `frontend` and `e2e`
  follow the scope too.
- `unit` and `integration` start about 20 seconds later, after `changes`.
- Until #784 and #785 select tests, a partial run with `backend=true` (a `README.md` change included, through its
  readers) still runs every unit test project and all three integration shards.
- **A test that writes a document's whole file name in quotes makes every change to that document run the test's
  job**, even if it only mentions the name in a message: the quote rule cannot tell a read from a mention between
  quotes. A test that names a document without reading it spells the name in pieces (`"README" + ".md"`), as
  `AffectedScopeTests` does. The match is by file name, so a test that reads the root `README.md` also runs for
  `docs/domain/README.md`; that errs towards running more.
- **`web/app/openapi.json` alone sets only `web`,** although `OpenApiDocumentTests` and `DemoSeeder.Tests` read it. A
  hand edit to it alone is caught on `main` or at night, which D1 accepts; a real regeneration comes with a change to a
  module, which sets `backend`.
- `.claude/**` counts as full under row 10. A narrower row is possible later.
- A red nightly run notifies whoever last edited the `cron` line, as GitHub does for scheduled workflows.
- A new kind of path stays full until it has a row in `affected.sh` and a case in `AffectedScopeTests`.
- What stays for later issues: integration selection and the shard count from `modules` and `integration-classes`
  (#784); `unit` running only the affected test projects, side by side, with the coverage gate per module and the
  format check per changed file (#785, after software-fabric#981 and #982); `frontend` and `e2e` by scope and tagged
  specs (#786, after software-fabric#980 and #983); `publish` only when the published model can change (#783); and
  measuring the result (#787).

## Alternatives considered

- **Reading the project graph instead of path prefixes:** the project files use globs and link shared source
  (`src/Modules/*/*.*/*.csproj`, `../../src/Host/**/*.cs`), which a script would have to evaluate as MSBuild does.
  Prefixes are predictable, and a table test checks every row.
- **Diffing against `origin/<base>` or the event's `base.sha`:** see `changes` above.
- **A `labeled` trigger for `ci:full`:** every other label added to a pull request would cancel its running CI.
- **Skipping `web-image` as a job:** it would fail `frontend`, a generated job this project does not change ahead of
  software-fabric#980.
- **Letting the script write `$GITHUB_OUTPUT` itself:** a test that runs the script inside a CI job would write into
  that job's outputs. The step appends the script's stdout, as software-fabric's own CI does with its profile script
  (`complete-profiles.sh >> "$GITHUB_OUTPUT"`).
