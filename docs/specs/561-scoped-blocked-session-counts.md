# #561: A gate counts only the sessions its test started

Spec, plan and tasks for issue #561 (architect, phases 1 to 3). Everything here is test code in
`tests/Integration.Tests`, except option A of the one open decision (section 6), which is escalated rather than taken.

ADRs this relies on:

- **0002** (lost updates): an aggregate root's row carries the `xmin` row version and every change of a child updates
  the root's row, so a request that has written a version or a pharmacy has stamped that row's `xmax` with its own
  transaction id before it commits. That is what ties a writing request to the test's row (sections 3.3, 4).
- **0004** (invitation mail): an invitation holds the recipient's row, then the sender's, with a 5 s `lock_timeout`; the
  gates on `invitation_recipients` and `invitation_senders` hold requests at those statements.
- **0036** (erasure): every invite and renewal holds the transaction-scoped advisory lock
  `hashtextextended('organisation.erasure-address:<recipient id>', 0)` of its address **before** the recipient and
  sender rows. So a request that waits at either table gate already holds its address's key, which names the test's
  own address (section 3.2). The order is an ADR guarantee, not an accident of today's code.
- fabric: `backend-test-framework-xunit` (collections, `DisableParallelization`), `backend-test-integration-aspire-fixture`
  (one shared application per run, so every class shares the databases), `backend-test-assertions-shouldly`.

## 1. What is true today (verified in the code at fcfce67)

Two helpers count the backends behind a test's gate (`VersionLock` / `PharmacyLock`, both expose the gate's
`ProcessId`):

