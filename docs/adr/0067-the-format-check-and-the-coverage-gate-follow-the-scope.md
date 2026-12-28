# 0067: The format check and the coverage gate follow the scope

**Status:** Accepted (#785, in two parts); fabric 0.14.0 replaced the parts taken ahead of it (#747). They were ahead of
the generator under D2 of
[ADR 0066](0066-a-pull-requests-ci-runs-what-its-change-affects.md): `format.sh` and the code style that goes with it
are smartsolutionslab/software-fabric#981, `test.sh` is #982, #984 and #985 there, `coverage-gate.proj` #982 and #1102.
`format.sh`, `test.sh`, `coverage-gate.proj` and
`.editorconfig` are the generator's now, unchanged, and [base-core](fabric/base-core.md) and
[the xUnit ADR](fabric/backend-test-framework-xunit-v3.md) decide them. What stays the project's: `unit` as a job of its
own with its `test-selection`, the shards, the gate's step in `backend`, and the step that fails for a module without a
report.

## Context

- `unit` took about 9 minutes: 2.8 for `format.sh --verify-no-changes`, 2.0 for the build, 3.7 for the test projects.
- Every style and analyzer rule at `warning` already fails the Release build. What only `dotnet format` adds is
  whitespace, and loading every project is what costs its 2.8 minutes.
- The coverage gate checked every module on every run. Once `unit` runs only the affected test projects, a module whose
  tests did not run still appears in the architecture tests' report with hardly a line covered, and would fail a change
  that never touched it.
- **`unit` needs three things of `test.sh`:** every test project but `Integration.Tests`, no gate, and the reports kept
  for `backend`. The project's own flags `--skip`, `--no-gate` and `--reports` (#519) did that. The generator's `test.sh`
  could not until software-fabric#985 gave it parts: `--part unit` does all three.

## Decision

- **Taken byte-identical** to what the generator's main writes for this project's `fabric.yaml`:
  `.github/scripts/format.sh` and `.editorconfig` (at e37f6781), `.github/scripts/test.sh` and
  `.github/scripts/coverage-gate.proj` (at 13f2a065), with the sentences of `AGENTS.md`, the base ADR and the xUnit ADR
  that describe them. Nothing in them is changed here, so the upgrade has nothing to merge.
- **On a pull request the format check reads the whitespace of the changed C# files** (`--since HEAD^1`, the base branch
  as GitHub merged it, which `unit` checks out with `fetch-depth: 2`). On `main`, every night and by hand it checks
  everything. A change to `.editorconfig`, `global.json` or the script checks everything on the pull request too.
- **SA1121 is on.** `dotnet build` does not report IDE0049 (`Int32` for `int`), which until now failed in the full
  format check alone; StyleCop's SA1121 says the same in the build.
- **`backend` gates the modules in scope.** On a partial run with modules the gate gets `-p:Modules=`, and leaves out
  the Kernel, whose change makes the run full. A full run checks everything. A partial run without a module (a changed
  integration test class, a changed document a test reads) runs the selected tests' projects alone, so the gate has
  nothing to check and says so; with no selection at all, every unit test project ran and the gate checks everything.
  The step gives the property on every run, empty on a full one: MSBuild reads environment variables as properties, so
  the step's own `MODULES` would otherwise name modules that match nothing, and the gate would check nothing and pass
  (software-fabric#1102). The gate now also fails for a given module of which no report holds an assembly.
- **A module in scope without a report of its own fails `backend`.** The gate counts any report that holds
  the module's assembly. A step before it fails, naming the module, unless `<Module>.Tests` left a report that holds
  the module's Domain or Application; the architecture tests' report, which names every module, does not count. It fails
  as well on a full run that lists no module, and when `modules` is not a list.
- **`unit` runs the test projects the change reaches, side by side.** `changes` turns its outputs into `test.sh`'s
  arguments, `test-selection`, as the generated `changes` job does under the same name: `--modules` with the modules in
  scope, and `--source` for each changed integration test class and each test under `tests/` that reads a changed file.
  `unit` adds `--part unit`. That runs each module's own tests, every project that references one, directly or through
  another project, the sources' projects and `Architecture.Tests`, but never `Integration.Tests`. An empty selection, as
  on a full run, runs every project. Those that start the AppHost (`Rag.Tests`, `AdvisoryLocks.Tests`) run alone, after
  the others.
- **The project keeps its own shards and its own gate step.** `test.sh`'s `--shards`, `--plan`, `--part <i>/<n>` and
  `--part gate` call the generator's `integration-shards.sh`, which no job here uses: `integration-shard.sh` selects changed
  classes one by one, maps helpers to the classes that use them, and reads the project's measured weights (ADR 0066).
  Switching to the generator's is a decision of its own.

## Consequences

- The format check of a pull request takes seconds, and `unit` tests what the change reaches.
- `unit` leaves its reports in `TestResults/coverage`, where `test.sh` writes them; `integration` and `backend` keep
  `coverage/`.
- A test that reads a module's sources from disk without referencing the module does not run on that module's change
  unless it is in `Architecture.Tests`. No such test exists today.
- A module that the change does not reach is not gated on that pull request; `main` and the nightly run gate all of them.
- A new module needs its test project, `tests/Modules/<Module>.Tests`, before `backend` passes.
- A whitespace violation outside the changed files, which only a merge past CI can bring in, shows on `main`.

## Alternatives considered

- **Merging the project's three flags into software-fabric#982's `test.sh`:** the file would no longer be the
  generator's, against D2, and would conflict in #747.
- **Taking `integration-shards.sh` and the generated jobs as well:** that is the upgrade (#747), with the class
  selection above to settle first.
- **A selection of the project's own beside `test.sh`:** a second copy of the rules that say which projects a module
  reaches, against software-fabric#985's own.
- **Making the gate itself fail on a missing module:** `coverage-gate.proj` is taken as it is; the step stands beside it.
