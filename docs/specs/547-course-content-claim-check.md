# #547: A published course version's content travels by claim check

Spec, plan and tasks for issue #547 (architect, phases 1 to 3). The decision on how consumers read the content is
[ADR 0054](../adr/0054-course-content-travels-by-claim-check.md). This repository had no folder for specs before; the
board's workflow says a spec goes into the pull request, and this file is that spec, kept beside the ADRs.

ADRs this relies on: 0002 (one container per module, `IBlobWrites`, `IBlobCopies`, `IBlobReads`, 15-minute read URLs),
0004 (local queues, retries, dead letters), 0011 and 0053 (broker topology derived by `MessagingTopology`, one topic per
event, the publisher check), 0019 (republish, dedup on the version id), 0027 (error codes), 0051 (V1 to V2 move, release
events beside the version event), 0053 (Service Bus Standard, 256 KB per message, the emulator does not enforce it).

## 1. What is true today (verified in the code)

| Event | Body grows with | Worst case | Consumers |
| --- | --- | --- | --- |
| `CourseVersionPublishedV1` | chapter count and each chapter's `Text` (`MarkdownText.MaxLength` 200,000 chars, no chapter cap) | unbounded | Learning, Certification |
| `CourseVersionPublishedV2` | the same | unbounded | Catalog, Compliance |
| `TestDefinitionPublishedV1` | questions (`QuestionCount.Maximum` 50) × (text 1,000 + up to `DraftedQuestion.MaxOptions` 10 options × 400 chars) | ≈ 250,000 chars of text: about 310 KB in plain ASCII, up to ≈ 1.5 MB with System.Text.Json's default `\uXXXX` escaping of non-ASCII (German) | Assessment only |
| `ChapterFilesReleasedV1` | file-chapter count (one read URL, ≈ 0.5 to 0.8 KB, per PDF or video chapter) | unbounded, passes 256 KB at roughly 300+ file chapters | Learning |
| `CourseThumbnailReleasedV1`, `CourseVersionRetiredV1` | nothing | a few KB | |

Who uses the chapters:

- **Catalog** (`CourseVersionPublishedV2Consumer`) stores every chapter, `Text` and `File` included, and answers the text.
- **Learning** (`CourseVersionPublishedV1Consumer`) stores the chapter *structure* (id, position, kind, video duration), never the text.
- **Certification** (V1) and **Compliance** (V2) store no chapter at all.
- **Assessment** stores every question with its options and solutions.

So the chapter list itself, not only its text, grows with the course (≈ 1 KB per chapter without text: 200+ chapters
pass 256 KB). The claim check therefore moves the whole chapter list out of the event, and Certification and
Compliance need no content at all.

`TestDefinitionPublishedV1` is bounded, but its bound is above 256 KB, so it fails on Service Bus Standard the same way.
**Decision: in scope**, with the same mechanism (section 4), as the last task group (T10 to T12), because the issue's
first "done when" covers every integration event and the mechanism is shared. `ChapterFilesReleasedV1` grows with the
number of file chapters, not with text; it is **a follow-up** (section 10, question Q1 for the owner).

## 2. Decision in one paragraph

At publish, Editorial writes the version's chapters (and, separately, its test) as an immutable, content-addressed JSON
document into **its own** container with `IBlobWrites`, then publishes `CourseVersionPublishedV3` and
`TestDefinitionPublishedV2`, each carrying the identity fields, the document's SHA-256 and a 15-minute read URL on it,
never the chapters or questions. A consumer that needs the content copies the document into **its own** container with
`IBlobCopies` (the name derived from the version and the hash), verifies the hash, and from then on reads only its own
copy, so a retry or a replay after the copy never needs Editorial's URL again. If its copy is missing and the URL has
expired (a dead letter replayed days later, a backlog), the consumer does not fail: it publishes a small
"content requested" event of its own, and Editorial answers by releasing that version again with a freshly signed URL.
Certification and Compliance read only the identity fields and never touch the content. V1, V2 and
`TestDefinitionPublishedV1` keep being published, unchanged, until a follow-up stops them.

## 3. Contracts (`src/Contracts/...`, all new, nothing existing edited)

### 3.1 Editorial (`src/Contracts/Editorial/`)

