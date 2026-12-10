# 0064: An assignment and the end of its learner's membership wait for each other

**Status:** Accepted (#678; the owner answered Q1 on 2026-12-09: the follow-up holds too). Amends ADR 0026, whose accepted window this closes. Relies on ADR 0002 (a lost race answers 409 through the use case), 0003 (the capability is checked first), 0015 (the membership copies are insert-only), 0027 (the code is the contract), 0036 (transaction-scoped advisory holds, 5 s for the hold's statement alone), 0053 (a consumer that throws is retried, then dead-lettered) and 0060 (the assistant's assignment runs Compliance's handler through the edge).

## Context

- **The assignment checks, then saves.** `AssignCourseHandler` reads which learners are active members of the pharmacy (`IMemberStore.ActiveMembersAsync`) and who already has the course, then inserts the assignments and saves. Nothing holds the learners' membership state in between.
- **The end stores, then sweeps.** `MembershipEndedV1Consumer` stores the ending, reads the person's other memberships in the pharmacy and cancels their open and in-progress assignments there (#30). EF Core inserts the ending at the commit, after the sweep has read.
- **Under READ COMMITTED, two interleavings each leave an assignment `Open` for a person who left:**
  - the handler checks; the consumer stores the ending, sweeps (finding nothing) and commits; the handler saves;
  - the consumer sweeps; the handler checks (the ending is still uncommitted, so invisible), saves and commits; the consumer commits the ending.
- **The consumer relied on a redelivery that does not come.** Its comment said a redelivery sweeps again and cancels an assignment committed while the first delivery ran. A delivery that succeeded is never redelivered.
- **The membership copies are insert-only** (ADR 0015). An end is a row of its own in `compliance.membership_endings`, with no foreign key, and may arrive before its start. The consumer never touches the `members` row.
- **ADR 0026 accepted the same window** for a recurring assignment's follow-up, "as `AssignCourseHandler` already accepts", and named the remedy: a lock per learner and pharmacy across both.

## Decision

- **D1. Every use case that opens an assignment of a person in a pharmacy, and the end of their membership there, holds the person in the pharmacy before it reads their membership.** Whichever holds first commits first, and the other reads what it committed:
  - the end holds first: the assignment waits, reads the ending and refuses the learner (`compliance.learner-not-a-member`), and a follow-up is not created (logged as before);
  - the assignment holds first: it is created, and the end's sweep, which waited, cancels it (by the leaver, "Mitgliedschaft beendet", as #30 does).
  - In no order does an assignment stay open for a person who left.
- **D2. The hold is a transaction-scoped advisory lock** under `compliance.person-in-pharmacy:<person>:<pharmacy>` (both ids formatted `D`), hashed with `hashtextextended(key, 0)`. It needs no row and no migration. It is distinct from Compliance's erasure hold, `compliance.person:<id>` (`ErasedPersonStore`); no transaction takes both kinds, so there is no order between them.
- **D3. `IMemberStore.HoldMembershipsAsync(pharmacy, persons)` takes it,** answering `Result<Unit, LostRace>`. `MemberStore` begins the context's transaction when none is open (the unit of work commits it) and takes each distinct person's lock in ascending order of the person's id (`Guid.CompareTo`). The order lives in this one place, so two holders of overlapping persons cannot deadlock. The SQL is the building block's `HoldAdvisoryLockAsync` (`src/BuildingBlocks/Persistence/AdvisoryLocks.cs`), built with the path, name and signature software-fabric#928 will generate. The store sits beside the state it protects, as `IErasedPersonStore.HoldAsync` does, and Application stays free of Npgsql.
- **D4. Each lock waits at most 5 s,** the bound Organisation's holds use (ADR 0036), for the hold's statement alone: the transaction's own `lock_timeout` is put back. A wait past it (55P03), or a hold PostgreSQL ends as a deadlock (40P01), answers `SaveDeadlocked` and is logged as a warning naming the SqlState and the pharmacy on one line, as `ModuleUnitOfWork.TryCommitAsync` logs a save that lost a race; every other failure is thrown. The warning never names the person, and the exception is not attached to it, since the lock's key holds the person's id. The bound is a constant in `MemberStore`, not configuration.
- **D5. Who holds, and what a hold past its bound answers:**
  - **`AssignCourseHandler`** holds every distinct learner after the capability check (ADR 0003), the due-date checks and the course checks, and before it reads memberships and active assignments. A failed hold answers 409 `compliance.concurrent-save`, the existing code and message (ADR 0002, ADR 0027), and nothing is saved or announced. The assistant's `assign_course` runs the same handler (ADR 0060).
  - **`MembershipEndedV1Consumer`** holds the person first, before it reads whether the ending is stored. A failed hold throws, naming the pharmacy and the SqlState but not the person, so Wolverine retries the delivery (1…32 s) and then dead-letters it. The consumer stays idempotent: a redelivery holds, finds the ending and sweeps again.
  - **`AssignmentFollowUpRequestedV1Consumer`** holds the learner after `HasFollowUpAsync` and before it reads the membership, and asks `HasFollowUpAsync` again once it holds the learner: two deliveries of one request handled at once run one after the other, and the one that waited finds the other's follow-up and returns without logging, as a redelivery does (amended in ADR 0026, D3). A failed hold throws, and the request is retried.
- **D6. The holds end with the transaction.** A use case still commits only when it stored, created or cancelled something; otherwise its transaction rolls back when the request's or the delivery's scope disposes the context.
- **D7. Tests.** The module's tests prove each holder's order (the hold before the membership's read) and its failure path with the in-memory store. `tests/Integration.Tests/ComplianceMembershipRacesTests.cs` forces both interleavings, the 409 and its warning, the ascending order and the consumer's retry through gates (an uncommitted row, or the key itself) watched in `pg_locks` and the inbox, never by a sleep. The building block's own cases are in `tests/Integration.Tests/AdvisoryLockTests.cs`.

## Rejected

- **`SELECT … FOR UPDATE` on the member row.** It locks the wrong thing. The consumer inserts into `membership_endings` and never locks or updates `members`, so the handler's row lock does not make it wait. An end that overtakes its start has no member row to lock. A re-invited person has several memberships in one pharmacy, and the sweep decides over all of them. A row being inserted is a phantom a re-check cannot lock under READ COMMITTED.
- **A plain re-check before the save.** It narrows the window under READ COMMITTED but does not close it.
- **SERIALIZABLE for both sides.** Every Compliance save would become a 40001 retry site: a module-wide isolation change, out of proportion to the race.
- **A pharmacy-wide key.** Every assignment would wait for every end in the pharmacy, and the reverse, for unrelated persons.
- **Relying on redelivery.** That is the bug itself.

## Consequences

- **Overlapping assignments of one person in one pharmacy run one after the other.** The later one refuses the person with `compliance.assignment-already-active`, where it could lose at the unique index (409 `already-exists`) before. The index stays as the second line.
- **An assignment of 100 learners** (`AssignCourse.MaximumLearners`) takes 100 locks, four statements each, held until its commit: within PostgreSQL's shared lock table (`max_locks_per_transaction` × connections) at the smallest Azure SKU. Each key costs four sequential statements while the connection is held, so an assignment of n learners adds 4n round trips. Other persons and other pharmacies hold other keys and never wait.
- **An erasure is covered.** Organisation's `RequestErasure` ends the person's active memberships with `MembershipEndedV1`, whose consumer holds. `PersonErasureRequestedV1Consumer` keeps the person hold only and does not change.
- **A new use case that opens an assignment must hold first.** No architecture rule checks it; as in ADR 0003, each opener has a test of its own that it holds before it reads the membership.
- **ADR 0026's accepted window is closed;** it is amended there.
- **Nothing to deploy beyond the code:** no migration, parameter or configuration. During a rolling update a replica of the old revision takes no hold, so the race stays possible until every replica runs the new one. A rollback (ADR 0062) brings the race back and has no schema or data to reconcile.
- **The building block's copy goes at the upgrade** that brings software-fabric#928: the add/add is identical or resolved by taking upstream's file, and `AdvisoryLockTests` is deleted once the pack's own tests arrive.