- `EditorialDatabase.WaitUntilBlockedAsync(connectionString, gate, expected)` runs `BlockedBehindGate`: every backend
  with the gate's pid in `pg_blocking_pids`, then, recursively, every backend with a counted pid in its
  `pg_blocking_pids`. `pg_blocking_pids` names hard blockers (holders of a conflicting lock) **and soft blockers**
  (earlier waiters in the same lock's queue whose requested mode conflicts), for row, transaction, key and **relation**
  locks alike.
- `EditorialDatabase.WaitUntilBlockedAsync(connectionString, gate, version, expected)` (#492/#493) runs
  `BlockedBehindGateForVersion`: the root must also have `backend_xid` equal to the version row's `xmax`; the recursive
  step is the bare one above.
- `OrganisationDatabase.BlockedWithinAsync` (behind `WaitUntilBlockedAsync`, `TryWaitUntilBlockedAsync`,
  `WaitUntilAnyBlockedAsync`) runs the bare recursive query; `WaitersHoldingIncomingEnvelopesAsync` counts the direct
  `pg_blocking_pids` waiters of the gate that hold a lock on `wolverine.wolverine_incoming_envelopes`.

The two failures in the issue:

1. `EditorialQuestionRacesTests.An_addition_whose_load_sees_another_editors_question_land_between_its_queries…("chapters")`,
   `blocked should be 1L but was 2L`: gate `LOCK TABLE editorial.course_version_answer_options IN ACCESS EXCLUSIVE MODE`,
   bare overload. Any version load of any class (an Assessment, Learning, Catalog or Compliance test publishing a course
   of its own, or Editorial's consumers releasing content) waits on that lock exactly like the test's own request.
2. `OrganisationMailRecipientAndSenderLimitsTests.A_senders_first_two_invitations_at_once_are_both_created_and_both_counted_on_one_new_row`,
   `blocked should be 2 but was 3`: gate `LOCK TABLE organisation.invitation_senders IN ACCESS EXCLUSIVE MODE`. The issue
   reads it as "a third session sat on the pharmacy lock"; that is only the helper's shared failure text ("…the lock on
   the pharmacy"). The third session was an invitation of a class outside `InvitationSenders` (as another user, so on
   another sender's row) waiting on the same table lock.

## 2. Decision in one paragraph

A backend counts only when the database ties it to something the test owns. Behind a gate that holds the test's own
rows or keys, that is a backend waiting for one of **those** locks (a `transactionid`, `tuple` or `advisory` lock the
gate holds), never one waiting in a **relation's** queue. Behind a gate that locks a whole table, the waiting backend
must hold something of the test's before it waits: the version row's `xmax` (Editorial) or its address's advisory key
(Organisation, ADR 0036). In both cases the recursive step ("behind a backend already counted") follows only waits for a
row, transaction or key lock held by a counted backend, so a foreign session queued behind the test's request on a
relation lock is no longer pulled in. The exact counts stay. The three Editorial cases whose waiting request has only
**read** when it reaches the gate cannot be tied to the test by anything in the database; they need a decision
(section 6, Q1).

## 3. The scoped count

### 3.1 The shared query

A new static class `GateWaiters` (`tests/Integration.Tests/GateWaiters.cs`) holds the SQL both database helpers use,
built from one root predicate per scope. One `pg_locks` snapshot per evaluation (`MATERIALIZED`), so the join and the
recursion see one consistent lock table:

```sql
WITH RECURSIVE
locks AS MATERIALIZED (SELECT * FROM pg_locks),
-- A wait for a lock on a row, a transaction or an advisory key, and the backend holding that very lock. A wait in a
-- relation's queue is never a link: whoever queues on a table the test's request also uses is not the test's.
waits AS (
    SELECT waiting.pid AS waiter, holding.pid AS holder
    FROM locks waiting
    JOIN locks holding
      ON holding.granted AND holding.pid <> waiting.pid
     AND holding.locktype = waiting.locktype
     AND holding.database IS NOT DISTINCT FROM waiting.database
     AND holding.relation IS NOT DISTINCT FROM waiting.relation
     AND holding.page IS NOT DISTINCT FROM waiting.page
     AND holding.tuple IS NOT DISTINCT FROM waiting.tuple
     AND holding.transactionid IS NOT DISTINCT FROM waiting.transactionid
     AND holding.classid IS NOT DISTINCT FROM waiting.classid
     AND holding.objid IS NOT DISTINCT FROM waiting.objid
     AND holding.objsubid IS NOT DISTINCT FROM waiting.objsubid
    WHERE NOT waiting.granted AND waiting.locktype IN ('transactionid', 'tuple', 'advisory')
),
behind(pid) AS (
    {root}
    UNION
    SELECT waits.waiter FROM waits JOIN behind ON waits.holder = behind.pid
)
SELECT count(*) FROM behind
```

Why this follows every real chain the tests rely on: the first request to want a row the gate holds takes the row's
heavyweight `tuple` lock and waits for the gate's `transactionid`; each later one waits for that `tuple` lock, held by
the first; a request that wants a row an earlier waiter wrote (the version row, a chapter) waits for that waiter's
`transactionid`; a unique-key conflict with an uncommitted insert waits for the inserter's `transactionid`; an advisory
hold waits for the key's holder. Every `transactionid` lock is held by the backend of that transaction (a
subtransaction's too), so `holder` is always a pid.

### 3.2 Roots

| Scope | Root (`{root}`) | Used for |
| --- | --- | --- |
| **Rows and keys** (default) | `SELECT waits.waiter FROM waits WHERE waits.holder = @gate` | every gate that holds rows or advisory keys of the test |
| **Version at a table gate** (Editorial) | backends with `@gate = ANY(pg_blocking_pids(pid))` that hold a granted `transactionid` lock equal to `(SELECT xmax FROM editorial.course_versions WHERE id = @version)` | `LockAnswerOptionsAsync` (SHARE) |
| **Addresses at a table gate** (Organisation) | backends with `@gate = ANY(pg_blocking_pids(pid))` that hold a granted `advisory` lock (`objsubid = 1`) whose key `((classid::bigint << 32) \| objid::bigint)` is in `SELECT hashtextextended(name, 0) FROM unnest(@keys) AS name`, `@keys` the test's addresses as `organisation.erasure-address:<recipient id>` | `LockInvitationSendersAsync` (ACCESS EXCLUSIVE), `LockInvitationRecipientsAsync` (SHARE) |

Notes:

- The version root compares `xmax` with the backend's held `transactionid` locks rather than with `backend_xid`
  (#492's form): it covers `backend_xid` (the top-level transaction's lock is held too) and a version updated inside a
  savepoint. Otherwise it is #492's rule unchanged: an uncommitted update leaves the committed row visible with the
  updater's xid in `xmax`.
- The address keys are built in the test as `OrganisationDatabase.HoldErasureAddressAsync` builds them today (one
  private helper `ErasureAddressKey(address)` in `OrganisationDatabase`, used by both, matching
  `ErasureLocks.AddressKey`). Addresses come from `Invitee()` / `Address()`, unique per test, so no other class's
  request can hold one. The bigint decoding is the one `EditorialDatabase.WaitUntilRepublishLockIsFreeAsync` uses.
- What a counted backend holds while it waits is the test's own by construction, with one shared exception: an
  invitation that waits holds its sender's row, and the sender is a realm user. `InvitationSenders` already keeps every
  class that invites as `owner` one after the other (its XML doc); a class outside it that invites as `owner` would
  queue behind the test's request on that row and be counted. The collection's doc gains one sentence saying the gate
  counts rely on it.

### 3.3 Call sites

"Before the gate" is what the waiting request has done when it reaches the gate. All sites keep their exact count.

| # | Site | Gate | Before the gate | Scope after #561 | Task |
| --- | --- | --- | --- | --- | --- |
| E1 | `EditorialCourseVersionsTests` 272, 307, 346, 391 (2) | `LockVersionAsync`: FOR UPDATE on the version's, chapters', questions', options' rows | loaded; waits to write a held row | rows and keys | T3 |
| E2 | `EditorialCourseVersionsTests` 454-459 (1, 2) | `LockChaptersAsync`: FOR UPDATE on one chapter | reorder waits for c2; removal waits for c3, which the reorder wrote | rows and keys | T3 |
| E3 | `EditorialNextVersionTests` 159 (1) | `HoldVersionNumberAsync`: uncommitted INSERT of (course, 2) | waits on the unique key, i.e. the gate's xid | rows and keys | T3 |
| E4 | `EditorialQuestionsTests` 453 (2) | `LockVersionRowAsync`: FOR NO KEY UPDATE on the version row | inserted questions; waits to update the version row | rows and keys | T3 |
| E5 | `EditorialQuestionRacesTests.RaceAsync` 374, 380, 384 (1, 1, 2) | `LockVersionAsync` | loaded; waits to write a held row | rows and keys | T3 |
| E6 | `EditorialQuestionRacesTests` 167/169, 216/218 (1, 2) | `LockAnswerOptionsAsync`: SHARE on options | addition: inserted the question, **updated the version row**, waits to insert options; removal: deleted the chapter, waits for the addition's version row | version at a table gate (root unchanged, recursion now rows and keys) | T4 |
| E7 | `EditorialQuestionRacesTests` 263 (1) | ACCESS EXCLUSIVE on options | `GET` version: **read only** (REPEATABLE READ load, version, chapters, questions read) | none possible in the database: **Q1** | T5 |
| E8 | `EditorialQuestionRacesTests` 320 (1), cases `chapters` and `questions` | ACCESS EXCLUSIVE on options | `POST` chapter / question: **read only** (the same load, before any write) | none possible in the database: **Q1** | T5 |
| O1 | `OrganisationAcceptInvitationTests` 322 (2), 525/527 (1, 2); `OrganisationInvitationLimitsTests` 111 (2); `OrganisationInvitationMailRaceTests` 60/62 (1, 2); `OrganisationInvitationsTests` 337, 419 (2), 382 (1); `OrganisationMembersTests` 367, 403 (2) | `LockPharmacyAsync`: FOR UPDATE on the pharmacy's and its memberships' rows | loaded the pharmacy; waits to write a held row | rows and keys | T1 |
| O2 | `OrganisationInvitationsTests` 383, `WaitersHoldingIncomingEnvelopesAsync` (exactly 1) | `LockPharmacyAsync` | stored its outbox envelope, then waits for a held row | rows and keys, direct waiters only (`waits.holder = @gate`) that hold a lock on `wolverine.wolverine_incoming_envelopes` | T1 |
| O3 | `OrganisationErasureHoldTests` 44, 72, 107 (1); `OrganisationErasurePendingTests` 87 (1) | `HoldErasureAddressAsync` / `HoldErasurePersonAsync`: advisory key | waits for the key | rows and keys | T1 |
| O4 | `OrganisationMailRecipientAndSenderLimitsTests` 321 (2) | `LockInvitationSendersAsync`: ACCESS EXCLUSIVE on senders | holds its address's key (ADR 0036), inserted and locked its recipient row; waits at the sender insert | addresses at a table gate, the two invitees | T2 |
| O5 | `OrganisationMailRecipientAndSenderLimitsTests` 374/375 (at least 1, then 2) | `LockInvitationRecipientsAsync`: SHARE on recipients | first: holds the address's key, waits at the recipient insert; second: waits for the first's key | addresses at a table gate, the one address (the second is reached by the recursion through the key) | T2 |

Not counts of "N sessions behind a gate", so out of scope:

- `EditorialChapterFilesTests.WaitUntilBlockedOrDoneAsync`: "more than zero", and its result only words the failure
  message (`waited` / `never waited`); the assertions are on the response.
- `ModuleDatabaseRoleTests.WaitsOnTheDeadLettersAsync` (> 0) and `SweptEventIndexTests.GateSessionsAsync` (>= 2): each
  runs in a database the test creates for itself (`CREATE DATABASE`), where no other class has a session.

## 4. Red reproductions (where they live, what they place on the lock)

Red tests drive the helpers with sessions the test opens itself, so the foreign session is on the lock before the count
is asked, every time. A new helper type `WaitingSession` (`tests/Integration.Tests/WaitingSession.cs`): a non-pooled
connection with an open transaction that runs given statements, then starts one more that is expected to wait, exposes
its `ProcessId`, `WaitUntilWaitingAsync` (polls `pg_locks` for an ungranted lock of its own pid, 30 s bound, fails the
test otherwise), and `FinishAsync` (awaits the waiting statement and rolls back; nothing is ever committed). A red test
waits until **every** session it opened (own and foreign) is waiting before it calls the helper under test, so the count
cannot be read before the foreign session arrives. It ends the gate first, then finishes the sessions.

The foreign sessions are of two kinds:

- **On the gate's table** (the failures seen): what another class's request does there, for another version or another
  address.
- **Queued behind the test's request on a relation** (the recursion risk named in the review of #492): the test's own
  waiting session first takes `ROW EXCLUSIVE` on the module's `"__EFMigrationsHistory"` table (the `samples` tables of the first draft were dropped by the sample removal), which only the migration runner writes, before the hosts start; the
  foreign session asks `SHARE` on it and so waits for the test's request alone. Against a row gate, the gate itself
  takes `ROW EXCLUSIVE` on that table too, and a foreign `SHARE` waits for the gate directly. With the application's own
  statements nothing lands behind a test's request this way today; these cases make the count hold by construction. A
  queued `SHARE` on it holds back nothing, since nothing writes it once the hosts run.

| Red test | Class (collection) | Own sessions | Foreign session(s) | Call | Red today |
| --- | --- | --- | --- | --- | --- |
| R1 `A_pharmacy_gate_counts_its_own_waiter_not_a_session_queued_on_a_table_it_holds` | `OrganisationGateWaitersTests` (`InvitationSenders`) | gate: FOR UPDATE on a registered pharmacy + `ROW EXCLUSIVE` on `organisation."__EFMigrationsHistory"`; own: `SELECT … FOR NO KEY UPDATE` of the pharmacy | `LOCK TABLE organisation."__EFMigrationsHistory" IN SHARE MODE` | `WaitUntilBlockedAsync(gate, 1)` | `blocked should be 1 but was 2` |
| R2 `…not_a_session_queued_behind_its_waiter` | same | gate: `LockPharmacyAsync`; own: `ROW EXCLUSIVE` on `organisation."__EFMigrationsHistory"`, then FOR NO KEY UPDATE of the pharmacy | `SHARE` on `organisation."__EFMigrationsHistory"` | `WaitUntilBlockedAsync(gate, 1)` | `blocked should be 1 but was 2` |
| R3 `The_waiters_holding_incoming_envelopes_are_the_gates_own` | same | gate as R1; own: `ACCESS SHARE` on `wolverine.wolverine_incoming_envelopes`, then FOR NO KEY UPDATE of the pharmacy | `ACCESS SHARE` on the envelopes, then `SHARE` on `organisation."__EFMigrationsHistory"` | `WaitersHoldingIncomingEnvelopesAsync(gate)` `.ShouldBe(1)` | should be 1, was 2 |
| R4 `The_senders_gate_counts_the_invitations_of_its_addresses_not_another_senders` | same | gate: `LockInvitationSendersAsync`; own ×2: advisory key of address A / B, then `INSERT INTO organisation.invitation_senders … ON CONFLICT DO NOTHING` for a fresh person | advisory key of address C, then the same insert | `WaitUntilBlockedAsync(gate, [A, B], 2)` | `blocked should be 2 but was 3` (the failure seen) |
| R5 `The_recipients_gate_counts_the_two_invitations_of_its_address_not_another_address` | same | gate: `LockInvitationRecipientsAsync`; own first: key A, then `INSERT INTO organisation.invitation_recipients (id, last_mailed_at) VALUES (<recipient id of A>, '-infinity')`; own second: key A (waits for the first) | key C, then the recipient insert of C | `TryWaitUntilBlockedAsync(gate, [A], 2, 30 s)` | `blocked should be 2 but was 3` |
| R6 `The_recipients_gate_sees_no_waiter_of_its_address_while_only_another_address_waits` | same | gate as R5; no own session | key C + recipient insert of C | `TryWaitUntilBlockedAsync(gate, [A], 1, 2 s)` `.ShouldBeFalse()` | `should be False but was True` |
| R7 `A_row_gate_counts_its_own_waiter_not_a_session_queued_on_a_table_it_holds` | `EditorialGateWaitersTests` (`EditorialDrafts`) | gate: FOR NO KEY UPDATE of a created version's row + `ROW EXCLUSIVE` on `editorial."__EFMigrationsHistory"`; own: FOR NO KEY UPDATE of the version | `SHARE` on `editorial."__EFMigrationsHistory"` | `WaitUntilBlockedAsync(cs, gate, 1)` | `blocked should be 1L but was 2L` |
| R8 `…not_a_session_queued_behind_its_waiter` | same | gate: `LockVersionRowAsync`; own: `ROW EXCLUSIVE` on `editorial."__EFMigrationsHistory"`, then FOR NO KEY UPDATE of the version | `SHARE` on `editorial."__EFMigrationsHistory"` | `WaitUntilBlockedAsync(cs, gate, 1)` | `blocked should be 1L but was 2L` |
| R9 `The_options_gate_counts_its_versions_addition_and_removal_not_a_session_queued_behind_them` | same | gate: `LockAnswerOptionsAsync`; own addition: `UPDATE editorial.course_versions SET title = title WHERE id = @v`, `ROW EXCLUSIVE` on `editorial."__EFMigrationsHistory"`, then `ROW EXCLUSIVE` on the options (waits); own removal: the same `UPDATE` of @v (waits for the addition) | (a) `SHARE` on `editorial."__EFMigrationsHistory"` (behind the addition); (b) #492's case: `UPDATE` of another version, then `ROW EXCLUSIVE` on the options | `WaitUntilBlockedAsync(cs, gate, v, 2)` | `blocked should be 2L but was 3L` ((a) only; (b) is already excluded and stays a regression check) |

Versions and pharmacies are created through the API as the classes beside them do (`CreateAsync`, `RegisterAsync`).
A version or a pharmacy the red tests create is never committed into by their raw sessions.

## 5. API changes (tests only)

- `GateWaiters` (new): `public static string BehindRowsAndKeys`, `BehindVersion`, `BehindAddresses` (the full
  query per root) and the `waits` text for `WaitersHoldingIncomingEnvelopesAsync`. Raw strings, `const` where the
  compiler allows interpolating constants, `static readonly` otherwise.
- `EditorialDatabase.WaitUntilBlockedAsync(cs, gate, expected)`: query `BehindRowsAndKeys`. Doc says it counts the
  backends that wait for the gate's rows or keys and those behind them, never a backend queued on a table.
- `EditorialDatabase.WaitUntilBlockedAsync(cs, gate, version, expected)`: query `BehindVersion`.
- `EditorialDatabase.WaitUntilBlockedOnTableAsync(cs, gate, expected)` (T3, temporary until Q1 is answered): today's
  bare query under an honest name for E7 and E8, its doc stating that it counts every backend on the table, whoever
  sent it, and naming #561's Q1.
- `OrganisationDatabase.WaitUntilBlockedAsync` / `TryWaitUntilBlockedAsync` / `WaitUntilAnyBlockedAsync`: unchanged
  signatures, query `BehindRowsAndKeys`. New overloads taking `IReadOnlyCollection<string> addresses` after the gate
  (`WaitUntilBlockedAsync(gate, addresses, expected[, within])`, `TryWaitUntilBlockedAsync(gate, addresses, expected,
  within)`, `WaitUntilAnyBlockedAsync(gate, addresses)`), query `BehindAddresses`. The failure text stops saying
  "pharmacy": "the concurrent requests never waited for the gate".
- `EditorialDrafts` and `InvitationSenders` keep their members; their docs drop the claim that a gate's count includes
  other classes' requests and say what the collection still guards (shared rows, the deadlock count, `owner`'s sender
  row).

## 6. Decided: Q1, the read-only waits behind ACCESS EXCLUSIVE (E7, E8)

A plain `SELECT` waits for nothing but a relation lock, and Editorial's version load (`CourseVersionStore`,
`FindInOneSnapshotAsync`, one REPEATABLE READ transaction for the split queries) writes nothing and locks no row, so it
has no xid, no tuple or key lock and no `xmax` on the test's rows when it reaches `course_version_answer_options`. Bind
parameters are not visible in `pg_stat_activity`, and every load of every version runs the same SQL text on the same
pooled connections. No predicate over `pg_locks` or `pg_stat_activity` tells the test's load from another version's, and
a row-level gate cannot hold a read. These sites are not the architect's to decide, so the question goes to a developer
(`needs:decision`):

> E7/E8 (`EditorialQuestionRacesTests`: the one-snapshot read and both cases of the addition whose load sees another
> editor's question land) gate a request that has only read when it waits, behind
> `LOCK TABLE editorial.course_version_answer_options IN ACCESS EXCLUSIVE MODE`; the database shows nothing that ties
> that load to the test's version. Which do we do?
> **(A)** `CourseVersionStore.FindInOneSnapshotAsync` names its snapshot transaction after the version, right after
> `BEGIN`: `SELECT set_config('application_name', 'editorial course-version <id>', true)` (61 characters, within
> PostgreSQL's 63; reverted at commit, so the pooled connection keeps nothing). That is one more statement per version
> load in production, and `pg_stat_activity` then shows which version a load that waits on a lock is for. The tests
> count only waiters whose `application_name` names their version: deterministic, and red first with a test-held
> foreign read on the same lock.
> **(B)** Move the three cases into a class of their own in a new collection with `DisableParallelization = true`: no
> production change; they run alone after their shard's parallel collections (a few seconds of serial time). A load by
> Editorial's own consumers (a content or test-definition release that Catalog, Learning or Assessment asked for,
> for another version) can still be counted, so the flake becomes rarer, not impossible; and a red reproduction with a
> foreign session cannot turn green, so the issue's "red first" is not met for these three.
> **(C)** Leave the three on the bare count, outside #561, and accept the flake (re-run the job).

The architect recommended (A). **The developer chose (B)** (2026-12-02, asked in the lane session): no production change
for a test's sake. E7 and E8 move, unchanged, into a class of their own in a collection with
`DisableParallelization = true`. The issue's "red first" is knowingly not met for these three sites, and a load by
Editorial's own consumers for another version can still be counted there; the class's doc says both.

## 7. Plan

1. T1: Organisation's default count scoped to the gate's rows and keys (O1, O2, O3). Introduces `GateWaiters` and
   `WaitingSession`.
2. T2: Organisation's table gates scoped to the test's addresses (O4, O5): fixes the second failure seen.
3. T3: Editorial's default count scoped to the gate's rows and keys (E1 to E5); E7 and E8 move to
   `WaitUntilBlockedOnTableAsync`, unchanged in behaviour.
4. T4: Editorial's version overload: recursion through rows and keys only, root via held `transactionid` (E6).
5. T5: E7 and E8 into a non-parallel collection (Q1 answered: B).
6. T6: verification: all three integration shards green twice in a row on the pull request.

Red first everywhere: a new overload is added first with the old query behind it (it ignores its scope), so the red
test compiles and fails for the expected reason (the foreign session counted), and only then does the query change.
Each task's PR quotes that failure under `## Tests observed failing`, and the existing tests at its sites under
`## Tests observed passing before the change`, which must pass unmodified except for the call that gains its scope.

## 8. Tasks

Each task: one PR on `agent/561` (or a stacked branch), `test(integration): …` commits, Release build, format, and the
affected integration classes run locally (`dotnet test --project tests/Integration.Tests/Integration.Tests.csproj`,
filtered to those classes) once Docker is free. Failure texts below are Shouldly's as the helpers word them today (the
`L` suffix where the count is a `long` compared with a `long`).

### T1 Organisation: count the waiters of the gate's rows and keys

- Files: `tests/Integration.Tests/GateWaiters.cs` (new), `WaitingSession.cs` (new), `OrganisationGateWaitersTests.cs`
  (new, `[Collection(InvitationSenders.Name)]`), `OrganisationDatabase.cs` (`BlockedWithinAsync`,
  `WaitersHoldingIncomingEnvelopesAsync`, failure text), `InvitationSenders.cs` (doc).
- Tests first: R1, R2, R3 against the existing signatures.
- Expected red: R1, R2 `blocked should be 1 but was 2` (from `TryWaitUntilBlockedAsync`); R3 `… should be 1L but was 2L`.
- Green: the same three, and O1, O2, O3's classes unchanged.

### T2 Organisation: count the invitations of the test's addresses at a table gate

- Depends on T1 (`GateWaiters`, `WaitingSession`).
- Files: `OrganisationDatabase.cs` (address overloads, `ErasureAddressKey`), `OrganisationGateWaitersTests.cs`,
  `OrganisationMailRecipientAndSenderLimitsTests.cs` (O4 passes its two invitees, kept in locals; O5 passes `address`
  to both `WaitUntilAnyBlockedAsync` and `TryWaitUntilBlockedAsync`).
- Tests first: R4, R5, R6, with the new overloads first delegating to the bare query.
- Expected red: R4 `blocked should be 2 but was 3`; R5 `blocked should be 2 but was 3`; R6 `should be False but was True`.

### T3 Editorial: count the waiters of the gate's rows and keys

- Depends on T1 (`GateWaiters`, `WaitingSession`).
- Files: `EditorialDatabase.cs` (`BlockedBehindGate` replaced by `GateWaiters.BehindRowsAndKeys`, new
  `WaitUntilBlockedOnTableAsync`), `EditorialQuestionRacesTests.cs` (263 and 320 call `WaitUntilBlockedOnTableAsync`),
  `EditorialGateWaitersTests.cs` (new, `[Collection(EditorialDrafts.Name)]`), `EditorialDrafts.cs` (doc).
- Tests first: R7, R8.
- Expected red: `blocked should be 1L but was 2L` for both.
- Green: R7, R8 and E1 to E5's classes (`EditorialCourseVersionsTests`, `EditorialNextVersionTests`,
  `EditorialQuestionsTests`, `EditorialQuestionRacesTests`) unchanged but for the two calls renamed.

### T4 Editorial: the version overload follows rows and keys only

- Depends on T3.
- Files: `EditorialDatabase.cs` (`BlockedBehindGateForVersion` replaced by `GateWaiters.BehindVersion`),
  `EditorialGateWaitersTests.cs`.
- Test first: R9.
- Expected red: `blocked should be 2L but was 3L`.
- Green: R9 and E6 (both deadlock tests of `EditorialQuestionRacesTests`).

### T5 Editorial: the read-only waits (Q1 answered: B)

- Q1 is answered with (B); only the (B) bullet below applies.
- If (A): `src/Modules/Editorial/Editorial.Infrastructure/CourseVersionStore.cs` names the snapshot transaction;
  `EditorialDatabase` gains a root "behind the gate, `application_name` names the version" with recursion as in 3.1;
  E7 and E8 pass their version id; `WaitUntilBlockedOnTableAsync` is deleted. Test first, R10
  `A_table_gate_counts_its_versions_read_not_another_sessions_read_of_the_table` in `EditorialGateWaitersTests`: gate
  ACCESS EXCLUSIVE on options; own: `GET /editorial/course-versions/{v}` through the API; foreign: a `WaitingSession`
  running `SELECT count(*) FROM editorial.course_version_answer_options`; `WaitUntilBlockedAsync(cs, gate, v, 1)` with
  the new overload delegating to the bare query first. Expected red: `blocked should be 1L but was 2L`.
- If (B): a new class `EditorialSnapshotRacesTests` in a new collection `EditorialTableGates`
  (`DisableParallelization = true`) takes E7 and E8 out of `EditorialQuestionRacesTests` unchanged; no red test (the
  answer accepts that).
- If (C): `WaitUntilBlockedOnTableAsync` stays; nothing else.

### T6 Verify

- On the pull request: integration shards 1/3, 2/3 and 3/3 green, then re-run all three and green again; quote both
  run ids under `## How it was verified`, with what they do not cover (a foreign session on the lock is only proven
  excluded by R1 to R9, not by chance in CI).
