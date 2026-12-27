# Plan: a CI run builds and tests what a change affects, in fewer jobs

A pull request's run takes 14 to 58 minutes from its first job to its last, though no job takes more than 14.4. Every
push runs every check, whatever it changed. This plan makes a run build and test only what the change affects, and do
more of its work in parallel inside a runner instead of across more runners. Where a file the fabric generates has to
change, the change goes into the template first (section 5), as `docs/plans/fabric-alignment.md` (U2, U3) requires.

## 1. Where the time goes (measured on 2026-12-10)

Eight successful `ci` runs of that morning (`main` and agent pull requests). Durations are per job, start to end.

| Job | Median | Max | What takes the time |
| --- | --- | --- | --- |
| `e2e` | 12.2 min | 14.4 | Playwright 6.0 min (100 tests on 2 workers); the rest is setup, the AppHost's build and start |
| `integration` (×3) | 12.3 min | 14.2 | tests about 7.5, build 2.2, the application's start 1.8 (`AspireFixture`) |
| `unit` | 8.9 min | 10.5 | `format.sh --verify-no-changes` 2.8, build 2.0, tests 3.7 (one project after another) |
| `frontend` | 4.7 min | 5.0 | `pnpm test` 3.2 |
| `web-image` | 1.0 min | 1.2 | |
| `backend` | 0.3 min | 0.4 | the coverage gate |

- **Other workflows on every push:** `publish` (2 jobs, 3.1 to 4.7 min each), `cross-model-review` (3 jobs, the review
  0.6 to 2.1 min), and `red-first`, `agent-executor` and `commit-messages` (0.1 min each).
- **Jobs per push:** one push starts about 16 jobs: 8 in `ci`, 2 in `publish`, 3 in the review and 3 small checks.
- **The runners are the bottleneck, not the jobs.** The organisation is on GitHub's Free plan: 20 jobs at a time,
  shared with software-fabric, whose own CI runs 30 test shards per run. With several agent pull requests open, a
  run's jobs wait for a runner. That is why the run times above range from 14 to 58 minutes while the longest job takes 14.
- **Runner size:** a public repository's `ubuntu-latest` has 4 cores, and most steps use one at a time.
- **Integration tests by module** (`tests/Integration.Tests/shard-weights.txt`, classes grouped by name):

  | Group | Share of the weight |
  | --- | --- |
  | Organisation | 43 % |
  | Platform (AppHost, edge, broker, Keycloak, scripts) | 32 % |
  | Editorial | 10 % |
  | Compliance | 7 % |
  | Certification, Learning, Assessment, Assistant, Catalog | 1 to 3 % each |

  A change in one module needs only part of the integration tests.
- **Style is already the build's job.** `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` fail the Release build on
  every style and analyzer rule. Most of what `dotnet format` adds is whitespace, and loading the workspace is what
  costs the 2.8 minutes.

## 2. Who owns which file (verified against software-fabric main, 2026-12-10)

