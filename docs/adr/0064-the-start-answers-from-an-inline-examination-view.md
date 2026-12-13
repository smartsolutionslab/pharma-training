# 0064: The start answers from an inline examination view

**Status:** Accepted (#697).

## Context

- Starting an examination (`POST /assessment/examinations/{id}/attempts`) dispatched three requests, `StartAttempt`,
  `GetExaminationSession` and `GetCurrentAttempt`, and each loaded the examination by replaying its whole stream. A
  submit of the learner's that landed between the command and the last read closed the attempt the start had just
  created, so the start answered `409 assessment.no-open-attempt` although it had succeeded.
- Learning already keeps an inline projection of its sessions (`LearningSessionViewProjection`): Marten runs it in the
  transaction that appends the events, so a read after the append always sees them. `ModuleEventStore` picks up every
  projection in a module's Infrastructure project and runs it inline; nothing registers one by hand.
- Examinations stored before this change have no view. Marten builds an inline view only from the events it appends from
  now on; it does not replay older streams into it. An examination opened earlier gets no view until its next event, and
  then a blank one (Marten's parameterless constructor) holding only what came after.

## Decision

- **Each examination has a view, `ExaminationView`,** kept inline by `ExaminationViewProjection`
  (`Assessment.Infrastructure/EventStore`) in the table `assessment.mt_doc_examinationview`: whether it saw the
  examination open, its session, learner and course version, and each attempt with its questions in their stored order,
  the learner's last answer to each and whether it was submitted. `IExaminationViewProjection` names one step per event
  of the examination, so a new event does not compile until the view follows it. `ExaminationUnlocked`,
  `ExaminationPassed` and `ExaminationExhausted` change nothing in it: the start's answer needs only the attempts, and
  their submits already closed them.
- **The start answers from its command and the view.** It sends `StartAttempt`, then asks `GetStartedAttempt` for the
  attempt the command created, by its id, open or already submitted, and answers `201` with it and the location of the
  examination read by its session, as before. The stream is replayed once, for the command. The attempt is mapped as a
  replayed one is, through the same question mapping, so its options keep the order derived from its id (ADR 0022).
- **An examination older than its view is answered from one replay.** A view that saw the examination open holds the
  attempt the start just created, even if it missed earlier ones while a revision without the projection served (ADR
  0062): the start's own append runs the projection over that view. So an attempt an opened view lacks does not exist. A view that is missing or never saw the opening sends `GetStartedAttempt` to
  the stream, which answers the same attempt. The projection's steps for an answer or a submit of an attempt the view
  never saw start do nothing rather than fail, since a step that throws would fail the append that carries the event.
- **No rebuild of the views in the MigrationRunner.** The runner brings the schema forward while the previous revision
  still serves (ADR 0005, expand and contract), and that revision appends without the projection: a rebuild would race
  it, and its events would still reach no view until the new revision serves. After a rollback (ADR 0062) the earlier
  release appends without the projection again and the views fall behind. The read-time fallback covers both, and an
  examination stops needing it once it is over. A rebuild remains possible later as its own step.
- **The by-session read stays a replay.** `GET /assessment/examinations/by-session/{sessionId}`, with the examination id
  derived from the session (ADR 0012), answers status, counts and the last result, which the view does not hold, and
  answers them from the stream. So do the answer, the submit and the result.
- **A read switched to the view later checks it is current.** The start can trust the view because its own append
  committed it a moment earlier. Any other read moved to the view must compare the view's stream version with the
  stream's, and replay when the view is behind, since a view can lag after a rollback (ADR 0062) or miss what a revision
  without the projection appended.

## Consequences

- A submit that lands between a start and its answer no longer turns the start into a `409`; the start answers the
  attempt it created, already submitted.
- A start replays the stream once instead of three times; `GetExaminationSession` and `GetCurrentAttempt` no longer
  serve it but stay until their removal is decided.
- The views take a row per examination in Assessment's schema, written in each append's transaction.
- Examinations stored before the projection keep costing one extra replay per start until they are over.

## Alternatives considered

- **Reading the attempt from the command's own aggregate** (returning the DTO from `StartAttempt`): a command returns at
  most an identifier (AGENTS.md, CQRS: logical), and the copy of the test definition is a read of its own.
- **Retrying the reads on `no-open-attempt`:** the attempt is closed for good once submitted; no retry finds it open.
- **Rebuilding every view in the MigrationRunner:** see above; it races the revision still serving and does not survive
  a rollback.
