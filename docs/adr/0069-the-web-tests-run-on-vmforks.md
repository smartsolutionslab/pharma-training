# 0069: The web tests run on Vitest's vmForks pool, as a trial

**Status:** Accepted (#914), as a trial. The project's own setting: the generator stays on `forks` (the owner's decision of
2027-01-02), after the measurements of
[smartsolutionslab/software-fabric#1152](https://github.com/smartsolutionslab/software-fabric/issues/1152#issuecomment-8295069770).

## Context

- The web app has 228 test files with 6415 tests. On Vitest's default pool, `forks`, every file gets a new process, which
  loads jsdom and the modules again. That loading, not the tests, is most of a run.
- `vmForks` keeps a worker process and gives each file a VM context of its own in it, so jsdom and the packages are loaded
  once per worker.

## Decision

- **`web/app/vite.config.ts` names `pool: 'vmForks'` and `vmMemoryLimit: '512MB'`.** After each file Vitest compares the
  worker's used JavaScript heap with the limit and replaces the worker once it is over it. It bounds neither the whole
  process nor the run.
- **`web/app/src/test-setup.ts` puts back what jsdom's window lacks in such a context:** the web streams and
  `crypto.subtle`. Where they are there, as on `forks`, it does nothing. Without it 35 tests fail (`AgentPanel.test.ts`,
  `Home.test.ts`) with `ReadableStream is not defined`. No test needs `crypto.subtle` today; one of a real sign-in would.
- **Not `vmThreads`**, which is as fast: setting `process.env.TZ` has no effect in a thread, and tests here set it. Five
  of them failed there in software-fabric#1152.

### Measured

`vitest run` in `web/app` on 2027-01-02: 4 cores, 15 GB, Node.js 26.15.1, Vitest 5.1.2, under the machine's lock for heavy
runs. Six runs each, alternating, four pairs starting with `forks` and two with `vmForks`. Memory is the peak of the whole
process tree, shared pages counted once. Median (lowest to highest):

| | Time | Peak memory |
|---|---|---|
| `forks` | 168 s (161 to 172) | 1269 MB (1258 to 1487) |
| `vmForks`, limit and setup | 90 s (83 to 92) | 2133 MB (1967 to 2429) |
| `vmForks`, no limit, one run | 92 s | 6647 MB |

Every run but those without the setup passed the same 6405 tests, with the same 10 skipped. The times on GitHub's runner
are in #914's pull request.

## Consequences

The price, as software-fabric#1152 measured it. Seen here too, with planted tests that pass on `forks`: a leaked
`process.env`, `toStrictEqual` on a `structuredClone`, and `instanceof Error` on an error of `node:fs`.

- **The process's state can leak from one file to the next** in the same worker: `process.env` and `vi.stubEnv`, `process`
  listeners, properties set on `process` or on a Node module. A file may then pass or fail depending on which ran before it.
  `AGENTS.md` tells authors to restore it. Globals, the DOM, storage, cookies, modules and mocks do not leak.
- **Some checks fail on values from outside the context:** `toStrictEqual` on what `structuredClone`, `Response.json()` or
  a Node API returns (`toEqual` passes, except on a cloned `Map`), and `instanceof Error` or `toThrow(TypeError)` on an
  error of a Node module or a failed `fetch`.
- **A run takes more memory**, about 0.9 GB more at the peak, and more as the suite grows if the limit is taken out.
- A `fabric upgrade` that changes the `test:` setting or `test-setup.ts` conflicts there; keep the project's side while the
  trial lasts.

### Going back

- **How:** one line, `pool: 'forks'` in `web/app/vite.config.ts`. `vmMemoryLimit` and the setup then do nothing and can go
  in the same change, with the section "Web tests (project)" in `AGENTS.md`.
- **When:** at a failure that appears on `vmForks` and not on `forks` (`pnpm exec vitest run --pool=forks` in `web/app`),
  unless its cause is state a test forgot to restore, which is fixed in that test. No test is loosened, skipped or
  rewritten to fit the pool.

## Alternatives considered

- **Staying on `forks`:** the only pool where no file can affect the next, and what the generator keeps. Each run takes
  about 80 seconds more, and agents run the suite many times a day.
- **`threads`:** 5 to 8 % faster than `forks` in the generator's measurement, not worth a change.
