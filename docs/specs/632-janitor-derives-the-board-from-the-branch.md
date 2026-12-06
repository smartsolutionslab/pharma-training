# #632 — The janitor derives the board from the branch

Spec, plan and tasks for "Make the board janitor's repairs safe without compare-and-swap". Written against the code as
it will be once #630 is merged (`origin/claude/janitor-review-fixes` at `e8673d74`): `.github/scripts/board/janitor.sh`,
`lib.sh`, `next.sh`, `release.sh`, `escalate.sh`, `return-to-todo.sh`, `closed.sh`, and
`tests/Integration.Tests/BoardJanitorTests.cs`.

## 1. Relies on

- **`docs/adr/fabric/base-fabric.md` (Board protocol)**: the branch is the lock and moves only by fast-forward `git
  push`; `agent:claimed` is a pre-filter, not a lock; labels and board fields have no compare-and-swap; the janitor runs
  hourly, without a concurrency group; board fields are optional (`.github/board.env`), and the scripts use REST except
  for the fields (`gh project`).
- **AGENTS.md, "Board protocol"**: "An issue with a human assignee belongs to that human, without exception"; escalation
  labels (`needs:*`, `agent:blocked`); "Unknown is not none" (already the janitor's rule).
- **ADR precedent for amending a generated fabric ADR**: #532 (`745078cc`) added a numbered ADR (0053) and an
  `## In this project` section to the generated `docs/adr/fabric/backend-bus-library-wolverine.md`. This issue does the
  same for `base-fabric.md`.

## 2. Why every earlier patch opened the next race

Each patch made one *transition* ("free this claim", "restore that claim", "mend this field") and guarded it with a read
taken earlier. With no compare-and-swap on labels and fields, any transition can be overtaken; when it fails or is
overtaken half-way, the result is a state that neither pass visits again (an active branch keeps pass 2 away; an open
pull request or a fresh head keeps pass 1 away). The four gaps are all "a state no run looks at again":

| Gap | Left behind | Why no later run repairs it today |
|---|---|---|
| 1 failed restore | active branch, label on, Status Todo, Executor empty | pass 1 skips a fresh active branch; pass 2 skips an issue that has a branch |
| 2 resurrected label | parked branch with open PR, label on | pass 1 `continue`s on an open PR before it looks at whether the branch is parked; pass 2 skips an issue that has a branch |
| 3 run-wide snapshot | a person's In Review overwritten | decisions read `items` once per run (`read_items`) |
| 4 failed cleanup write vs racing claim | active branch, Status Todo (Executor possibly next.sh's) | as gap 1 |

## 3. Design

### 3.1 Principle

The janitor stops making transitions and instead **derives** the label and the two fields from the lock, for every
issue it can see, on every run:

1. **The branch is the only truth.** Its head says *active* (last commit is not `chore(board): release #n`) or *parked*;
   no branch on `origin` and no open pull request from `agent/<n>` or `agent/<n>-*` in any repository says *no claim*.
2. **The target is a function of fresh reads** (branch head, then issue, then board fields), never of a run-wide
   snapshot. A run-wide snapshot may only decide *whether to look* at an issue, never *what to write*.
3. **Only differences are written, and only over values the scripts own.** A Status a person sets (In Progress,
   In Review, Done) and an Executor no claim of this issue named are never written over.
4. **Write, then check the lock.** After writing, the janitor reads the branch again; if it moved, it derives again
   (at most three rounds in one run). A step that fails abandons the issue for this run.
5. **Every state with a difference is visited by the next run** (the candidate set below), so 2–4 make the board
   converge: whatever a failure, a crash or a racing writer leaves, the next run that sees the branch stand still
   derives the same target and writes it.

The lease is the one transition left, and it is a compare-and-swap already: `board_park "$issue" … "$head"` parks only
the head whose age was checked. After it, the issue is simply derived again (now parked).

### 3.2 Inputs, per issue, in this order (all fresh)

1. **Lock** `L`: `board_branch_for <n>` (ls-remote); with a branch, `board_fetch` → head `H`:
   - `A` active: `H` is not a release commit. `E_claim` = the `Agent-Executor` of the newest
     `chore(board): claim #<n>` commit reachable from `H` (local `git log`, no API call).
   - `P` parked: `H` is a release commit. `E_park` = its `Agent-Executor` (board_park signs it with the claimer's).
   - no branch: list open pull requests (every page, `board_pages`), freshly for this issue:
     - `F` held by review: one has `head.ref` matching `^agent/<n>(-.*)?$` (a fork's included);
     - `N` no claim: none does.
   - `U` unknown: any of these lookups failed.
2. **Issue** `I` (`board_issue`): `open`/`closed`; `escalated` = any label `agent:blocked` or `needs:*`; `labelled` =
   has `agent:claimed`; `assigned` = any assignee.
3. **Board fields** (only with a board): Status `S`, Executor `X`, item id — fresh, from `gh project item-list`
   (`.status`, `.executor`), right before the writes. See 3.6 for the snapshot used to skip this read.
4. **Executors the scripts wrote** `K`: with a branch, the `Agent-Executor` of every `chore(board): claim #<n>` commit
   reachable from `H` (local git); without one, the executor named in every `<!-- board:claim -->` comment on the issue
   ("Claimed by \`<executor>\`", which `next.sh` writes), read only when `X` is non-empty and a clear is wanted.

### 3.3 Ownership of values

- **Status written by the scripts**: none (no item, or no value), `Todo`, `Claimed`, `Blocked` (`next.sh` Claimed,
  `release.sh` and `return-to-todo.sh` Todo, `escalate.sh` Blocked). The janitor changes `S` only when `S` is one of
  these. `In Progress`, `In Review`, `Done` and any other option are a person's (or a Project workflow's) and are never
  written by the janitor. (`Blocked` as script-owned: see open question Q1.)
- **Executor written by the scripts**: only executors a claim of this issue named (`K`). The janitor writes `X` only when
  `X` is empty or `X ∈ K`. Any other non-empty `X` was set by someone else and stays.

### 3.4 State table

`L` × issue → target label, Status (applied only if `S` is script-owned and differs), Executor (applied only under 3.3).
A closed issue is skipped entirely (`closed.sh` owns it). `F` and `U` write nothing.

| L | Issue | Lease step | agent:claimed | Status | Executor |
|---|---|---|---|---|---|
| A, age ≤ lease, or an open PR from the branch | not escalated, not assigned | – | on | Claimed | `E_claim` (when `X` empty or `X ∈ K`) |
| A, any age | escalated **or** assigned | lapse as usual | untouched | untouched | untouched |
| A, age > lease, no open PR from the branch | any | `board_park(n, reason, H)`; 0 → derive again as P and comment "lapsed"; 2 → derive again; 1 → abandon | – | – | – |
| P | not escalated | – | off | Todo | clear when `X ∈ K` (it was `E_park` or an earlier claim's) |
| P | escalated | – | off | Blocked | untouched (the developer sees who escalated) |
| P | (open PR or not: irrelevant) | – | as above | as above | as above |
| N | not escalated | – | off | Todo | clear when `X ∈ K` (claim comments) |
| N | escalated | – | off | Blocked | untouched |
| F | any | – | untouched | untouched | untouched |
| U | any | – | untouched | untouched | untouched |

Notes:
- "A, escalated or assigned → untouched": an unparked branch with `needs:*` is `escalate.sh` in flight (it labels
  before it parks) or a crashed one; an assigned issue belongs to its human (AGENTS.md). The lease still applies, as today.
- An open pull request matters only for the lease of an **active** branch and for telling `F` from `N`. A parked branch
  is derived whether or not its pull request is open — this is what closes gap 2.
- Behaviour change: a parked issue whose escalation was answered (`return-to-todo.sh` removed the labels and wrote Todo)
  now also loses the ended claim's Executor at the next run, since it is in `K`. Today it keeps it until the next claim.

### 3.5 Writes and the check after them

```
reconcile(n):                                   # returns 0 settled, 1 abandoned (logged); never exits the run
  for round in 1 2 3:
    read L (3.2.1)            ; failure → return 1 ; F or N-with-nothing-to-do handled below
    if L = A and age(H) > lease:
      PR lookup for the branch (head=<owner>:<branch>) ; failure → return 1
      if none: board_park(n, "The claim lapsed: …", H) → 0: lapsed=yes; next round | 2: next round | 1: return 1
    read I                    ; failure → return 1 ; closed → return 0
    targets ← table 3.4
    read S, X freshly (unless 3.6 lets the run skip it) ; failure → return 1
    write the differences, each checked (`|| return 1`):
      A: label, then Status, then Executor
      P/N: Status, then Executor, then label        # the label last: for N it is what keeps the issue a candidate
    nothing written and nothing parked → return 0
    read L again              ; failure → return 1
    same branch name and same H → post the comment this round earned (lapse, or "freed" when N and the label came
                                  off), echo, return 0
    otherwise → next round    # a claim, release or escalation moved the branch: derive again from it
  return 1                    # still moving after three rounds: the next run derives it
```

- One loop over the **candidate set** (3.7) calls `reconcile` for each issue; an abandoned issue is logged on stderr and
  the loop goes on. A listing that fails exits 1 after the issues known so far were reconciled (as today).
- Writes within a round never decide anything from an earlier round's reads.
- `board_field` writes by item id (from the fresh read) and reads the project id and the field list once per run (they
  are schema, not state), so a field write is one `item-edit` instead of view + field-list + item-list + edit today.

### 3.6 The run's snapshot, only to decide whether to look

One `gh project item-list` at the start of the run. For an issue whose snapshot `S`/`X` already equal the targets from
fresh `L` and `I`, the fresh field read and the field writes are skipped this run. Safe because the snapshot never
causes a write: a value changed after the snapshot is found by the next run. Every write decision uses the fresh read.

### 3.7 Candidate set (the second pass becomes the same derivation)

Every open issue that has **any** of:
1. a branch `agent/<n>` or `agent/<n>-<slug>` on `origin` (today's first pass);
2. the label `agent:claimed` (today's second pass);
3. Status `Claimed` in the run's snapshot (new: a label already removed but Claimed left, or a stale `Claimed` written
   after the label came off), and, subject to Q1, Status `Blocked` without an escalation label.

The "second pass" is then just `reconcile` reaching `L = N`: "no branch and no open PR from `agent/<n>` → no claim".
Without a board, 3 is empty and the run is labels and comments only, as today.

### 3.8 Failure behaviour

| Fails | Effect this run | Next run |
|---|---|---|
| ls-remote / fetch / PR listing / issue read / field read | issue abandoned before any write | derives from scratch |
| a field write | later writes of the round skipped; for N the label stays on | issue is a candidate (branch, label, or Claimed) and is derived again |
| a label write | as above | same |
| the check after writes | issue abandoned | same — a branch that appeared is now `A`, which is derived every run |
| `board_park` (1) | issue abandoned, nothing written | lease re-evaluated |
| the comment | logged; nothing else depends on it | not repeated (it marks an event that already happened) |
| item-list snapshot | treat every issue as needing the fresh read (no skip); candidate class 3 empty this run, and the run exits 1 at the end | full |

### 3.9 How each gap is closed

1. **Failed restore.** The left state is `A` + Status Todo/Executor empty. `A` is now derived on every run whatever its
   age or pull request: next run writes Claimed and `E_claim`.
2. **Resurrected label.** Whatever order the janitor's label write and `release.sh`'s unclaim and park land in, the end
   state is `P` + label on; `P` is derived regardless of the open PR, so the next run (or the same run, if the post-write
   check sees the park) removes the label and puts Claimed back to Todo.
3. **Run-wide snapshot.** Every write is decided from a field read taken just before it for that issue; the snapshot can
   only skip work.
4. **Failed cleanup write vs a racing claim.** The left state is `A` + Status Todo: as gap 1. A failed post-cleanup
   lookup or fetch leaves the same state and is healed the same way.

### 3.10 Races with each writer

- **next.sh** (push claim → re-check eligibility → label, Claimed, Executor, comment). Janitor deriving `P`/`N` writes,
  then re-reads the lock. Either it sees the claim (derives `A`, restores label/Claimed/`E_claim` in the same run), or
  the claim's push came after the re-read, in which case next.sh's own writes come after the janitor's and win. If the
  restoring round fails, the issue is `A` next run. Converges.
- **release.sh** (Todo, clear Executor, unclaim, park at the read head). Janitor deriving `A` may write label/Claimed
  between release.sh's writes and its park. The post-write check sees the park (derives `P` again) or not (release.sh
  parks after it); either way the end state is `P`, which the next run derives to no label, Todo, cleared Executor.
  `release.sh`'s restore path on a lost park writes the new claim's values, which match the janitor's targets.
- **escalate.sh** (needs label → park → unclaim → Blocked). Janitor seeing `A` + needs label writes nothing; seeing `A`
  before the label, it writes only what is missing, and the post-write check or the next run derives `P`/escalated →
  Blocked, no label.
- **return-to-todo.sh** (remove escalation labels, `agent:ready`, Todo). A janitor that read the labels before their
  removal and writes Blocked after return-to-todo's Todo leaves a non-escalated issue in Blocked: with a branch (`P`)
  the next run writes Todo; without one, only candidate class 3's Blocked rule (Q1) brings it back. Narrow: it needs
  the janitor to find `S ≠ Blocked` on an escalated issue, i.e. escalate.sh's own Blocked write had failed.
- **A person** setting In Progress/In Review/Done or an Executor: never written over from a stale read. Only a write
  landing between the janitor's fresh read and its write of the same field (a window of one API round-trip) can be lost
  (Q2).
- **Another janitor run** overlapping (no concurrency group): both derive from fresh reads; the slower one may write a
  value already stale, and the next run corrects it.

### 3.11 Residual risks

Self-healing (the next run converges):
- every interleaving of the janitor with next.sh, release.sh, escalate.sh and an overlapping janitor above;
- any failed read or write, a crash at any line, or a run cancelled by GitHub;
- GitHub reads that lag an acknowledged write (label or Project field): a round may derive from a stale read, the next
  run's reads see the write.

Not self-healing:
- **R1 (Q2)** a person's Status or Executor written in the round-trip between the janitor's fresh read and its write is
  overwritten, and no later run knows to put it back. Closing it needs compare-and-swap, which neither the labels API nor
  ProjectV2 offer.
- **R2** a person deliberately setting a script-owned value (Todo on an active claim, Claimed on a parked one, Blocked
  without an escalation label under Q1's default) is reverted by design: the field shows the lock.
- **R3** an `A` branch with an escalation label whose `escalate.sh` crashed between labelling and parking, with an open
  PR, is never lapsed or repaired (unchanged from today; the developer sees `needs:*`).
- **R4** a board with more than 1000 items: `item-list --limit 1000` (as today) misses items; their fields read as none.
  Unchanged from today; raise the limit or switch to a per-issue query if the board grows (not in scope).
- **R5** `F` (open PR from `agent/<n>` in a fork, branch gone on origin) holds the label for as long as the PR is open,
  as today.

### 3.12 Cost per run

B = `agent/` branches on origin (32 today), B₀ = those whose issue is open, C = branchless candidates, p = item-list
pages (`ceil(items/100)`, ≤ 10), W = writes.

| | Today (post-#630) | Proposed, steady state (nothing to repair) |
|---|---|---|
| git | 1 ls-remote + B₀ fetches | 1 ls-remote + B₀ fetches + 1 ls-remote per C |
| REST reads | B issue reads + B₀ PR lookups + claimed list + all open PRs list + per-C issue | B issue reads + PR lookups only for active branches past the lease + claimed list + per-C (open PRs pages + issue) |
| GraphQL (Projects) | p, only when a parked branch needs it; per field write 3 reads + 1 edit | p once (snapshot) + project view and field-list once; nothing per issue |
| per repaired issue | — | + p (fresh read) + 1 ls-remote + 1 fetch + W (one request each; + comments pages only when an Executor is to be cleared on a branchless issue) |

Steady state is cheaper than today in REST (no PR lookup per fresh branch) and costs one board read per run; repairs
cost about p + W + 2 extra calls each. Far inside GitHub's hourly limits (5000 REST, 5000 GraphQL points).

## 4. ADR amendment to propose

**New numbered ADR** `docs/adr/0060-the-janitor-derives-the-board-from-the-branch.md` (next free number when written;
0059 is the latest on main), and an `## In this project` section appended to `docs/adr/fabric/base-fabric.md`, plus a
rewritten **Lease** bullet there. Proposed text:

`docs/adr/fabric/base-fabric.md`, the Lease bullet, replace its last sentence ("Labels and board fields have no
compare-and-swap, … it only looks claimed.") with:

> Labels and board fields have no compare-and-swap, so a stale or failed write can leave them disagreeing with the
> branch: the branch is the only enforced lock, and the janitor derives `agent:claimed`, `Status` and `Executor` from it
> on every run (docs/adr/0060), so until its next run an issue may only look claimed or free.

Appended section:

> ## In this project
>
> The janitor does not move claims between states; it derives the label and the board fields from each claim's branch
> on every run, from reads taken just before it writes, and writes only the values the scripts own (docs/adr/0060).

ADR 0060 body:

> # 0060: The janitor derives the board from the branch
>
> **Status:** Accepted (#632). Amends the board protocol (`docs/adr/fabric/base-fabric.md`).
>
> ## Context
> The janitor repaired claims by writing `agent:claimed`, `Status` and `Executor`, none of which has a compare-and-swap.
> On #630 each repair added for one race opened the next: a failed restore left a live claim in Todo; a repair put the
> label back on a claim being released; decisions used a board read from the start of the run; a failed cleanup write
> left a racing claim in Todo. Each left a state no later run looked at.
>
> ## Decision
> - The branch `agent/<issue>` is the only truth. Active (its last commit is not a release), parked, or gone with no open
>   pull request from `agent/<issue>`: these decide the label and the fields; nothing else does.
> - Every hour the janitor derives, for every open issue with such a branch, the label `agent:claimed`, or Status
>   `Claimed` (or `Blocked`, Q1), the target: active → labelled, Claimed, the claim's executor; parked or gone → no label,
>   Todo and no executor, or Blocked with its executor kept when escalated. An active claim that is escalated or assigned
>   to a person is left to the lease. A closed issue is left to `closed.sh`.
> - It writes only differences, from reads of that issue taken just before the write, never from a read of the whole run.
>   After writing it reads the branch again and derives again when it moved. A read or write that fails leaves the issue
>   to the next run, which derives it from scratch.
> - It writes only what the scripts own: a Status of none, Todo, Claimed or Blocked, and an Executor that is empty or was
>   named by a claim of the issue. In Progress, In Review, Done and any Executor someone else set are never written.
> - The lease is the one transition: the janitor parks the head whose age it checked, then derives as for any parked branch.
>
> ## Consequences
> - Whatever a crash, a failed call or a racing writer leaves, the next run that finds the branch still derives the same
>   values: the board converges within an hour.
> - A person's write in the moment between the janitor's read and its write of the same field can still be lost (no
>   compare-and-swap exists). A person who sets a script-owned value by hand sees it reverted: use `release.sh`,
>   `escalate.sh` or a `needs:*` label, not the field.
> - Each run reads the board once, and each issue to repair once more; each field write is one call.

AGENTS.md, "Board protocol", add one bullet (text, after "Push at least every two hours"):

> - **The janitor keeps `agent:claimed`, Status and Executor in line with the branch** every hour. Never set Todo, Claimed
>   or Blocked, or a claim's executor, by hand; release or escalate instead. In Progress, In Review and Done are yours.

## 5. Tasks (red first, one commit each, shippable in this order)

Each commit: `<type>(ci): …` (the scope used by #630), trailer `Agent-Executor`, the board scripts under
`.github/scripts/board/`. Run the tests with
`dotnet test --project tests/Integration.Tests/Integration.Tests.csproj -- --filter-class SmartSolutionsLab.PharmaTraining.Integration.Tests.BoardJanitorTests`
(they need git and bash, not Docker). Test code obeys the architecture rules that scan `tests/`
(`DeclaredParametersAreOnePerLine`, `ArgumentsOfALongCallAreOnePerLine`). Until the board is configured, every new test
creates the `Board` with a project, as the existing ones do.

### T1 `test(ci): the janitor's gh stub keeps state` — test-only refactor

- `Board`'s `gh` stub applies writes to its answers: `POST …/issues/<n>/labels` and `DELETE …/labels/<label>` change
  `issues/<n>.json` and the labelled list pages; `project item-edit` changes `project/items.json` (`status` by option
  name, `executor` text or cleared). Hooks (`on-delete`, `on-edit`) run **before** the write is applied.
- New helpers: `ParkedBranchAsync(branch, executor)` (claim then release commit), `SetStatusOnFirstEditAsync(issue,
  status)` / a generic `RunOnFirstEdit(script)`, `BoardWritesFailFrom(int nth)`, `ForgetWrites()`, `Labels(issue)`,
  `Field(issue, name)`, `PersonSets(issue, status, executor)`. `Claimed(...)` gains an `executor` (default
  `claude-cloud/lane-backend`, the stub commits' trailer) on the item and answers `issues/<n>/comments` with a
  `<!-- board:claim -->` comment naming it.
- No assertion of an existing test changes. Quote all 16 `BoardJanitorTests` passing before and after
  (`## Tests observed passing before the change`).

### T2 `refactor(ci): board fields read the schema once and write by item id`

- `lib.sh`: `board_item_state <issue>` prints item id, Status, Executor from one `gh project item-list`; the project id
  and field list are read once per process; `board_field` takes the item id when the caller has it. `next.sh`,
  `release.sh`, `escalate.sh`, `return-to-todo.sh` keep working through `board_status`/`board_executor` unchanged.
- Covered by the existing tests' exact `item-edit` lines; quote them passing before and after. No new test.

### T3 `fix(ci): the janitor decides each issue's fields from a fresh read` — gap 3

- Red test `A_status_a_person_sets_during_the_run_is_not_overwritten`: issue 130 parked and labelled (Status Claimed),
  issue 131 parked, escalated (`needs:decision`), Status `Claimed` in the snapshot; on the first `item-edit` (for 130) a
  person sets 131 to `In Review`. Assert no `item-edit --id item-131 … blocked` write and `Field(131, "status")` is
  `In Review`.
  Expected red: `writes should not contain` the line `project item-edit --id item-131 --project-id project --field-id
  status --single-select-option-id blocked`, because the current janitor decides from `read_items`'s snapshot.
- Change: `read_items`/`status_of` become the run's snapshot used only to skip (3.6); every write decision reads
  `board_item_state` for that issue first.

### T4 `fix(ci): a parked branch loses its label though its pull request is open` — gap 2

- Red test `A_parked_branch_with_an_open_pull_request_loses_a_label_put_back_on_it`: issue 130 labelled, Status Claimed,
  `agent/130` parked, an open pull request from `agent/130`. Assert the label is deleted, Status `todo` written, Executor
  cleared. Expected red: `writes should contain "DELETE repos/owner/repository/issues/130/labels/agent%3Aclaimed "` but
  the writes are empty: pass 1 `continue`s on the open pull request before checking whether the branch is parked.
- Change: fetch the head first; a parked branch is derived regardless of pull requests; the pull-request lookup moves
  after the age check and gates only the lease of an active branch.

### T5 `fix(ci): the janitor writes only the values the scripts own` — Done-when 3

Red tests (each fails on today's unconditional writes):
- `A_branchless_claim_keeps_a_status_a_person_set` — issue 130 labelled, no branch, Status `In Review`. Expected red:
  writes contain `… status --single-select-option-id todo` (pass 2 writes Todo unconditionally). Label is still removed.
  (Stub: add an `In Review` option to `project/fields`.)
- `A_branchless_claim_keeps_an_executor_no_claim_named` — labelled, no branch, Executor `alice`, the claim comment names
  `claude-cloud/lane-backend`. Expected red: writes contain `… executor --clear`.
- `A_parked_claim_keeps_a_status_a_person_set` — labelled, parked, Status `In Review`. Expected red: writes contain
  `… item-130 … todo`.
- Change: 3.3's rules; `K` from claim commits (`git log --grep '^chore(board): claim #<n>$'` over `H`) and, without a
  branch, from `board:claim` comments (every page).

### T6 `fix(ci): the janitor derives active claims too` — gaps 1 and 4

Red tests:
- `A_racing_claim_whose_restore_failed_gets_Claimed_and_its_executor_on_the_next_run` (gap 1): labelled, no branch,
  Status Claimed; the branch is pushed on the first `item-edit`; `BoardWritesFailFrom(3)` (the restore's Status write
  fails). Run, then `BoardWritesFail(false)`, `ForgetWrites()`, run again. Assert the second run writes
  `… status --single-select-option-id claimed` and `… executor --text claude-cloud/lane-backend`, and `Labels(130)`
  contains `agent:claimed`. Expected red: the second run's writes are empty (fresh active branch skipped by pass 1,
  existing branch skipped by pass 2).
- `A_claim_recorded_while_the_janitor_frees_it_is_repaired_after_a_failed_cleanup_write` (gap 4): labelled, no branch,
  Status Claimed; on the first `item-edit` the hook pushes `agent/130` and records next.sh's claim (Status Claimed,
  Executor `claude-cloud/lane-backend`), then the janitor's Todo lands; `BoardWritesFailFrom(2)` (Executor clear fails).
  Second run as above; assert `… status … claimed`. Expected red: the second run's writes are empty.
- Pins (pass before and after; quote under "observed passing before"):
  `An_active_claim_whose_status_and_executor_a_person_set_is_left_as_it_is` (In Review, Executor `alice`, no writes);
  `An_escalated_or_assigned_active_claim_is_left_to_the_lease` (theory: `needs:decision`, an assignee; no writes);
  `A_release_racing_an_active_repair_leaves_no_label_on_the_parked_branch` (active, label missing; the label `POST`
  hook pushes a release commit; after the run `Labels(130)` lacks `agent:claimed` and Status is `Todo`).
- Change: the `reconcile` loop of 3.5 for `A`, `P` and `N`, with the post-write lock check (three rounds); the lapse
  becomes the lease step inside it. The existing race tests (`A_branch_that_appears_while_the_label_is_removed…`,
  `A_claim_that_appears_while_the_fields_are_written…`) keep their assertions: an `A` round writes label, Status,
  Executor in that order.

### T7 `fix(ci): a branchless issue left in Claimed without its label is freed`

- Red test `A_branchless_issue_shown_as_Claimed_without_its_label_returns_to_Todo`: not labelled, no branch, Status
  Claimed, Executor `claude-cloud/lane-backend` with its claim comment. Expected red: writes are empty (pass 2 lists only
  labelled issues). After: Status `todo`, Executor cleared, no label write.
- If Q1 is answered yes, add `A_branchless_issue_left_Blocked_without_an_escalation_returns_to_Todo` (red the same way).
- Change: the candidate set of 3.7; the run's snapshot feeds class 3.

### T8 `docs(ci): the janitor derives the board from the branch`

- ADR 0060, the `base-fabric.md` amendment and the AGENTS.md bullet of section 4; the janitor's header comments rewritten
  to the derivation (no stale "first pass/second pass" prose). Docs only.

Verification (phase 5): run the janitor with `BOARD_NOW` against a scratch repository and project, or with the stub, and
record one race end to end (gap 1's two runs) under `## How it was verified`; it does not cover GitHub's real read-after-
write lag on Projects.

## 6. Open questions (need the owner)

- **Q1 — Is `Blocked` a value the scripts own?** Default proposed: yes, `Blocked` means escalated; the janitor turns a
  `Blocked` without `needs:*`/`agent:blocked` into Todo (parked or no branch) or Claimed (active), and scans `Blocked`
  board items as candidates. A person who wants agents to keep off an issue uses a `needs:*` label. If no, `Blocked`
  joins In Progress/In Review/Done as a person's value, and the narrow return-to-todo race of 3.10 can leave a
  branchless issue in `Blocked` for good.
- **Q2 — Accept the read-to-write window.** The issue asks that a person's Status and an Executor anyone set are "never"
  overwritten. Without compare-and-swap the design guarantees "never from a stale read": a person's write landing within
  the janitor's single read→write round-trip on the same field can still be lost, and no run restores it (R1). Accept,
  or require something else (e.g. the janitor never writes fields at all, only the label — which gives up the field
  repairs of gaps 1 and 4).

## Note after the draft (2026-12-06)

The janitor's last run on main (run 47647174332) had `BOARD_PROJECT_OWNER` and `BOARD_PROJECT_NUMBER` empty: no GitHub Project is configured, so today the janitor runs on labels and comments alone and writes no Status or Executor. Of the four gaps, only the label part (gap 2) has an effect until a board is configured. The owner decides the scope.

## Owner decision (2026-12-06): labels only

- **#632 fixes the label part of gap 2 alone**, as two changes to `janitor.sh`:
  - The first pass finishes a parked branch whether or not its pull request is open. An open pull request now keeps only an active claim from the lease.
  - The second pass puts `agent:claimed` back only on a branch that appears holding a claim (not parked). A branch whose head cannot be fetched still gets the label back, and the first pass decides on the next run.
- **The rest of this spec is #635:** the derivation of Status and Executor from the branch, the fresh reads, ADR 0060, and gaps 1, 3 and 4. It applies once a board is configured. The owner answered Q1 (yes, Blocked belongs to the scripts) and Q2 (yes, accept the read-to-write window) there.
