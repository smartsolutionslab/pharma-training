# 0066: A pull request's CI runs what its change affects

**Status:** Accepted (#782). `.github/scripts/affected.sh` was built here ahead of the generator, under the name and path
smartsolutionslab/software-fabric#980 gives it (U6 of [docs/plans/fabric-alignment.md](../plans/fabric-alignment.md)).
Amended for #747 (owner, 2026-12): since fabric 0.14.0 the script is the generator's, whose header holds the table, and
this ADR's table and rules are written as it works; the job wiring, the traits and `integration-shard.sh` stay the
project's. Amended for #838: a pull
request against another branch than the default one runs everything. Amended for #784: the integration tests run the
classes a change needs; their traits have the names the generator uses since software-fabric#984. Amended for
#886: the integration shards' weights and count ("A full run's integration shards"). Amended for
#786: a changed end-to-end spec reaches the web app's checks too (row 6), and `frontend` and `e2e` follow the scope
([ADR 0068](0068-the-web-checks-follow-the-scope.md)).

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
- **Upstream asks for the same.** software-fabric#980 asks the template for a `changes` job and `affected.sh`;
  software-fabric#981 to software-fabric#984 for the format check per changed file, `test.sh` in parallel and per
  module, `e2e.sh`'s arguments and spec tags, and integration test classes that declare their modules.

## Decision

### D1 to D3

- **D1. A pull request runs what it affects.** A push to `main`, the nightly run, a run by hand (`workflow_dispatch`)
  and a pull request labelled `ci:full` run everything, and so does a pull request against another branch than the
  default one (#838). A shared path, or one the scope table does not know, makes the run full. An indirect break that a
  pull request's scope misses shows on `main` at the latest.
- **D2. The project's own files change at once; generated files change in the template first.** The project's own
  files are its jobs (`unit`, `integration`, `web-image`, `backend`), `publish.yml`, `integration-shard.sh` and new
  scripts. A generated file (`frontend`, `e2e`, `test.sh`, `format.sh`, `e2e.sh`, the fixture) changes here only once
  its template change is merged upstream, and then byte-identical to software-fabric#980 to software-fabric#984, ahead
  of the release, with an ADR naming the upstream issue. This extends U3 of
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
| 0 | any path that holds a control character or one of `"`, `'`, `` ` ``, `\`, `?`, `#`, `;` | full | | | |
| 1 | `src/Modules/<M>/…` | true | | true | `modules` += M |
| 2 | `src/Services/<M>/…` | true | | true | `modules` += M |
| 3 | `tests/Modules/<M>.Tests/…` | true | | | `modules` += M |
| 4 | `tests/Integration.Tests/<Name>Tests.cs`, directly in that folder | true | | | `integration-classes` += `<Name>Tests` |
| 5 | `web/app/src/modules/<m>/…`, `<m>` being M ignoring case and `-` | | true | true | `modules` += M |
| 6 | `web/app/e2e/<name>.spec.ts`, directly in `e2e/` | | true | true | `e2e-specs` += the spec |
| 7 | `web/app/openapi.json` | | true | | its readers |
| 8 | any other path under `web/` | | true | true | `e2e-specs` += every `web/app/e2e/*.spec.ts`; its readers |
| 9 | `*.md` at the root or under `docs/` | | | | its readers |
| 10 | anything else | full | | | |

- **Row 0: a control character makes the run full.** A changed file's name reaches the `changes` job's log, where a
  line that starts with `::` is a workflow command. A path that holds any ASCII control character (a newline, a
  carriage return, a tab, an escape, the rest of 0x01 to 0x1F, or 0x7F) makes the run full, whatever row it would
  otherwise match. The script prints every path the way `printf %q` writes it (`$'docs/a\n::warning::x.md'`), a plain
  path as it is, so no raw control character reaches the log and no line of it starts with `::`. The other characters
  of the row are those the search for readers splits at: it would never find such a file's name.
- **Row 10** covers shared code and everything unknown: a file directly in `src/Modules/`, a module folder with no
  module at `HEAD` (deleted or renamed), the integration tests' helpers, `shard-weights.txt` and project file, other
  test projects, `src/Kernel`, `BuildingBlocks*`, `Contracts`, `Host`, `Edge`, `AppHost`, `ServiceDefaults`,
  `MigrationRunner`, `DemoSeeder`, `tests/Fakes`, `Directory.*`, `global.json`, `.config/`, `.github/`, `.claude/`,
  `build/`, `.editorconfig`, `fabric.yaml` and anything under `docs/` that is not Markdown.
- **A test may read what no build compiles.** For a changed path of rows 1 to 9 the script searches the sources at
  `HEAD` for the ones that read it, and what they run adds to the row's own flags: a reader under `tests/` sets
  `backend`, a spec under `web/app/e2e/` sets `e2e` and joins `e2e-specs`, any other web test sets `web`, and every such
  reader joins `doc-tests`. Rows 1 to 4 look for readers in `web/` alone, and rows 5 and 6 outside it, since the row
  runs its own half whole. A source that is no test makes the run full for a document, which is then part of what is
  built; for any other file it selects what the reader's own folder does. The output keeps its name, but `doc-tests` lists the tests that read any changed
  file, not only Markdown. Today a .NET test reads `web/Dockerfile`
  (`WebBuildRunsOnTheNodeItShips`, `AppHostEdgeTests`), `web/.dockerignore` (`AppHostEdgeTests`), the error codes'
  export (`ErrorCodesExportTests`, `ErrorCodeCatalog`), `web/app/openapi.json` (`OpenApiDocumentTests`,
  DemoSeeder.Tests) and `README.md`. `web/pnpm-lock.yaml` (`AppHostEdgeTests`) and `web/app/index.html` (Edge.Tests,
  which writes its own) are only named in quotes, and select their tests all the same. None reads `AGENTS.md`,
  `CLAUDE.md` or an ADR.
- **How a source reads a file.** It holds the file's name between quotes, alone or at the end of a path (`"name"`,
  `"docs/name"`), or a pattern that fits it (`"*.md"`). A document is also read by a source that quotes its extension
  (`".md"`), and by a test that quotes one of its folders (`"docs"`) or lists every file (`"*"`). A mention anywhere
  else, in a comment or a message (`(AGENTS.md)`, `docs/adr/0059`), is not a read. The script's header names what it
  cannot see.
- **A change to one ADR runs nothing (owner, #747).** So no test here quotes `".md"` or lists every file with `"*"`
  unless it reads documents: `AzureIdentityStaysInStorage` lists the kinds of file it checks, `PublishedBicep` lists its
  folder without a pattern, and `AffectedScopeTests` spells its documents' names in pieces. A test added later that
  quotes one starts `unit` for every document; narrow it the same way.
- **Rows 1 and 2 set `e2e`, row 3 does not:** a module's end-to-end specs see its code change, not a change to its unit
  tests alone.
- **Row 6 sets `web` too** (#786): `frontend` lints, formats and type-checks the specs and checks their tags, so a pull
  request that changes only a spec would otherwise merge without any of it.
- **Row 4, and a reader under `tests/` in rows 7 to 9, set `backend`,** because `unit` and `integration` run only when
  it is set: otherwise a pull request that changes only an integration test class, or a file a .NET test reads, would
  never run that test.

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
  `scope` first. **`none`** means no path selected anything (Markdown no test reads): every flag false, every list
  empty. An empty diff is a full run: a pull request without a change is not what the table was written for. Anything else is **`partial`**.
- On stderr the script names every changed path, written as `printf %q` writes it, and what it selects
  (`affected.sh: <path>: <what it selects>`), and why a run is full. The `changes` job's log shows it.
- `--full` selects everything without a diff. Any other argument, none or two exit 2 with the usage; a base that is not
  a commit, or a directory that is not a repository, exits 1 and prints nothing on stdout. The script reads the
  repository it is run in, and runs on bash 3.2 (macOS) as on GNU bash.

`tests/Integration.Tests/AffectedScopeTests.cs` builds a throwaway repository with two modules for every row and edge
(renames both ways, a deleted module, a deleted spec, a commit the base branch gained meanwhile, an empty change, web
files a test reads, control characters and spaces in a path, names that start with `-`, bad arguments) and runs the
script on a merge made as GitHub makes a pull request's merge ref.

### The integration test classes a change needs (#784)

- **Every class of `Integration.Tests` says which change can alter what it checks**, in a trait:
  `[Trait("Module", "<Module>")]`, once per module whose change can alter it, the modules whose events it waits for
  included; `[Trait("Module", "All")]` when any module's change can; or `[Trait("Scope", "Platform")]` when only shared
  code can. In doubt, `All`. An event the test publishes itself counts for the module that consumes it, not for the one
  that would have sent it: `src/Contracts` is shared, so a change to the event runs everything. A class that reads every
  service from the AppHost's model is `All`: the AppHost lists `src/Services`, whose folders are the modules' own (#842).
  `IntegrationClassTraitsTests` fails a class that carries none, or names no module, and names the class.
- **`integration-shard.sh select <affected.sh's output>` makes the selection** in the `changes` job:
  - the classes of each of `modules` and, with any module, the `All` classes;
  - `integration-classes`, whatever their trait, and alone when no module changed;
  - each `doc-tests` entry under `tests/Integration.Tests/`: a class itself, or, for a helper that holds no test
    (`ErrorCodeCatalog.cs`), every class that uses it, through other helpers too. One that no class uses is unknown, and
    selects every class.

  `Platform` classes run otherwise only in a full run, which selects every class, traits or not. `backend=false`, or a
  change that reaches only other test projects, selects none, and `integration` is skipped.
- **`select` reads the traits in the sources,** because `changes` has no build and a build would cost it minutes. `plan`
  and `run` ask the test host (`-list classes` with trait filters). `IntegrationShardsTests` holds the two against each
  other and against the assembly for every module. A class without a trait fails `select`, and with it `backend`: a run
  that skipped it in silence would be wrong. So does a trait that names no module of `src/Modules` and is neither `All`
  nor `Platform` (#842): a pull request that changes integration test classes alone does not run
  `IntegrationClassTraitsTests`, and nothing would select the class for the module it meant.
- **One shard per 500 measured seconds** of the selected classes (`shard-weights.txt`), one to four: one for each module
  but Organisation, two for Organisation, and three for a full run, whose plan is the one it had before. `changes` puts
  them out as `integration-shards`, which the matrix reads.
- **In a full run the last shard still runs whatever the others do not,** so a class the plan cannot see runs. With a
  selection every shard names its own classes, the last one too.
- **The outputs of `affected.sh` stay as they are.** `select` prints three more lines: `integration=true|false`,
  `integration-shards=[1,2]` and `integration-selection=full|{"modules":["Learning"],"classes":[]}`. On stderr it names
  every class it selects, with its seconds.

### The jobs

- **`changes` runs first.** On a pull request it runs `affected.sh HEAD^1`: actions/checkout checks out the merge ref,
  and with `fetch-depth: 2` its first parent is the base branch as GitHub merged it, so `HEAD^1..HEAD` is exactly the
  pull request's change. `origin/<base>` would need a second fetch and, once the base branch moves, count its newer
  commits; the event's `base.sha` can predate commits merged since (`PullRequestChecksDiffAgainstTheCurrentBase`). Any
  other event runs `affected.sh --full`, so a trigger added later is full too.
- **The base branch's script decides.** On a pull request, `changes` writes `HEAD^1`'s copy of the script into the
  runner's temporary folder (`git show HEAD^1:.github/scripts/affected.sh`) and runs that copy with `HEAD^1`, in the
  repository at `HEAD`. A pull request therefore cannot narrow its own scope, by mistake or otherwise, and a change to
  `affected.sh` takes effect for the pull requests after it is merged; on its own pull request, the change to
  `.github/` makes the run full anyway. A base without the script (the pull request that adds it, #782's own), or a
  `HEAD^1` that was not fetched, runs `--full`. A run that is full anyway (any other event, or `ci:full`) runs the
  head's `affected.sh --full`: full is full, whichever copy says it. Its outputs, though, are those of the copy that
  ran: a pull request that adds an output, and a job gated on it, runs the base's copy, which lacks it, so the new
  job is skipped there; label such a pull request `ci:full`.
- **A pull request against another branch than the default one runs everything (#838).** Checks belong to the head
  commit, and `ci` does not run again when a pull request's base changes. A pull request stacked on another one, scoped
  against that one's branch, could pass `backend` without a build (it changes only a document, say), then be retargeted
  to `main` with that green check and bring the other branch's untested code along. On a stack, the base branch's
  `affected.sh` would decide too, a script nobody has reviewed yet. So the step narrows a run only when
  `github.base_ref` equals `github.event.repository.default_branch`, both read through `env`; an empty value is a full
  run. After retargeting, the green checks are those of a full run, which built the stacked branch with the code below
  it. `BackendFailsWithoutAScopeTests` runs the step of `ci.yml` itself with each pair of branches.
- **The label `ci:full` is read when the run starts**, from the REST `pulls/{number}` endpoint, with
  `pull-requests: read` given to `changes` alone. The event's own labels would be stale on a re-run, which reuses the
  event. The token is given to the step that reads the labels alone, never to the one that runs the script, and the
  checkout keeps no credentials (`persist-credentials: false`; `fetch-depth: 2` still fetches `HEAD^1`). Nothing
  triggers on `labeled`: with `cancel-in-progress`, adding any other label would cancel the running CI. To ask for a
  full run, add the label, then **Re-run all jobs** or push again; **Re-run failed jobs** reuses a succeeded `changes`
  job's outputs.
- **`unit` and `integration` need `changes`.** `unit` runs only when `backend` is `true`, `integration` only when
  `integration` is.
- **`web-image` needs `changes` and always runs, but builds the image only when `web` is `true`.** Its first step, with
  no `if:`, fails unless `web` is exactly `true` or `false`, so an empty or odd output cannot skip the build and pass;
  the next says that nothing is built, on `false` only. `frontend` fails unless `web-image` succeeded.
- **`backend`, the check to read, needs `changes`, `unit` and `integration`, and runs `always()`.** Its first step fails
  unless `changes` succeeded; with `backend=true`, unless `unit` succeeded; with `backend=false`, if either test job was
  cancelled or failed (skipped or succeeded passes). With `integration=true` it fails unless `integration` succeeded and
  the matrix had shards. With `integration=false` it fails if `integration` was not skipped, or if the scope is full or
  holds a module, a changed integration test class or an integration test that reads a changed file: it reads those from
  `affected.sh`'s own outputs, so a selection that wrongly came out empty does not pass. A later step fails unless every
  planned shard left its coverage report, so a matrix shorter than the plan does not pass either. Its coverage gate runs
  only when `backend=true`, since it needs the test jobs' reports. `BackendFailsWithoutAScope` keeps this shape: a
  skipped required check counts as passed, so a scope that could not be computed must fail `backend` rather than skip
  it. The step that reads `needs.changes.result` has no `if:`, or exactly `always()`, and does not continue on error:
  under any other condition (`always() && …` included), a failed or skipped `changes` could skip that step, and a step
  that continues on error cannot fail the job; either way `backend` would pass.
- **Fail-closed.** A failed label read, a failure of the script or any other failure fails `changes`. `unit` and
  `integration` are then skipped, `backend` fails, `web-image` is skipped and `frontend` fails. A `web` output other
  than `true` or `false` fails `web-image`, and with it `frontend`.
- **`frontend` and `e2e` follow the scope** as [ADR 0068](0068-the-web-checks-follow-the-scope.md) says (#786).
- **The nightly run** starts at 00:41 UTC, before software-fabric's nightly matrix (02:23 UTC) on the same runners.

### What the runs cost afterwards (measured for #787)

All 26 successful `ci` runs of pull requests that started after P1 to P5 were on `main` (#867, 2026-12-27 20:12 UTC),
from 2026-12-28 02:03 to 17:38 UTC. The three failed runs of that window stopped early and are left out. Times are
in minutes and are medians, with the range in brackets:

- **run:** from the first job's creation to the last job's end;
- **work:** the same without waiting for a runner, that is `changes`, then the longest of the jobs after it, then
  `backend`;
- **wait:** the longest a single job of the run waited for a runner (`started_at` less `created_at`);
- **jobs per push:** the jobs that ran for the pushed commit in every workflow, skipped jobs left out.

| Change | Runs | Run | Work | Plan's estimate (plan, section 4.5) | Wait | Jobs per push (estimate) |
| --- | --- | --- | --- | --- | --- | --- |
| one module, not Organisation | 8 | 14.1 (9.0 to 18.8) | 10.2 (8.5 to 11.2) | 8 to 9 | 1.8 (0.2 to 6.8) | 14 (11) |
| Organisation | 1 | 15.0 | 11.6 | 10 | 3.1 | 15 (12) |
| several modules, Organisation among them | 2 | 15.2 (14.4 to 16.1) | 14.1 (13.4 to 14.8) | | 0.8 | 15.5 |
| one integration test class | 1 | 20.7 | 5.4 | | 7.7 | 13 |
| shared code, a full run | 14 | 20.6 (14.1 to 33.1) | 14.4 (13.6 to 16.7) | 10 to 11 | 3.9 (0.3 to 14.1) | 17 (16) |

- **No run in the window changed documentation alone or one module's page,** so those two estimates stay unmeasured.
- **Over all 26 runs the median run took 16.0 minutes** (9.0 to 33.1), against 14 to 58 before (section 1 of the plan).
  The longest wait for a runner in any run was 14.1 minutes.
- **One module:** its one integration shard is the longest job, 9.8 minutes (8.0 to 10.7); `e2e` took 6.3 (5.5 to 7.7)
  and `unit` 5.4 (4.3 to 6.2). The work is 13 % above the estimate's upper end, within a third of it.
- **A full run misses its estimate by more than a third:** 14.4 against 10 to 11, 37 % above the middle of the range
  and 31 % above its upper end. The estimate counted four
  integration shards and more Playwright workers; #784 kept three shards and ADR 0068 kept two workers. The longest
  shard took 13.6 minutes (12.3 to 15.0) and `e2e` 12.7 (10.9 to 16.3), so the full run is no faster than before.
  #886 names the integration shard as the step to shorten.
- **Jobs per push** are three above the estimates for a scoped change: the review runs four jobs, not three, and
  `red-first` ran twice on some pushes. A full run starts 17, one more than before.
- **`tests/Integration.Tests/shard-weights.txt`** was measured again from a full run of the integration tests (#787).

### A full run's integration shards (measured for #886)

All nine full `ci` runs with the weights of #787 up to 2026-12-29, pull requests, pushes to `main` and one nightly run,
in two periods, since fabric 0.15.0 (#894) stops a service about ten seconds faster. Times are in minutes, as above:
medians, with the range in brackets. Five and four runs show a direction, not a precise median.

| | Weights of #787, before 0.15.0 (5 runs) | With 0.15.0 (4 runs) |
| --- | --- | --- |
| shard 1 | 11.7 (11.0 to 12.9) | 11.4 (11.1 to 13.1) |
| shard 2 | 12.9 (12.2 to 14.8) | 14.1 (11.9 to 14.7) |
| shard 3 | 11.6 (11.0 to 15.0) | 11.3 (9.5 to 12.4) |
| `e2e` | 13.4 (12.3 to 14.6) | 14.1 (11.2 to 14.6) |
| work | 14.7 (13.5 to 15.4) | 14.7 (14.0 to 15.2) |
| wait | 3.3 (0.3 to 21.8) | 4.5 (0.3 to 9.8) |
| run | 16.8 (14.7 to 40.4) | 20.4 (14.2 to 28.4) |
| runs a shard was the critical path of | 2 of 5 | 2 of 4 |

The runs: 52367974635, 52374588684, 52389040808, 52403350500 and 52474427268; then 52591029507, 52593666932, 52608746507
and 52614279510.

- **Shard 2 was the longest in all four runs with 0.15.0,** though the plan gave every shard 417 s. Its tests took 534 s
  (456 to 553), those of shards 1 and 3 took 430 and 406.
- **Two weights were stale.** `AspireFixtureServicesTests` and `BrokerPublisherRecoveryTests` stop a service five times
  between them. From the first stop to the shard's end took 119 s (116 to 125) before 0.15.0 and 53 s (48 to 59) after,
  so they weigh 18 and 19, not 64 and 35. The two mail outage classes stop a container and still match (330 and 198).
  CI's logs do not show the other classes' times, so those stay as #787 measured them.
- **The plan does not see collections.** The classes of one collection run one after another, so a third of a class's
  time is too little where one collection fills a shard. Shard 2 held 246 s of `EditorialDrafts`' 333, against 193 s
  planned for everything it ran in parallel; in two runs' logs its parallel part ended in Editorial's work alone.
- **Decision: the two weights are corrected, and three shards at 500 seconds each stay.** The plan gives each shard 396
  or 397 s, and the most of `EditorialDrafts` in one shard is 168 s, within the 351 s of parallel work around it. This
  takes no runner more.
- **A fourth shard would not shorten the run.** `OrganisationErasureMailOutageTests` alone is 330 s, so the longest
  shard could lose about a minute at most, while `e2e` stays as long as it is. It would occupy one more of the 20
  runners, 4.6 minutes of it only to build (2.8) and start the application (1.8).
- **Teaching the plan about collections** is not needed for this balance: weighing them gives the same 397 s. Look at it
  again if a refreshed plan puts one collection's classes together.

### Ten full runs with the corrected weights (measured for #886)

Ten full `ci` runs with the weights of #896, from 2026-12-29 22:34 to 2027-01-01 07:49 UTC: three of pull
requests, four of pushes to `main` and three nightly ones, all green. Times are in minutes, as above: medians, with the
range in brackets.

| | Before the correction, with 0.15.0 (4 runs) | After it (10 runs) |
| --- | --- | --- |
| shard 1 | 11.4 (11.1 to 13.1) | 11.4 (10.6 to 12.6) |
| shard 2 | 14.1 (11.9 to 14.7) | 12.3 (10.2 to 12.6) |
| shard 3 | 11.3 (9.5 to 12.4) | 12.1 (10.6 to 14.3) |
| longest shard | 14.1 (11.9 to 14.7) | 12.6 (11.3 to 14.3) |
| `e2e` | 14.1 (11.2 to 14.6) | 11.5 (9.6 to 20.2) |
| work | 14.7 (14.0 to 15.2) | 13.6 (11.8 to 20.4) |
| wait | 4.5 (0.3 to 9.8) | 0.4 (0.1 to 7.7) |
| run | 20.4 (14.2 to 28.4) | 14.7 (12.5 to 21.7) |
| runs a shard was the critical path of | 2 of 4 | 8 of 10 |

The runs: 52628544074, 52631798715, 52700707602, 52766862184, 52767224052, 52772062690, 52772489010, 52777390932,
52921875045 and 53107608231.

- **A shard still sets a full run's length more often than not,** in eight of ten runs; in the other two it was `e2e`.
  #886 expected the corrected weights to end that. `backend` waits for the shards and not for `e2e`, so its time counts
  with theirs, here and in the work time, as in the table above.
- **Little is left to gain from the shards alone.** With the shards out of the way, `e2e` would set a full run's length,
  1.3 minutes earlier in the median and 3.9 at most.
- **Shard 2 is no longer the longest as a rule.** Both stale weights were shard 3's, which so got too little to do. Now
  shard 1 was the longest once, shard 2 three times and shard 3 six times.
- **Shard 3 has become the slowest, and why is open.** It took 13.7 to 14.3 minutes in the last three runs, all of one
  commit, and 15.1 in the next full run on `main` (53109348868, another commit, not among the ten). Its build was slower
  in those jobs too (150 to 166 s against 113 to 141 before), which speaks for slower runners, but that does not explain
  the last one's 714 s of tests, the most of any. Measure the weights again if it stays so.
- **The longest work time was a slow download.** In run 52700707602 `e2e` took 20.2 minutes, 6.1 of them to install
  Playwright's browser, which takes 18 seconds in the median.
- **Decision (owner, 2027-01-01): three shards at 500 seconds each stay,** though a shard is most often the critical
  path. A fourth would take one more of the 20 runners in every full run for about a minute. To shorten a full run
  further, `e2e` has to shrink together with the shards.

## Consequences

- A pull request that changes only documents no test reads runs `changes`, `web-image` (building nothing) and `backend`
  (in seconds); `unit`, `integration`, `frontend` and `e2e` are skipped.
- `unit` and `integration` start about 20 seconds later, after `changes`.
- A stacked pull request runs every job on every push, a document-only one too, until it is retargeted to `main` and
  pushed to again.
- A partial run with `backend=true` runs the unit test projects the change reaches (#785). The coverage gate holds with
  fewer integration classes: the unit tests alone keep each module above its thresholds (measured for #784). It checks
  the modules in scope ([ADR 0067](0067-the-format-check-and-the-coverage-gate-follow-the-scope.md)).
- A new integration test class needs a trait, and one that comes to depend on another module needs that module's too.
  Nothing finds a missing second module but review; the break shows in the full run on `main`.
- **A file name quoted in a test counts, which errs towards running more.** A test that writes a file's whole name in
  quotes makes every change to that file run the test's job, even if it only mentions the name in a message: the quote
  rule cannot tell a read from a mention between quotes. The match is by file name alone, so a test that reads one file
  runs for every file of that name in rows 7 to 9. `web/pnpm-lock.yaml`, quoted by `AppHostEdgeTests`, sets `backend`
  on every lockfile update; so do `web/app/index.html`, quoted by Edge.Tests, and a README under `web/`
  (`web/app/e2e/fixtures/README.md`), since two .NET tests read the root `README.md`; and a test that reads the root
  `README.md` also runs for `docs/domain/README.md`. That is accepted: a run that does more is safe. A test that names
  a file without reading it spells the name in pieces (`"READ" + "ME.md"`), as `AffectedScopeTests` does. The eight
  documents under `docs/specs/` run the web checks, since `web/app/src/e2e.test.ts`, the generator's, quotes `'specs'`.
- **`web/app/openapi.json` runs its readers,** `OpenApiDocumentTests` and DemoSeeder.Tests, so a hand edit to it alone
  sets `backend` too.
- `.claude/**` counts as full under row 10. A narrower row is possible later.
- A red nightly run notifies whoever last edited the `cron` line, as GitHub does for scheduled workflows.
- A new kind of path stays full until it has a row in `affected.sh` and a case in `AffectedScopeTests`.
- What stays for later issues: `publish` only when the published model can change (#783); and measuring the result
  (#787).

## Alternatives considered

- **Reading the project graph instead of path prefixes:** the project files use globs and link shared source
  (`src/Modules/*/*.*/*.csproj`, `../../src/Host/**/*.cs`), which a script would have to evaluate as MSBuild does.
  Prefixes are predictable, and a table test checks every row.
- **Building in `changes` to ask the test host for the classes:** the build takes minutes, and every run would wait for
  it. Reading one attribute line per class takes a second, and a test holds it to the host's answer.
- **Four shards in a full run:** the plan estimated it, but #784 keeps the full run as it was. #787 measures and may
  change the seconds per shard.
- **Diffing against `origin/<base>` or the event's `base.sha`:** see `changes` above.
- **Running the pull request's own `affected.sh`:** a pull request that breaks the script, or changes a row, would
  decide its own scope with it, and could run less than it needs.
- **Sharding with the generator's `integration-shards.sh`:** a decision of its own; fabric 0.14.0 brings the script, and
  no job calls it. `integration-shard.sh` selects changed
  classes one by one and maps a helper to the classes that use it ([ADR
  0067](0067-the-format-check-and-the-coverage-gate-follow-the-scope.md)).
- **Searching for readers of Markdown alone:** a change to `web/Dockerfile`, `web/.dockerignore`, the error codes'
  export or `web/app/openapi.json` would leave the .NET tests that read it unrun.
- **A `labeled` trigger for `ci:full`:** every other label added to a pull request would cancel its running CI.
- **An `edited` trigger, to run again when the base changes:** GitHub sends `edited` for every change of the title or
  the description too, and with `cancel-in-progress` each would cancel the pull request's running CI.
- **Skipping `web-image` as a job:** it would fail `frontend`, which until #786 ran on every push.
- **Letting the script write `$GITHUB_OUTPUT` itself:** a test that runs the script inside a CI job would write into
  that job's outputs. The step appends the script's stdout, as software-fabric's own CI does with its profile script
  (`complete-profiles.sh >> "$GITHUB_OUTPUT"`).