| File | Owner | Notes |
| --- | --- | --- |
| `.github/workflows/ci.yml` | template `base/core` `ci.yml.sbn` | The template has `backend`, `frontend` and `e2e`; packs fill the steps through `ci.*-steps` slots. `unit`, `integration`, `web-image` and the aggregating `backend` are this project's edits (#519, #568). |
| `.github/scripts/test.sh`, `coverage-gate.proj` | template, pack `backend/test/framework/xunit` | `test.sh` already takes a list of test projects. |
| `.github/scripts/format.sh` | template `base/core` | |
| `.github/scripts/e2e.sh` | template `frontend/framework/vue` | It runs `pnpm e2e` with no arguments. |
| `.github/workflows/publish.yml` | this project | Deployment is not a pack yet (software-fabric#867, #868). |
| `.github/scripts/integration-shard.sh`, `tests/Integration.Tests/shard-weights.txt` | this project | |

No template does change detection or caching, and no upstream issue plans either. software-fabric#712 measured NuGet and
pnpm caches in the generator's own CI, found no time saved and closed the issue. The generator's own CI selects the
profiles a change affects (software-fabric#241); its aggregator and matrix patterns are reused here.

## 3. Decisions (owner, 2026-12-10)

- **D1. A pull request runs what it affects.**
  - A full run happens on `main`, nightly, by hand, and on a pull request labelled `ci:full`.
  - A path the rules do not know, or a shared one, makes the run full.
  - Anything that breaks indirectly shows up on `main` at the latest.
- **D2. The project's own files change at once; generated files change in the template first.**
  - The project's own files are `publish.yml`, `integration-shard.sh`, the project's jobs and new scripts.
  - A generated file changes once the template change is merged upstream. The project then takes the change before
    the release that carries it, byte-identical, with an ADR "ahead of the generator" naming the upstream issue.
  - This extends U3 of `docs/plans/fabric-alignment.md` to these CI changes. The template is not reformatted or rewritten
    here in any other way.
- **D3. Parallel inside a runner, in few jobs.**
  - Test projects run side by side, and Playwright gets more workers.
  - Integration shards are as many as the selected tests need: one for most changes, at most four.
  - No job is split only to shorten one run, since every extra job waits for one of the organisation's 20 runners.

## 4. Design

### 4.1 Scope of a change

A `changes` job runs first: a shallow fetch of the base, then `affected.sh`. It reads the paths the pull request
changes against its merge base and gives every later job its scope. A run's scope is the union of its paths' scopes,
and a path that makes the run full makes it full.

| Path | Scope |
| --- | --- |
| `src/Modules/<M>/**`, `src/Services/<M>/**`, `tests/Modules/<M>.Tests/**` | backend of module `M` |
| `tests/Integration.Tests/<Class>.cs` (a test class) | that class, in the integration job |
| `web/app/src/modules/<m>/**` | the web app, plus the end-to-end specs tagged `@<m>` |
| `web/app/e2e/<name>.spec.ts` | the web app, whose lint, format and tag check cover the spec (#786), plus that spec |
| `web/app/openapi.json` | the web app, plus the tests that read it (below) |
| any other file under `web/` | the web app, plus every end-to-end spec, plus the tests that read it (below) |
| Markdown under `docs/`, or at the root | only the tests that read it (below); none if no test names it |
| anything else (`src/Kernel`, `BuildingBlocks*`, `Contracts`, `Host`, `Edge`, `AppHost`, `ServiceDefaults`, `MigrationRunner`, `DemoSeeder`, `tests/Fakes`, other test projects, `Directory.*`, `global.json`, `.config/`, `.github/`, `build/`, `.editorconfig`, `fabric.yaml`, an unknown path) | full |

- **Why a module is safe to scope.** Modules never reference each other and talk only through `src/Contracts`, which is
  shared, so a change confined to one module cannot break another's code. The architecture rules
  `ServicesDoNotReferenceEachOther` and `EveryServiceHostRunsExactlyOneModule` already enforce that.
- **The rules match path prefixes; they do not read the project graph.** The project files use globs and link shared
  source (`src/Modules/*/*.*/*.csproj`, `../../src/Host/**/*.cs`), which a graph script would have to evaluate the way
  MSBuild does. Prefixes are predictable, and a table test checks every rule.
- **A changed file outside the code rows also runs the tests that read it** (as built in #782, ADR 0066). That applies to `openapi.json`, every other file under `web/`, and Markdown.
  - A test source names the file between quotes.
  - A reader under `tests/` sets `backend`, a web test sets `web`, and an e2e spec sets `e2e`.
  - Every reader joins `doc-tests`.
  - So an `openapi.json`-only change runs `OpenApiDocumentTests`. A README-only change runs the rules that read the README, such as `DeployChecksTheResourceProvidersFirst`. A change to `web/Dockerfile` runs `WebBuildRunsOnTheNodeItShips` and `AppHostEdgeTests`.
- **The outputs** are written to `$GITHUB_OUTPUT`:
  - `scope`: `none`, `partial` or `full`;
  - `backend`, `web`, `e2e`: `true` or `false`;
  - `modules`: a JSON array;
  - `integration-classes` and `e2e-specs`: what a changed test file selects;
  - `doc-tests`: the test files that read a changed file outside the code rows. Some are helpers rather than test classes (`ErrorCodeCatalog.cs`); P2 and P4 map each to the test project, or the integration classes, that contain it.

### 4.2 Jobs

| Job | Runs when | What changes |
| --- | --- | --- |
| `changes` | always | new; about 20 seconds |
| `unit` | `backend` | Only the affected test projects run, side by side (`test.sh`, section 5 F2):<br>• `tests/Modules/<M>.Tests`;<br>• every test project whose project file names `src/Modules/<M>/` or a glob over `src/Modules/`, except `Integration.Tests`, which only the `integration` job runs;<br>• `Architecture.Tests`;<br>• the test project of every `doc-tests` entry under `tests/`, other than `Integration.Tests`.<br>The coverage gate checks only the modules in scope, and the Kernel only in a full run. The format check covers only the changed C# files, whitespace only (F3). |
| `integration` | `backend`, or `integration-classes` not empty | Selects the classes tagged with the scope's modules or `All`, plus the changed classes and the classes of every `doc-tests` entry under `tests/Integration.Tests/` (a helper such as `ErrorCodeCatalog.cs` selects the classes that use it); platform classes run only in a full run. The shard count comes from the selected weight, 1 to 4, through a matrix the `changes` job outputs. |
| `backend` | always | Fails unless `changes` succeeded and `unit` and `integration` succeeded or were not needed for the scope. |
| `frontend` | `web` | It still fails first when `web-image` did not succeed, as today. |
| `web-image` | `web` | |
| `e2e` | `e2e` | Runs only the selected specs: those tagged with an affected module, and with a web change outside the modules, all of them. Workers stay at 2: 3 and 4 save less than a minute next to the application (measured in #786, ADR 0068). |
| `publish` | on a pull request, through the workflow's own `paths:` filter, when the published model can change; on `main`, always | What the published model is built from (checked in #783):<br>• `src/AppHost`, `src/Services`, `src/Edge`, `src/MigrationRunner`;<br>• `src/Contracts` and the modules' `*Consumer.cs` files, since each event is a topic and each consumer a subscription with role assignments (ADR 0053);<br>• the root `Directory.*`, `global.json`, `aspire.config.json`;<br>• `publish.yml`, `deploy.yml`, `.github/scripts/check-deploy-*`.<br>Every other module file stays out. Both environments run in one job, which builds the AppHost once. |

- **A job that is not needed is skipped, and a skipped job reports success.** That is safe only because of two rules:
  - a job that needs another checks that one's result itself, as `frontend` does with `web-image` today;
  - `backend` always runs, and fails when `changes` failed, so a broken scope cannot pass a run by skipping everything.
- **No branch rule requires a check today** (the `main` ruleset has none), and no script reads the checks' names.
- **The review, red-first and commit checks stay as they are.**

### 4.3 Integration test classes declare their modules

- **The trait.** Every class in `tests/Integration.Tests` carries one of three:
  - `[Trait("Module", "<Module>")]`, once per module whose change can alter what the class checks;
  - `[Trait("Module", "All")]` when any module's change can alter it: the OpenAPI document, paged lists, migrations
    and roles per module, the samples' absence;
  - `[Trait("Scope", "Platform")]` when only shared code can alter it: the broker, Keycloak and the scripts. Classes that read
    every service from the AppHost's model are `All` (#842), since the AppHost lists `src/Services`.

  If unsure, use `All`.
- **A test fails a class that carries none.** It lives in `Integration.Tests` beside `IntegrationShardsTests`.
- **Selecting and sharding.** `integration-shard.sh` takes the selection and lists the matching classes through the
  test host (`-list classes` with trait filters). It then balances shards over those classes, by the existing weights.
  As built in #784 (ADR 0066), the `changes` job has no build, so its `select` command reads the traits in the sources
  and a test holds them against the test host; a full run keeps its three shards.

### 4.4 End-to-end specs declare their modules

- **The tag.** Every spec carries a Playwright tag: `@<module>` for each module it exercises, or `@app` for the shell,
  sign-in and journeys across modules.
- **Selection.** `e2e.sh` passes its arguments on to `playwright test`, so the job can pass `--grep` and `--workers`.
- **A check fails a spec without a tag.**

### 4.5 What the run costs afterwards (estimate)

| Change | Run today | Run afterwards | Jobs per push today → afterwards |
| --- | --- | --- | --- |
| documentation only | about 12 min | about 1 min (4 when a test names the document) | 16 → 8 |
| one module, not Organisation | 12 to 14 | about 8 to 9 (integration 1 shard, e2e its specs) | 16 → 11 |
| Organisation | 12 to 14 | about 10 (2 shards) | 16 → 12 |
| web app, one module's page | about 12 | about 6 | 16 → 11 |
| shared code, or `main` | about 12 | about 10 to 11 (4 shards, more Playwright workers) | 16 → 16 |

- **The times leave out the wait for a runner.** That wait is where most of the 14 to 58 minutes went, and fewer jobs per
  push shorten it.
- **Six jobs per push stay whatever the change:** the review's three and the three small checks.

### 4.6 Not in this plan

- **NuGet, pnpm or build caches.** The generator measured no gain from them (software-fabric#712).
- **Larger runners or a paid plan.** That is a cost decision for the owner.
- **Sharing build outputs between jobs.** It moves hundreds of MB per job. Measure it first, if the build is still on
  the critical path after P1 to P5.
- **`cross-model-review`.** Its 3 jobs stay as they are.

## 5. Upstream (software-fabric)

The issues are public and stand alone (U8). They describe the generated shape, never this project.

| # | Change | Template | Lane |
| --- | --- | --- | --- |
| F1 | A `changes` job and `affected.sh` (section 4.1, generic: modules found under `src/Modules/*`, never listed). `frontend` and `e2e` are skipped when not needed; `backend` always runs and fails when the scope could not be computed. Full on the default branch, on `schedule`, on `workflow_dispatch` and with the label `ci:full`; a nightly run. Comes with a table test of the rules. | `base/core` `ci.yml.sbn`, new script | ci |
| F2 | `test.sh` runs its test projects in parallel (`--parallel <n>`, default the core count), each project's output printed whole, the exit code failing if any fails. With `--modules <M,…>` it selects the affected projects as in section 4.2. `coverage-gate.proj` takes `-p:Modules=` and checks only those modules, and the Kernel only without it. | `backend/test/framework/xunit` | packs-backend |
| F3 | `format.sh --since <ref>` checks only the C# files changed since `ref`, with `dotnet format whitespace --folder --include`. A test shows that a style violation fails the Release build, so the build covers style and analyzers. | `base/core` `format.sh.sbn` | ci |
| F4 | `e2e.sh` passes its arguments to `playwright test`. Specs carry `@<module>` or `@app`: the generated sample spec its module's tag, and a check fails a spec without one. | `frontend/framework/vue` | packs-frontend |
| F5 | Integration test classes declare their modules (section 4.3): the module's generated tests carry their module, the cross-module ones `All`, and a test fails a class that declares nothing. `test.sh --modules` filters `Integration.Tests` by it. | `backend/test/integration/aspire-fixture` | packs-backend |
| F6 | Proposal (U6): integration shards balanced by measured weight over the selected classes, as a pack feature. | `aspire-fixture` | ci |

## 6. Project issues

All are lane `infra`. P1 to P3 depend on no upstream issue and can start at once.

| # | Change | Depends on |
| --- | --- | --- |
| P1 | The `changes` job and `affected.sh` under the name and path F1 gives them (U6), with its table test. `unit`, `integration` and `web-image` take their scope; `backend` passes for a job that was not needed. The label `ci:full`. An ADR records D1 to D3. Done: #794, ADR 0066. | |
| P2 | Traits on every integration test class, the test that fails a class without one, selection and the shard count in `integration-shard.sh` and the `integration` matrix (section 4.3). The integration classes of every `doc-tests` entry are selected too. Built in #784, ADR 0066. | P1 |
| P3 | `publish` only when the published model can change, both environments in one job. Done: #793. | |
| P4 | Take F2 and F3 byte-identical (ADR ahead of the generator); `unit` runs only the affected test projects, side by side, with the gate per module and the format check per changed file. The test project of every `doc-tests` entry runs too; `Integration.Tests` never runs in `unit`. F3 and the gate are taken (ADR 0067); `test.sh` waits for F6, whose parts leave out `Integration.Tests` and keep the reports. | P1, F2, F3, F5, F6 |
| P5 | Take F1's gating of `frontend` and `e2e`, and F4, byte-identical. Tag every end-to-end spec. Measure 3 and 4 Playwright workers, and keep the faster one that stays green on three full runs. Built in #786, ADR 0068: 3 and 4 workers save less than a minute, so Playwright keeps 2. | P1, F1, F4 |
| P6 | After P1 to P5: the median run time and jobs per push over ten pull-request runs, against section 1, recorded in the ADR. Refresh `shard-weights.txt`. | P2 to P5 |

## 7. Risks

- **An indirect break slips past a pull request.** D1 accepts that: `main` and the nightly run are full, and a pull
  request can ask for a full run with `ci:full`. Paths the rules do not know make the run full.
- **A class tagged too narrowly.** Its tests then do not run for a change that alters what it checks. The rule for
  doubt is `All`, and the full runs still execute every class.
- **More Playwright workers next to the whole application.** CPU and memory are shared with the AppHost's services
  (#543, #580). P5 measured before raising the count, and kept 2 (ADR 0068).
- **Taking a template change ahead of the release.** The project's copy must stay byte-identical to the template's
  output. The upgrade that carries the release then has nothing to merge in those files.

## 8. Issues

Created on 2026-12-10. Upstream issues are public and stand alone (U8). Project issues wait on them through
`## Depends on` (U9). None is labelled `agent:ready`: triage decides that.

| Plan | Upstream issue | Lane |
| --- | --- | --- |
| F1 `changes` job and `affected.sh` | software-fabric#980 | ci |
| F2 `test.sh` in parallel, `--modules`, gate per module | software-fabric#982 | packs-backend |
| F3 `format.sh --since` | software-fabric#981 | ci |
| F4 `e2e.sh` arguments, spec tags | software-fabric#983 | packs-frontend |
| F5 Integration test classes declare their modules | software-fabric#984 | packs-backend |
| F6 Proposal: shards by measured weight | software-fabric#985 | ci |

| Plan | Project issue | Depends on |
| --- | --- | --- |
| P1 `changes` job, `affected.sh`, skipping the project's own jobs | #782 | |
| P2 Integration selection and shard count | #784 | #782 |
| P3 `publish` by path, one job | #783 | |
| P4 `unit`: affected projects side by side, gate per module, format per file | #785 | #782, software-fabric#981, #982, #984, #985 |
| P5 `frontend` and `e2e` by scope, spec tags, Playwright workers | #786 | #782, software-fabric#980, #983 |
| P6 Measure and record | #787 | #783 to #786 |
