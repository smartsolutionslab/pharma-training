# 0002: Lost updates answer 409 through the use case

**Status:** Accepted; amended for #676 (fabric 0.12.0), at the end.

## Context

- An aggregate's rules can span several of its rows: a course version's chapters and their order (#14), a pharmacy's memberships and its last manager (#11). A use case loads the aggregate, checks the rule on what it loaded and saves. Two requests that load the same aggregate both pass the check on their own snapshot and both save: chapters are added twice at one position, a chapter is removed twice (the second answers `500`), two managers end each other's membership and leave none. A change that writes only child rows never touches the root's row, so nothing in the database notices.
- The fabric ADR `docs/adr/fabric/backend-data-access-ef-core.md` keeps every database failure but a unique violation at `500`, a lost update (`DbUpdateConcurrencyException`) included. AGENTS.md asks for a `Result` failure for anything a caller should expect, and an exception only for bugs and broken infrastructure. Once an aggregate has a row version, losing a race on it is expected.
- The Application project cannot see EF Core. The unit of work is where the save and the use case meet.

## Decision

- **The aggregate root is the consistency boundary, and it carries a row version.** `HasRowVersion()` (`src/BuildingBlocks/Persistence/Wiring/RowVersion.cs`) gives an entity a shadow `uint` property `RowVersion`, mapped with `IsRowVersion()`, which Npgsql maps to PostgreSQL's `xmin` system column (`xid`). Every UPDATE of the row moves it on; EF Core adds `WHERE xmin = @loaded` to every update and delete of the row. The property is a shadow one, so the Domain stays free of primitives and setters. Its migration adds no column (Npgsql's SQL generator skips system columns); the snapshot holds the property, so the MigrationRunner sees no pending model change.
- **A change to a child updates its root.** `RowVersionBump` (`src/BuildingBlocks/Persistence/RowVersionBump.cs`), a save interceptor every `ModuleDbContext` gets, detects changes, then follows the foreign keys of every added, modified or deleted entry to the tracked principals, through principals without a row version, and marks each unchanged principal with a row version Modified. Of two saves that loaded the same root, the second updates no row and fails, even when both changed only children. It does nothing in a model without a row version. A context's own `SaveChangesAsync` override (Editorial writes its chapter positions there) runs before it, so what the override changes is bumped too.
- **The use case returns the lost race as a failure.** `ModuleUnitOfWork<TContext>.TryCommitAsync` commits like `CommitAsync` and returns `Result<Unit, LostRace>`. `LostRace` (`src/BuildingBlocks/Messaging`) is a closed union of how the save lost: `VersionMovedOn` on `DbUpdateConcurrencyException`, and `SaveDeadlocked` when PostgreSQL ended the save as a deadlock (40P01) or a serialization failure (40001), classified only before the commit completes. Nothing is saved or sent then: the save's transaction, with the outbox's envelopes, rolls back, and the outbox flushes only after a successful save. A module opts in by declaring `TryCommitAsync` on its own `I<Module>UnitOfWork`; the declaration has a default implementation that commits and returns success, so a test double of the interface keeps compiling. A handler that loads an aggregate with a row version calls it and maps the loss through its module's `Failures` class, with a switch without a discard arm: a version that moved on to the module's changed code, `editorial.course-version-changed`, `organisation.pharmacy-changed` or `compliance.assignments-changed`, meaning load again; a deadlock to `<module>.concurrent-save`, meaning try again, since what the caller loaded may still be current. Both answer `409`.
- **No exception handler maps the race.** The fabric ADR's "a lost update stays `500`" holds for every save that does not opt in: `CommitAsync` is unchanged, and a race nobody expected is still a fault.

## Consequences

- Every content change of a course version, chapter-only ones included, updates its `course_versions` row. A change loaded before a publish therefore cannot commit after it (#18).
- Concurrent edits of one aggregate serialise: of two, one wins and the other answers `409` and must load again, even when the two changes would not have conflicted (two additions of different chapters). That is the price of one row version per aggregate.
- A handler that loads such an aggregate and calls `CommitAsync` instead of `TryCommitAsync` answers a lost race with `500`. Every new use case of Editorial's course versions, and #9 and #10's membership changes in Organisation, uses `TryCommitAsync`.
- A root's bump is a full UPDATE of its columns with their loaded values, not a single-column write. The rows are small; a root with large columns would want a narrower bump.
- `xmin` is PostgreSQL's. Another database is a decision that replaces the mapping in `RowVersion`.

## Amendment (#676): the use-case answers sit beside the generated unit of work

fabric 0.12.0 generates `ModuleUnitOfWork<TContext>` without `TryCommitAsync`, and answers a deadlock, a serialization failure or a lock timeout that reaches the host with `409 concurrency-conflict` (`ConcurrencyConflictResponses`).

- `TryCommitAsync` and `CommitOneOfSeveralAsync` moved, unchanged, to `RaceAnsweringUnitOfWork<TContext>` (`src/BuildingBlocks/Messaging`), which derives from the generated class; every module's unit of work derives from it. The generated file stays as released.
- "No exception handler maps the race" now holds for a moved row version alone: a `CommitAsync` that loses one still answers `500`. A `CommitAsync` that PostgreSQL ended as a deadlock answers the host's `concurrency-conflict`. A use case that opted in keeps answering its module's own code.
