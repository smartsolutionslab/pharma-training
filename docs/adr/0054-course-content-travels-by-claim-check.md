# 0054: A course version's content travels by claim check, and a consumer asks for a new release when its URL expired

**Status:** Accepted (#547; the owner chose this read mechanism over consumers reading Editorial's container, and put the test definition in scope, on 2026-12-02); amended for #553: `CourseVersionPublishedV1`, `CourseVersionPublishedV2` and `TestDefinitionPublishedV1` are no longer published, by the publish or the republish. The owner decided on #532 (2026-12-02) that a published version's content travels by
claim check; #547 left it to the spec to decide how a consumer reads it after a retry, a republish or a replay days
later. Amends ADR 0002 (Editorial writes content documents with `IBlobWrites` and releases them like files; modules read
a claim check with `IClaimCheckReads`), ADR 0019 (the republish sends `CourseVersionPublishedV3` and
`TestDefinitionPublishedV2`) and ADR 0051 (the order of a version's events). Spec:
[`docs/specs/547-course-content-claim-check.md`](../specs/547-course-content-claim-check.md).

## Context

- Azure Service Bus Standard refuses a message above 256 KB (ADR 0053); the emulator does not. `CourseVersionPublishedV1`
  and `V2` carry every chapter with its text (up to 200,000 characters each, no chapter cap), and
  `TestDefinitionPublishedV1` up to 50 questions with 10 options of 400 characters, about 310 KB in plain ASCII and more
  once JSON escapes non-ASCII. Such an event cannot be sent and stays in Editorial's outbox.
- Only Catalog keeps chapter text; Learning keeps the chapter structure; Certification and Compliance keep no chapter;
  Assessment keeps the questions with their solutions.
- ADR 0002 (c): each service signs for, and reads, its own container alone; another module's blob is read only through a
  read URL that module signed, at most 15 minutes long, and copied into the reader's own container with `IBlobCopies`.
  Read access for Learning on Editorial's container, Learning asking Editorial over HTTP, and Editorial writing into
  Learning's container were each rejected there.
- The file and thumbnail releases already work that way. A consumer that has not copied within 15 minutes fails,
  is dead-lettered, and a replay fails again until an editor republishes (ADR 0002, ADR 0019). For a file that loses a
  file; for a version's chapters it would lose the version in Catalog and Learning.
- Dead letters stay in `wolverine_dead_letters` until replayed; nothing expires them.

## Options

- **A. A 15-minute read URL in the event, copied on first sight (the file pattern).** Retries within minutes work. A
  replay after expiry fails, and the version stays missing until an editor republishes. Rejected: the issue asks that a
  replay days later not lose the event.
- **B. A longer-lived SAS.** A user delegation SAS lives at most 7 days, so a later replay still fails, and it puts a
  week-long bearer credential for Editorial's blobs into every outbox row and dead letter. It amends
  `BlobUrlLifetime`'s 15-minute maximum. Rejected.
- **C. Consumers' identities read Editorial's published documents directly** (a container of published content, or a
  prefix of Editorial's, with Storage Blob Data Reader for each consumer's identity, and a second connection string per
  consumer in run mode). Never expires and needs no protocol. Rejected here because it reverses ADR 0002 (c), which the
  owner accepted and which named this alternative as rejected; it remains open to the owner as an amendment of ADR 0002.
- **D. Copy on first sight; when the URL has expired, ask Editorial for a new release.** Chosen.
- Also rejected: the consumer asking Editorial over HTTP (no service-to-service calls); Editorial copying into each
  consumer's container (it would sign for containers not its own); a Service Bus feature such as large messages
  (Premium only, ADR 0053 keeps Standard).

## Decision

- **Editorial stores the content in its own container, content-addressed and create-only.** At publish and at every
  republish or release, before the outbox's transaction opens, Editorial serializes the version's chapters
  (`CourseVersionContentV1`) and its test (`TestDefinitionContentV1`, which carries the solutions) with
  `ContentDocuments` (`src/Contracts/Editorial`, System.Text.Json web defaults), hashes each with SHA-256, and writes it
  with `IBlobWrites` under `course-versions/{version}/published/content-{sha256}.json` and
  `.../test-definition-{sha256}.json` (`application/json`). The hash in the name means a publish that lost its race
  leaves an orphan no later publish can collide with, and a republish of the same version finds its blob there.
- **The events carry identity and a claim check, never content.** `CourseVersionPublishedV3` (V2's fields without
  `Chapters`, plus `ContentReleaseV1 Content`) and `TestDefinitionPublishedV2` (V1's fields without `Questions`, plus
  `ContentReleaseV1 Questions`); `ContentReleaseV1(string Sha256, Uri ReadUrl, DateTimeOffset ExpiresAt)`, the URL signed
  as ADR 0002 signs any read URL (15 minutes, `Attachment("application/json")`). Both are bounded, a few KB each.
- **A consumer reads only its own copy once it has one** (`IClaimCheckReads`, `src/BuildingBlocks/Storage`): its own copy
  `course-versions/{version}/content-{sha256}.json` (Assessment: `test-definition-{sha256}.json`) if present; otherwise,
  while the URL has more than a minute left, `IBlobCopies` copies Editorial's blob into it; the bytes' SHA-256 must equal
  the event's, or the message is dead-lettered at once (`IPermanentMessageFailure`). A retry or a replay after the copy
  needs no URL.
- **An expired claim check is a request, not a failure.** With no copy and an expired URL, the consumer publishes a
  request of its own (`CatalogCourseVersionContentRequestedV1`, `LearningCourseVersionContentRequestedV1`,
  `AssessmentTestDefinitionRequestedV1`, each `(Guid CourseVersionId)`), stores nothing, and completes. Editorial
  consumes each and runs `ReleaseCourseVersionContent`: for a version it published (superseded and retired included) it
  writes its documents again (a no-op unless one went missing), signs fresh URLs and publishes V3 and test definition V2
  for that version alone. Every receiver deduplicates on the version id. A request for a version Editorial never
  published is logged and dropped.
- **Who reads content.** Catalog (chapters with text) and Learning (the structure) read `CourseVersionContentV1`;
  Assessment reads `TestDefinitionContentV1`. Certification and Compliance use V3's identity fields and never touch the
  claim check. Only Assessment may consume `TestDefinitionPublishedV2` or read `TestDefinitionContentV1`
  (`SolutionsGoOnlyToAssessment`).
- **V1, V2 and test definition V1 are no longer published** (#553). #547 kept publishing them, unconsumed; #553 stopped
  them. Their contracts stay in `src/Contracts`, unchanged. The order within a version is V3, test definition V2, file
  release, thumbnail release, retired.

## Consequences

- No integration event's body grows with a course's content: since #553 Editorial no longer sends V1, V2 or test
  definition V1. One of those still waiting in Editorial's outbox from before the deploy that brings #553 can wait there
  on Service Bus Standard for a large version, without holding back V3 or anything else (Wolverine sends per topic).
- A replay days later works without an editor: one request and one release, a few KB each. A backlog longer than 14
  minutes may cost another round; it converges once the backlog clears.
- No new Azure resource, role assignment, credential or setting. Five new topics (34 events of the emulator's room for
  about 45). Editorial consumes events of Catalog, Learning and Assessment, as Organisation consumes every module's
  erasure completion (ADR 0036).
- The content is stored up to three times (Editorial, Catalog, Learning) and the test twice. Nothing deletes it, by the
  decision below (#555).
- A content document is as large as its version; a consumer reads its own copy into memory once, as it did the message.
- `ChapterFilesReleasedV1` no longer grows with the number of PDF and video chapters (#554): Editorial releases a
  version's files twenty at a time (`EditorialIntegrationEventMappings.FilesPerRelease`), as many releases as the
  version needs, in chapter order, in the same commit. The fullest release, twenty files with 2 KB read URLs, stays
  below 64 KiB (`IntegrationEventMappingsTests`). No cap on chapters was needed, so no product decision; the contract is
  unchanged and Learning's consumer, which already deduplicates each file on its derived name, takes each release as
  it comes. Rejected: a cap on chapters per version (a product rule nobody asked for) and one event per file (a new
  contract, and a message and a copy attempt per file where twenty share one).
- Deploy: remove by hand the durable bindings of V1, V2 and test definition V1 to their former consumers' queues on a
  broker that keeps its data (ADR 0011), or the subscriptions on Service Bus if the deployment leaves them, then run the
  republish once (ADR 0019), as ADR 0051 required for V2. Since #553 nothing new goes to those bindings; removing them
  still keeps an event left over from before the deploy from becoming a dead letter per former consumer.
- `0054` was the next free number when this was written (0002 and 0007 are each held twice already). If it is taken when
  #547 merges, this file and every reference to it are renumbered.

## Retention of the content documents (#555)

**Decision: no content document and no consumer's copy is deleted for now, and no cleanup is built.** A document is
deleted only together with the version it holds, which nothing does today. Reasons:

- **Every document can be rebuilt, so a deletion would lose nothing and keeping one costs little.** Editorial's
  documents are a serialization of a published version that never changes, and its database keeps that version,
  superseded and retired ones included. `ReleaseCourseVersionContent` writes a missing document again under the same
  hash. A consumer's copy only spares a replay the round trip of a release request: a consumer without its copy and with
  an expired URL asks for a release and copies again. So neither kind of blob is the record of anything; each is a
  cache of rows that are kept anyway.
- **Deleting them would shorten no retention.** The same chapters and questions stay in Editorial's database, and in
  Catalog's, Learning's and Assessment's tables, for as long as the version exists. No module deletes a version or its
  copy: there is no endpoint, sweep or consumer that does.
- **They hold no personal data.** `CourseVersionContentV1` holds the version's id and each chapter's id, position, title,
  kind, duration, text and file name. `TestDefinitionContentV1` holds each question's and option's id, type, text and
  correctness. No author, reviewer, approver, publisher, learner or person id is in either. The reviewer and returner
  names that the erasure forgets (ADR 0036, Editorial's slice) live in Editorial's tables, never in a document.

  Chapter and question text is course material an editor writes. If an editor wrote a person's details into it, that
  person's erasure would not find them, neither in the documents nor in any module's tables. Such text is corrected the
  way any course content is: by a new version, which writes documents of its own. The documents of the old version keep
  the text exactly as long as the old version does. This is no new exposure, and an erasure that had to search course
  text would be a decision of its own.
- **Orphans are rare and small.** A publish whose transaction lost its race (409) leaves its documents behind. A later
  publish of the same content finds them under the same name. A publish of edited content writes new names, and the old
  ones are orphaned. A document is a few KB to a few MB, at most two per publish attempt.

**When to revisit:** when a version, or a module's copy of one, can be deleted, its documents go with it. That is also
when content-document storage shows up in the storage account's costs. Editorial's orphans can then be swept: a blob
under `course-versions/{version}/published/` whose hash matches neither of the version's documents, if any, and that
is older than a grace period of a day, the longest a publish can hold a name before its transaction ends. That sweep
belongs with ADR 0002's sweep of unreferenced chapter files, not here.