```csharp
/// The claim check for a document Editorial stored in its own container.
public sealed record ContentReleaseV1(string Sha256, Uri ReadUrl, DateTimeOffset ExpiresAt);

public sealed record CourseVersionPublishedV3(
    Guid CourseId,
    Guid CourseVersionId,
    int VersionNumber,
    string Title,
    int ValidityMonths,
    string? Description,          // as V2: 1 to 500 chars, null for a version published before #503
    ContentReleaseV1 Content)     // the CourseVersionContentV1 document
    : IntegrationEvent;

public sealed record TestDefinitionPublishedV2(
    Guid CourseId,
    Guid CourseVersionId,
    int PassingScorePercent,
    int MaxAttempts,
    ContentReleaseV1 Questions)   // the TestDefinitionContentV1 document; carries the solutions
    : IntegrationEvent;
```

- `Sha256`: 64 lower-case hex characters, the SHA-256 of the document's exact bytes as stored.
- `ReadUrl`: a read URL Editorial signed on its blob, `BlobUrlLifetime.Maximum` (15 minutes),
  `BlobReadHeaders.Attachment("application/json")`; a bearer credential until `ExpiresAt`, as in ADR 0002.
- No blob name travels: the consumer derives its copy's name (section 5.1), and Editorial's own name is Editorial's.
- `CourseVersionPublishedV3`'s doc comment says: consumed by Catalog, Learning, Certification and Compliance; may be
  republished or released again under a new event identifier and with a new URL; deduplicate on `CourseVersionId`.
  `TestDefinitionPublishedV2`'s says: Assessment only, carries (a URL to) the solutions.

Documents (not integration events; records in the same folder, serialized once by Editorial):

```csharp
public sealed record CourseVersionContentV1(Guid CourseVersionId, IReadOnlyList<CourseChapterV1> Chapters);
public sealed record TestDefinitionContentV1(Guid CourseVersionId, IReadOnlyList<TestQuestionV1> Questions);
```

They reuse `CourseChapterV1` and `TestQuestionV1` unchanged, so the chapter and question shapes are exactly what V1/V2
and `TestDefinitionPublishedV1` carry today.

`ContentDocuments` (static, `src/Contracts/Editorial/ContentDocuments.cs`): the one place that turns a document into
bytes and back: `byte[] Serialize<T>(T document)`, `T Deserialize<T>(ReadOnlySpan<byte>)`, `string Sha256Of(ReadOnlySpan<byte>)`.
Options: `new JsonSerializerOptions(JsonSerializerDefaults.Web)` (camelCase, the enums' own
`JsonStringEnumConverter` attributes), no indentation. Serialization is deterministic for a given document and options,
which the republish relies on (same version, same bytes, same hash, same name).

### 3.2 Requests, one per consumer that reads content

Named after their module like the erasure events (`<Module>ErasureCompletedV1`), so no two share a simple name:

- `src/Contracts/Catalog/CatalogCourseVersionContentRequestedV1(Guid CourseVersionId)`
- `src/Contracts/Learning/LearningCourseVersionContentRequestedV1(Guid CourseVersionId)`
- `src/Contracts/Assessment/AssessmentTestDefinitionRequestedV1(Guid CourseVersionId)`

Each is consumed by Editorial alone. Five new topics in all (V3, test definition V2, three requests): 29 events today,
34 after, inside the emulator's room for about 45 (ADR 0053).

### 3.3 Sizes

- `CourseVersionPublishedV3` is bounded by its fields: two Guids, two ints, a title of 150 and a description of 500
  characters (at most 6 bytes each escaped), a 64-character hash and one SAS URL (under 1.5 KB with a user delegation
  key). Under 6 KB; the contract test pins the worst case below 16 KiB.
- `TestDefinitionPublishedV2` likewise, under 2 KB; pinned below 16 KiB.
- The documents are unbounded and do not travel.

## 4. How consumers read the content durably (summary of ADR 0054)

Options compared (details and rejected alternatives in the ADR):

| | A. URL in the event, as files today | B. Long-lived SAS | C. Consumers' identities may read Editorial's published container | **D. Copy on first sight, and ask for a new release when the URL has expired** |
| --- | --- | --- | --- | --- |
| Retry within minutes | works | works | works | works (own copy, or URL still valid) |
| Replay days later | fails until an editor republishes; the version is missing from Catalog and Learning meanwhile | fails after 7 days at most (user delegation SAS limit); dead letters keep forever | works | works: own copy if made, else one request and an automatic release |
| ADR 0002 | as is | amends `BlobUrlLifetime` (15 min max) and puts a week-long bearer credential in outboxes and dead letters | reverses (c), which 0002 explicitly rejected for Learning | as is: each service signs and reads only its own container; another module's blob only through a URL that module signs |
| New credential, resource or RBAC | none | longer-lived bearer URLs | a container and a reader role per consumer | none |

