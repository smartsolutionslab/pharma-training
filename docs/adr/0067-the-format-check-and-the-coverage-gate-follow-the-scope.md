# 0067: The format check and the coverage gate follow the scope, ahead of the generator

**Status:** Accepted (#785, first part). Ahead of the generator under D2 of
[ADR 0066](0066-a-pull-requests-ci-runs-what-its-change-affects.md): `format.sh` and the code style that goes with it
are smartsolutionslab/software-fabric#981, `coverage-gate.proj` is smartsolutionslab/software-fabric#982. The release
that carries both replaces this ADR (#747).

## Context

- `unit` took about 9 minutes: 2.8 for `format.sh --verify-no-changes`, 2.0 for the build, 3.7 for the test projects.
- Every style and analyzer rule at `warning` already fails the Release build. What only `dotnet format` adds is
  whitespace, and loading every project is what costs its 2.8 minutes.
- The coverage gate checked every module on every run. Once `unit` runs only the affected test projects, a module whose
  tests did not run still appears in the architecture tests' report with hardly a line covered, and would fail a change
  that never touched it.
- **`test.sh` cannot follow yet.** `unit` needs every test project but `Integration.Tests`, no gate, and the reports
  kept for `backend`; the project's `--skip`, `--no-gate` and `--reports` (#519) say so. software-fabric#982's `test.sh`
  has none of them, always runs `Integration.Tests` with `--modules`, and deletes its reports. software-fabric#985 plans
  a part of a run that does what `unit` needs.

## Decision

- **Taken byte-identical** to what the generator's main (e37f6781) writes for this project's `fabric.yaml`:
  `.github/scripts/format.sh`, `.github/scripts/coverage-gate.proj` and `.editorconfig`, with the sentences of
  `AGENTS.md` and the base ADR that describe them. Nothing in them is changed here, so the upgrade has nothing to merge.
- **On a pull request the format check reads the whitespace of the changed C# files** (`--since HEAD^1`, the base branch
  as GitHub merged it, which `unit` checks out with `fetch-depth: 2`). On `main`, every night and by hand it checks
  everything. A change to `.editorconfig`, `global.json` or the script checks everything on the pull request too.
- **SA1121 is on.** `dotnet build` does not report IDE0049 (`Int32` for `int`), which until now failed in the full
  format check alone; StyleCop's SA1121 says the same in the build.
- **`backend` gates the modules in scope.** On a partial run with modules the gate gets `-p:Modules=`, and leaves out
  the Kernel, whose change makes the run full. A full run checks everything. So does a partial run without a module (a
  changed document a test reads): every unit test project still runs, so there is nothing to leave out.
  The step gives the property on every run, empty on a full one: MSBuild reads environment variables as properties, so
  the step's own `MODULES` would otherwise name modules that match nothing, and the gate would check nothing and pass
  (reported as software-fabric#1102).
- **A module in scope without a report of its own fails `backend`.** The gate checks the assemblies the reports hold, and
  passes one it never sees. A step before it fails, naming the module, unless `<Module>.Tests` left a report that holds
  the module's Domain or Application; the architecture tests' report, which names every module, does not count. It fails
  as well on a full run that lists no module, and when `modules` is not a list.
- **`test.sh` stays as it is** until software-fabric#985 is merged; #785 stays open for it. software-fabric#1102 changes
  `coverage-gate.proj` once more, so that it fails for a given module no report names. The final file comes with
  `test.sh`; the step above stays, since the architecture tests' report names every module.

## Consequences

- The format check of a pull request takes seconds. `unit` still runs every test project, one after another.
- A module that the change does not reach is not gated on that pull request; `main` and the nightly run gate all of them.
- A new module needs its test project, `tests/Modules/<Module>.Tests`, before `backend` passes.
- A whitespace violation outside the changed files, which only a merge past CI can bring in, shows on `main`.

## Alternatives considered

- **Merging the project's three flags into software-fabric#982's `test.sh`:** the file would no longer be the
  generator's, against D2, and would conflict in #747.
- **A selection of the project's own beside `test.sh`:** a second copy of the rules that say which projects a module
  reaches, to be thrown away with software-fabric#985.
- **Making the gate itself fail on a missing module:** `coverage-gate.proj` is taken as it is; the step stands beside it.