**Chosen: D.** It is the only option that survives a replay days later without amending ADR 0002, and it adds no
resource, role or credential. C would be simpler, but it reverses an accepted decision of the owner's; it is recorded in
ADR 0054 as the alternative the owner may prefer later.

## 5. Behaviour

### 5.1 Names, format, immutability

| Where | Blob name | Written by |
| --- | --- | --- |
| `editorial-blobs` | `course-versions/{version}/published/content-{sha256}.json` | Editorial, `IBlobWrites.CreateAsync`, `application/json` |
| `editorial-blobs` | `course-versions/{version}/published/test-definition-{sha256}.json` | Editorial, the same |
| `catalog-blobs`, `learning-blobs` | `course-versions/{version}/content-{sha256}.json` | the consumer, `IBlobCopies.CopyFromAsync` |
| `assessment-blobs` | `course-versions/{version}/test-definition-{sha256}.json` | Assessment, the same |

- Content-addressed: the hash is in the name, so a publish that lost its race (the blob is written before the commit)
  leaves an orphan that no later publish of edited content can collide with; a republish of the same version finds the
  same name (`BlobWriteOutcome.AlreadyThere`) and writes nothing. All four are create-only and never deleted (they join
  ADR 0002's cleanup follow-up). No personal data: chapters, questions and file references only.
- UTF-8 JSON as `ContentDocuments` writes it. Size: as large as the version (no limit is introduced); a consumer reads its
  own copy into memory once, as the message body was before.

### 5.2 Editorial

- **Publish** (`PublishCourseVersionHandler`): after the domain call and before the first `PublishAsync` (the outbox
  opens its transaction there, as with signing today): map the version to both documents, serialize, hash, write each
  with `IBlobWrites` (`AlreadyThere` is fine), sign a read URL on each. Then publish, in this order:
  V1, V2, **V3**, test definition V1, **test definition V2**, file release, thumbnail release. A storage failure answers
  500 and commits nothing, as a signing failure does today. A lost race may leave the written blobs; nothing is sent.
- Helper: `PublishedContent` (`Editorial.Application/IntegrationEvents/`, beside `ChapterFileReadUrls`), with
  `ReleaseAsync(CourseVersion, CancellationToken)` returning both `ContentReleaseV1`s; the mappings stay pure:
  `ToCourseVersionContentV1()`, `ToTestDefinitionContentV1()`, `ToCourseVersionPublishedV3(ContentReleaseV1)`,
  `ToTestDefinitionPublishedV2(ContentReleaseV1)` in `EditorialIntegrationEventMappings`.
- **Republish** (`RepublishCourseVersionsHandler`, ADR 0019): for each published version, `PublishedContent.ReleaseAsync`
  beside the existing signing, before the first publish; the order above, then retired. `EditorialRepublishedEventsDto`
  does not change (`CourseVersions` and `TestDefinitions` count versions, not event versions), so the OpenAPI document
  and the web app do not change.
- **Release again on request** (new): command `ReleaseCourseVersionContent(CourseVersionId)` under
  `Editorial.Application/Commands/ReleaseCourseVersionContent/`, no endpoint. It loads the version; one that is unknown
  or has no `PublishedAt` is logged as a warning and answers success with nothing sent (a retry cannot change it). For a
  published one (superseded and retired included) it runs `PublishedContent.ReleaseAsync` and publishes **V3 and test
  definition V2 only**, then commits. Three consumers in `Editorial.Application/Consumers/`
  (`CatalogCourseVersionContentRequestedV1Consumer`, `LearningCourseVersionContentRequestedV1Consumer`,
  `AssessmentTestDefinitionRequestedV1Consumer`) each dispatch it. No dedup: every request yields a release, and every
  receiver drops what it holds by the version id.

### 5.3 The shared read: `IClaimCheckReads` (`src/BuildingBlocks/Storage/`)

Registered by `AddModuleBlobStorage` beside the others, no container parameter:

```csharp
Task<ClaimCheckRead> ReadAsync(BlobUrl source, string sha256, BlobName copy, CancellationToken cancellationToken);
// union ClaimCheckRead(ClaimCheckContent /* ReadOnlyMemory<byte> Bytes */, ClaimCheckExpired);
```

1. If the module's own container holds `copy` (`IStoredBlobs.FindAsync`), read it (`IBlobReads`).
2. Else, if `source.ExpiresAt <= now + 1 minute` (`TimeProvider`), answer `ClaimCheckExpired` without any request.
3. Else `IBlobCopies.CopyFromAsync(source, copy)` (its origin check stays), then read the copy.
4. Compare SHA-256 of the bytes read with `sha256`; a mismatch throws `ClaimCheckMismatchException`
   (`IPermanentMessageFailure`: dead-lettered at once, since the copy is create-only and a retry reads the same bytes).

Any storage failure is thrown and retried as today (1 to 32 s, then dead-lettered).

### 5.4 Consumers

Every new consumer deduplicates on `CourseVersionId` first, before any blob I/O, so a republish or a release costs one
key lookup per receiver.

| Module | New consumer | Removed | What it does |
| --- | --- | --- | --- |
| Catalog | `CourseVersionPublishedV3Consumer` | `CourseVersionPublishedV2Consumer` | exists → return; `ReadAsync`; on `ClaimCheckExpired` publish `CatalogCourseVersionContentRequestedV1` and commit, store nothing; on content deserialize `CourseVersionContentV1`, require its `CourseVersionId` to equal the event's, apply today's guards (NUL, unique chapter ids, description), store the version with chapters as today, commit |
| Learning | `CourseVersionPublishedV3Consumer` | `CourseVersionPublishedV1Consumer` | the same, with Learning's request and today's guards (at least one chapter, unique ids, position ≥ 1, video duration 1 to 14,400 s); stores the structure only |
| Certification | `CourseVersionPublishedV3Consumer` | `CourseVersionPublishedV1Consumer` | today's V1 logic on V3's identity fields; never reads `Content` |
| Compliance | `CourseVersionPublishedV3Consumer` | `CourseVersionPublishedV2Consumer` | today's V2 logic on V3's fields; never reads `Content` |
| Assessment | `TestDefinitionPublishedV2Consumer` | `TestDefinitionPublishedV1Consumer` | as Catalog, with `TestDefinitionContentV1` and `AssessmentTestDefinitionRequestedV1`; today's `Refuse` checks; never logs the payload |

No table changes, so **no migration** in any module. `CourseVersionRetiredV1`, `ChapterFilesReleasedV1` and
`CourseThumbnailReleasedV1` and their consumers are untouched.

The architecture rule `SolutionsGoOnlyToAssessment` extends to `TestDefinitionPublishedV2` and
`TestDefinitionContentV1` (a `*Consumer` taking either, or any type outside Assessment's Application that deserializes
the latter, is a violation; the consumer-parameter check is what the rule can see, so it checks parameters of both).

### 5.5 V1, V2 and test definition V1

Published unchanged, in the order above, by publish and republish, and nobody consumes them once this ships (the
same as V2 before #509, ADR 0051). A follow-up issue stops publishing them and removes their mappings, as the issue
asks. Until it ships, a large version's V1/V2 (and a maximal test definition V1) would still be refused by Service Bus
Standard and wait in Editorial's outbox for their own topics; Wolverine sends per topic, so V3 and the rest are not
held by them. The follow-up must ship before staging carries such a version over Service Bus.

### 5.6 Idempotency and order

- Consumers: insert-once copies keyed by the version id (ADR 0019), unchanged; the copy blob's derived name is the
  blob-level dedup (`AlreadyThere`). A request published twice yields two releases; both are dropped by key.
- No order is assumed between V3, its re-releases, and the other events.
- A stuck backlog longer than the URL's lifetime makes a request, a release, and possibly another request when that
  release also waits more than 14 minutes; it converges when the backlog clears. Each round is three small messages.

### 5.7 Failure modes

| Situation | Result |
| --- | --- |
| Retry, own copy made | reads own copy, URL not needed |
| Retry, no copy, URL valid | copies, continues |
| Copy refused because the storage service saw the URL as expired (clock skew) | thrown, retried; a later attempt sees it expired and requests |
| Dead letter replayed days later, no copy | `ClaimCheckExpired` → request → Editorial releases again (rewrites its blob if it went missing) → the new V3 is stored |
| Dead letter replayed, copy exists | reads copy, stores |
| Editorial's blob missing while the URL is valid | 404 thrown, retried, dead-lettered; its replay takes the expired path, and the release rewrites the blob |
| Hash mismatch | `ClaimCheckMismatchException`, dead-lettered at once; an operator removes the bad copy and replays |
| Document's version id differs, or a guard fails | `GuardException`, retried and dead-lettered as today's poison messages |
| Request for a version Editorial never published | logged, nothing sent, no retry |
| Storage or identity outage at publish | publish answers 500, nothing committed (as today) |

### 5.8 Local and deployed

- Run mode: Azurite (3.38.0, pinned for Put Blob From URL), account-key service SAS; each service gets its own
  container's connection string `blobs`. Nothing in the AppHost changes.
- Deployed: Editorial signs with its user delegation key; each consumer's identity already holds Storage Blob Data
  Contributor on its own container, which is all Put Blob From URL needs on the destination; the source is authorized
  by the SAS; the account's `allowedCopyScope: 'AAD'` allows same-account copies. **No new resource, role, credential or
  setting.** `MessagingTopology` derives the new topics and subscriptions (Editorial gains three consumed events; Catalog,
  Learning and Assessment one published each); nothing is listed by hand.

## 6. Tests that prove "done when"

- **The size test** (integration, `tests/Integration.Tests/EditorialClaimCheckTests.cs`): an editor publishes a version
  with three text chapters of 120,000 characters each, including non-ASCII text (> 256 KB of chapter text, > 1 MB as
  today's escaped JSON), and a test of 50 questions with 10 options each at maximum length. It then shows every consumer
  receiving it: Catalog answers the chapters with their full text (`GET /catalog/...`), Learning holds the chapter
  structure, Certification and Compliance hold the version, Assessment holds the 50 questions (the same observation
  paths the existing tests use: endpoints where they exist, else the `*Database` helpers). It reads the V3 and test
  definition V2 messages from the transport (a queue or subscription of the test's own, as `EditorialPublishedEventsTests`
  does) and asserts each body's byte length below 256 KiB, and below 16 KiB. Written against the transport `main` uses
  when this merges (RabbitMQ today; the Service Bus emulator if ADR 0053 steps 2 and 3 merge first).
- **Republish**: `EditorialRepublishTests` asserts V3 and test definition V2 go out per published version, with a fresh
  URL, and that a consumer that already holds the version changes nothing.
- **Replay after expiry** (integration): a hand-built V3 for a version Catalog does not hold, with `ExpiresAt` in the
  past, published as Editorial (as the existing hand-built announcement tests do) reaches Catalog, which requests; the
  version then appears in Catalog with its chapters. Unit tests cover the same paths for each consumer with a
  `FakeTimeProvider`.

## 7. Deploy note (goes into ADR 0054 and the README's republish section)

After deploying, run `POST /editorial/course-versions/republish` once (required, as in ADR 0051): V1/V2/test definition V1
messages queued for the old consumers find no handler and are dead-lettered, and the new consumers' subscriptions exist
only from this deploy. On RabbitMQ with a volume, first remove by hand the durable bindings
`CourseVersionPublishedV1 → learning, certification`, `CourseVersionPublishedV2 → catalog, compliance` and
`TestDefinitionPublishedV1 → assessment` (ADR 0011), or every publish leaves one dead letter per module. On Service Bus,
remove those subscriptions if the deployment does not.

## 8. Plan: tasks, in order, one commit each (lane: backend)

Each task: the tests named are written first, committed alone and seen failing (red first), then the change that turns them green.
"Topology tests" means whichever of `MessagingTopologyTests`, `AppHostBrokerUsersTests`, `BrokerPermissionsTests` (or
their Service Bus replacements) exist on `main` and pin per-module event lists.

| # | Module(s) | Change | Tests first |
| --- | --- | --- | --- |
| T1 | Contracts | `ContentReleaseV1`, `CourseVersionContentV1`, `CourseVersionPublishedV3`, `ContentDocuments` | `tests/Contracts.Tests/Editorial/EditorialEventsTests.cs`: V3 survives the wire; carries no chapter, text or question property; worst case (150-char title, 500-char description of non-ASCII, 2 KB URL) serializes below 16 KiB; `ContentDocuments` round-trips and gives identical bytes and hash twice. Topology tests: Editorial publishes V3 |
| T2 | BuildingBlocks | `IClaimCheckReads`, `ClaimCheckRead` union, `ClaimCheckMismatchException`, registration in `AddModuleBlobStorage` | `tests/BuildingBlocks/Storage.Tests/ClaimCheckReadsTests.cs`: own copy read without copying; expired (FakeTimeProvider) answers expired with no request; valid copies then reads; mismatch throws a permanent failure. Against Azurite (`BlobStorageTests`): copy from another container's read URL, then read, hash matches |
| T3 | Editorial | Pure mappings `ToCourseVersionContentV1`, `ToCourseVersionPublishedV3`; `PublishedContent.ReleaseAsync` (content document only); publish sends V3 after V2 | `IntegrationEventMappingsTests`, `PublishCourseVersionTests`: document holds every chapter in order with text; blob written under the hash name before the first publish; V3's hash and URL match; a lost race sends nothing |
| T4 | Editorial | Republish sends V3 | `RepublishCourseVersionsTests`: order V1, V2, V3, test, files, thumbnail, retired; the blob write finds `AlreadyThere` |
| T5 | Editorial | `ReleaseCourseVersionContent` command and handler (V3 only for now) | Handler tests: published (also superseded, retired) → V3 with a fresh URL; unknown or never published → nothing, logged |
| T6 | Certification | `CourseVersionPublishedV3Consumer`, remove the V1 consumer | Port `CourseVersionPublishedV1ConsumerTests` to V3; topology tests |
| T7 | Compliance | `CourseVersionPublishedV3Consumer`, remove the V2 consumer | Port `CourseVersionPublishedV2ConsumerTests`; topology tests |
| T8 | Contracts, Catalog, Editorial | `CatalogCourseVersionContentRequestedV1`; Catalog's V3 consumer (remove V2's); Editorial's request consumer | Catalog consumer tests (stored once; own copy reused; expired → request published, nothing stored; version-id mismatch refused; guards as today); Editorial consumer dispatches the command; topology tests |
| T9 | Contracts, Learning, Editorial | `LearningCourseVersionContentRequestedV1`; Learning's V3 consumer (remove V1's); Editorial's request consumer | As T8, with Learning's guards |
| T10 | Contracts, Editorial | `TestDefinitionContentV1`, `TestDefinitionPublishedV2`; publish, republish and `ReleaseCourseVersionContent` send it after test definition V1 / with V3 | Contract tests (wire, no solutions outside the document, < 16 KiB); `PublishCourseVersionTests`, `RepublishCourseVersionsTests`, release handler tests |
| T11 | Architecture | `SolutionsGoOnlyToAssessment` covers `TestDefinitionPublishedV2` and `TestDefinitionContentV1` | The rule's own tests with a probe consumer outside Assessment |
| T12 | Contracts, Assessment, Editorial | `AssessmentTestDefinitionRequestedV1`; `TestDefinitionPublishedV2Consumer` (remove V1's); Editorial's request consumer | Port `TestDefinitionPublishedV1ConsumerTests`; expired path; topology tests |
| T13 | Integration | `EditorialClaimCheckTests` (size test, every consumer, replay after expiry); `EditorialRepublishTests` | These are the tests; run against Aspire |
| T14 | Docs | ADR 0054 to Accepted; status amendments on 0002, 0019, 0051; README republish section and deploy note | n/a (docs) |

Order constraints: T1 before everything; T2 before T8, T9, T12; T3 before T5; T10 before T12; T13 after T12. T6 and T7
are independent of T2. Migrations: none. OpenAPI and web app: unchanged. Coverage: Editorial and the consumers'
Application layers stay at or above 80 %.

## 9. Out of scope, follow-ups to open

1. Stop publishing `CourseVersionPublishedV1`, `CourseVersionPublishedV2` and `TestDefinitionPublishedV1`; remove their
   mappings and contracts' producers (the contracts themselves stay, never edited). Must ship before a large version
   crosses Service Bus Standard.
2. `ChapterFilesReleasedV1` grows with the number of file chapters (Q1 below; done in #554).
3. Cleanup of unreferenced content documents joins ADR 0002's blob-cleanup follow-up.

## 10. Owner decisions this spec does not take

- **Q1.** `ChapterFilesReleasedV1` passes 256 KB at roughly 300 PDF or video chapters in one version, and nothing caps a
  version's chapters. Cap the number of chapters per version (a product rule; which number?), or release files one
  event per chapter (`ChapterFileReleasedV1`)? Not needed for #547; needed before such a course crosses Service Bus.
  **Answered by #554 without an owner decision:** the files go out twenty per `ChapterFilesReleasedV1`, as many
  releases as the version needs (ADR 0054).
- **Not a question, but the owner may overrule:** ADR 0054 chooses re-release on request over giving consumers' identities
  read access to Editorial's published content (option C), because C reverses ADR 0002 (c). If the owner prefers C, that
  is an amendment of ADR 0002 and replaces T5, T8 to T9's request events and T12's.
