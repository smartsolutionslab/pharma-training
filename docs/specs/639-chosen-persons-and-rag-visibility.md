# #639 — Chosen persons name their reason, person-like members are caught, an index holds what every caller may see

Spec, plan and tasks for "Agent tools: ChosenPerson reason, person-like primitives, RAG visibility". Written against
`main` at `dd5690ed` (#638 merged). Lane: backend. No implementation code or tests are part of this document.

## 1. Relies on

- **ADR 0059** (`docs/adr/0059-the-start-pages-assistant-uses-agents-and-retrieval.md`): "A tool acts for the caller,
  never for whom the model names (#628)", "Agents' tools only read until the panel can confirm", and the vector index in
  each module's schema. This issue amends that ADR; it adds no new numbered ADR, because it makes no new choice: it
  tightens the checks ADR 0059 already decided on.
- **`docs/adr/fabric/backend-llm-agents-agent-framework.md`** and **`docs/adr/fabric/backend-llm-extras-rag.md`**: tools
  go through `DispatcherTool`; a module's vectors are its own (`ModulesSearchOnlyTheirOwnVectors`).
- **AGENTS.md**: the agents section (tools, `.Sends<TRequest>()`, `[ActingPerson]`), the RAG section ("index only what
  may leave the project, and only what the module owns"), "An architecture rule is a class implementing
  `IArchitectureRule`", "Test discipline: red first", "Authorization: by role" (policies decide, not handlers' role
  checks), "DDD depth: strict" (queries may hold primitives, so a `Guid Learner` is legal in a query).
- **#628 / #638** (the rule `ToolRequestsTakeTheActorFromTheCaller`, `[ActingPerson]`, `[ChosenPerson]`) and **#627**
  (where point 3 was found).

## 2. What is true today (verified in the code)

- `ChosenPersonAttribute` (`src/BuildingBlocks/Agents/ChosenPersonAttribute.cs`) takes no argument.
- `ToolRequestsTakeTheActorFromTheCaller` (`tests/Architecture.Tests/Rules/`) reads every tool request
  (`EveryAgentToolRequestIsValid.AllToolRequests`: the `TRequest` of every `DispatcherTool.For<TRequest>` call in a
  module assembly) and, for each public instance property not `[ActingPerson]`:
  - fails a member named `By`, or ending in `By` and holding a Guid or a Guid value object, that lacks `[ActingPerson]`;
  - fails a member whose **type name** ends in `PersonId` unless it is `[ChosenPerson]`.
  A `Guid Learner`, `Guid Caller`, `Option<Guid> Owner` or a value object over a Guid not named `…PersonId` passes.
- **Tool requests today:** only `Assistant.Application.Queries.CountWords.CountWords(string Text)`, made a tool in
  `AssistantAgent` and sent by `GET /assistant/words/count` (`WordEndpoints`, `.Sends<CountWords>()`). The rule's
  probes are `ProbeToolCommand`, `ProbeToolQueryTakingTheActorFromTheModel`, `ProbeToolQueryTakingTheActorFromTheCaller`
  and `ProbeToolQueryNamingALearner`, made tools in `ProbeAgentTools`.
- **Every use of the two attributes today:**

  | Where | Member | Attribute | Endpoint that sends the request | Person comes from |
  |---|---|---|---|---|
  | `Compliance.Application/Queries/ListMyAssignments` | `PersonId Learner` | `[ActingPerson]` | `GET /compliance/me/assignments` (`MyAssignmentEndpoints`), no `.Sends<>()` | the token (`ComplianceCaller.PersonOf(user)`) |
  | `Organisation.Application/Queries/GetMyPharmacy` | `PersonId Person` | `[ActingPerson]` | `GET /organisation/pharmacies/{id}` (`PharmacyEndpoints`), no `.Sends<>()` | the token (`CallerClaims.PersonOf(user)`) |
  | `Organisation.Application/Queries/ListMyPharmacies` | `PersonId Person` | `[ActingPerson]` | `GET /organisation/pharmacies/mine` (`PharmacyEndpoints`), no `.Sends<>()` | the token (`CallerClaims.PersonOf(user)`) |
  | `tests/Agents.Tests/ReadAsText`, `WordsReadBy` | `ReadBy` | `[ActingPerson]` | test doubles of `DispatcherTool` | — |
  | `tests/Architecture.Tests/Probes/ProbeToolQueryTakingTheActorFromTheCaller` | `By`, `RequestedBy` | `[ActingPerson]` | probe | — |
  | same probe | `ProbePersonId Colleague` | `[ChosenPerson]` | probe | — |

  All three production uses are correctly `[ActingPerson]`: each endpoint fills the person from the token. **No
  production request carries `[ChosenPerson]`**, so the required reason changes only the probe. None of the three is a
  tool yet (#616 will make the first module queries tools).
- **Person-like members in module requests that the new name rule (point 2) would flag if they became tools** (none is a
  tool today, so the rule flags nothing in production now): `Guid Learner` in Assessment's `GetExaminationSession`,
  `GetAttemptResult`, `GetCurrentAttempt`, `GetExaminationBySession` and Learning's `GetChapterMedia`,
  `GetLearningSession`; `Guid Caller` in four Certification queries. Each is filled from the token by its endpoint, so
  as a tool each must become `[ActingPerson] PersonId …` (an acting person must be a Guid value object,
  `DispatcherTool.Problems`). The `Guid` members it must **not** flag are named `Id`, `Version`, `ExaminationId`,
  `PharmacyId`, `SessionId`, `ChapterId`, `CertificateId`, `AttemptId`.
- **`ModuleVectorIndex<TContext>`** (`src/BuildingBlocks/Rag/ModuleVectorIndex.cs`) searches the whole `embeddings`
  table of the module's schema: no filter, no notion of who asks. It is registered in every service host
  (`AddModuleVectorIndexes`) but **no module calls `IndexAsync` or `SearchAsync` yet**. An agent runs at
  `POST /<module>/agents/{name}` (`src/Host/Wiring/AgentUiEndpoints.cs`), which requires the default policy only: every
  signed-in user with the API audience is a caller of every module's agents.
- Architecture rules that read the hosts' endpoint tables exist: `EveryAgentToolRequestHasAnEndpoint` and
  `EveryEndpointDeclaresItsAuthorization` start every service host with a `WebApplicationFactory` (no hosted services)
  in Development and in Production and read `EndpointDataSource`. Every host calls `AddOpenApi`, so ApiExplorer's
  `IApiDescriptionGroupCollectionProvider` is registered and describes each minimal-API endpoint's parameters with
  their binding source.

## 3. Decisions

### D1. `[ChosenPerson]` names its reason, and the rule checks and quotes it (point 1, first half)

- `ChosenPersonAttribute` gets one required constructor argument, the reason, exposed as `public string Reason { get; }`:

  ```csharp
  [ChosenPerson("AssignCourseHandler checks the caller manages the learner's pharmacy")] PersonId Learner
  ```

  The constructor stores the value as given and does not guard it: an attribute's constructor runs when reflection reads
  the attribute, so a throw there would crash the rule instead of naming the member. The rule is the check.
- `ToolRequestsTakeTheActorFromTheCaller` reads the reason from the property, or from the record's constructor
  parameter of the property's name (as `IsChosenPerson` does today), and fails a `[ChosenPerson]` member of a tool
  request when:
  1. the reason is null, empty or white space:
     `{Request}.{Member} is [ChosenPerson] without a reason: say which handler checks what for the chosen person, [ChosenPerson("{Handler} checks …")].`
  2. the reason does not contain, ordinally, the simple name of the request's handler — the one type in the request's
     assembly implementing `ICommandHandler<TRequest, _>` or `IQueryHandler<TRequest, _>`:
     `{Request}.{Member} is [ChosenPerson("{reason}")], which does not name {Handler}, the handler that checks it: say what {Handler} checks for the chosen person.`
  3. the request has no handler in its assembly:
     `{Request}.{Member} is [ChosenPerson("{reason}")], but {Request} has no handler in its assembly to check it.`
- **Echo.** Every message the rule writes about a `[ChosenPerson]` member quotes its reason verbatim, and the message for
  an unmarked person (existing, and D3's) shows the attribute with the request's handler filled in:
  `… or [ChosenPerson("{Handler} checks …")] if the caller may name someone else and {Handler} checks that.` (`{Handler}`
  is `its handler` when there is none.) ADR 0059 lists every `[ChosenPerson]` in production with its reason (none today;
  #616 or whichever issue adds the first one adds its row).

### D2. A chosen person must come from the request, checked from the hosts' API descriptions (point 1, second half)

**Feasibility.** Whether an endpoint's lambda passes a route value or `ClaimsPrincipal`-derived value into the request
it builds is data flow inside a delegate; reading it from IL would be fragile (closures, helpers such as
`ComplianceCaller.PersonOf`, async state machines). What *is* reliable and static is the endpoint's **parameter list
with binding sources**, which ApiExplorer already infers for the OpenAPI document. The rule therefore checks that the
person *can* come from the request; it does not prove the lambda uses it. The residual case (an endpoint that binds
`{learner}` and then ignores it for the token) is a lambda that lies about its own route; review catches it, and ADR
0059 says so. This check catches the realistic mistake the issue names: an endpoint whose only source for the person is
the token.

**Rule `ChosenPersonsComeFromTheRequest`** (new, `tests/Architecture.Tests/Rules/`), split in two so probes can test it
without the service hosts:

- `Violations(ArchitectureModel model)`: collects every request type in `model.ModuleAssemblies` that has a
  `[ChosenPerson]` member (property or constructor parameter). **If there is none it returns at once** — true today, so
  the rule starts no host until the first `[ChosenPerson]` arrives. Otherwise it starts every service host as
  `EveryAgentToolRequestHasAnEndpoint` does (Development and Production, its `MappedHost` shape; extracting the three
  copies into one helper is out of scope), reads `EndpointDataSource.Endpoints` and
  `IApiDescriptionGroupCollectionProvider.ApiDescriptionGroups`, and passes both to the core.
- `internal static IEnumerable<string> Violations(IReadOnlyList<Endpoint> endpoints, IReadOnlyList<ApiDescription> descriptions)`,
  the core. For every `RouteEndpoint` with `SendsRequest(T)` metadata where `T` has `[ChosenPerson]` member `M`:
  - Find its `ApiDescription`: the one whose `ActionDescriptor.EndpointMetadata` contains that same `SendsRequest`
    instance (reference equality). None found →
    `{METHOD /route} sends {T.Name}, whose {M} is [ChosenPerson("{reason}")], but is left out of the OpenAPI document, so where it takes {M} from cannot be read: describe it.`
  - The person comes from the request when one of the description's `ParameterDescriptions` has `Source` equal to
    `BindingSource.Path`, `BindingSource.Query`, `BindingSource.Form` or `BindingSource.Body`, and either
    - (Path, Query, Form) its `Name` matches `M`, or
    - (Body) its `Type` has a public instance property, at the top level, whose name matches `M`.

    **Matches** means: equal ignoring case after removing one trailing `Id` from each (`Learner` ~ `learner`,
    `learnerId`, `LearnerId`). `Header`, `Services`, `Special` (where `ClaimsPrincipal` and `HttpContext` land) and
    `Custom` (a `BindAsync` type, which may read the token) do not count.
  - Otherwise →
    `{METHOD /route} sends {T.Name}, whose {M} is [ChosenPerson("{reason}")], but takes no {M} from its route, query or body: an endpoint that fills {M} from the caller's token makes it the caller's own, so mark it [ActingPerson]; otherwise bind it from the request.`
  - Every endpoint that sends `T` is checked, not just one: `ToolAccess` requires the caller to meet every such
    endpoint, so each must agree on where the person comes from.
- A `[ChosenPerson]` request no endpoint sends is not this rule's concern: a tool request without an endpoint already
  fails `EveryAgentToolRequestHasAnEndpoint`, and on a request that is not a tool the attribute has no effect.
- The reverse (an `[ActingPerson]` member whose endpoint takes the person from the request) is safe — the tool is then
  narrower than the endpoint — and is not checked.

### D3. Person-like members are caught whatever their type is called (point 2)

In `ToolRequestsTakeTheActorFromTheCaller`, a property of a tool request that is neither `[ActingPerson]` nor
`[ChosenPerson]` and does not name who acts (the `By` check runs first, unchanged) is a **person** when:

1. its **value type** — the property type, unwrapped from `Option<T>`, then, for a collection (`IEnumerable<E>`, not
   `string`), its element type — has a name ending in `PersonId` (today's check, kept for any member name); or
2. its value type is `Guid` or a Guid value object (`DispatcherTool.IsGuidValueObject`), **and** its member name is
   person-like: take the name, remove one trailing `Ids` or `Id`, and for a collection one trailing `s`; it is
   person-like when the rest
   - equals one of `Learner`, `Person`, `People`, `Member`, `Employee`, `Owner`, `Caller`, `User`, `Manager`,
     `Editor`, `Approver`, `Author`, `Founder` (ordinal, case-sensitive), or
   - is longer than and ends with (ordinal, case-sensitive) `Person` or `Member` (`ContactPerson`, `PharmacyMember`).

   The list is a `private static readonly string[] PersonNames` in the rule, documented as "the roles this domain gives
   a person"; the issue's five plus the roles the modules' own requests use for a person (`Caller`, `Editor`,
   `Approver`, `Founder`, `Manager`, `Author`, `User`).

Message for such a member (replaces today's, adding the type hint and D1's echo):
`{Request}.{Member} names a person ({TypeName}) the model would choose over an agent's tool. Mark it [ActingPerson] if the request acts for or reads the caller's own data (a "my" query; its type must then be a value object over a Guid, PersonId), or [ChosenPerson("{Handler} checks …")] if the caller may name someone else and {Handler} checks that.`

**Must not flag** (asserted by a probe): `Guid Id`, `Guid PharmacyId`, `Guid SessionId`, `Guid Version`,
`string Learner`, `int MemberCount`, `Guid Membership`, `Guid Remember`, `string SortBy`.

Only the request's own top-level properties are read, as today and as `UseCaseFunction` binds acting persons; a person
inside a nested record of a tool request is out of scope (section 6).

### D4. An index holds only what every caller of its module's agents may see, declared where it indexes (point 3)

**Decision: record the constraint and make it a declaration the build checks; add no filter now.** The issue allows
either. A filter needs a design of *who may see which record* (pharmacy membership, assignment, draft or published),
which depends on content no module indexes yet; designing it now would be a guess. Recording it alone would be a
sentence nobody reads when the first `IndexAsync` call goes in. So the constraint is enforced where content enters an
index:

- New attribute `IndexesWhatEveryCallerMaySeeAttribute(string reason)` in `src/BuildingBlocks/Rag/`,
  `[AttributeUsage(AttributeTargets.Class)]`, `public string Reason { get; }`, unguarded for D1's reason. The reason
  says why every caller of the module's agents may read everything this class indexes, e.g.
  `[IndexesWhatEveryCallerMaySee("Only published chapters; every signed-in user may read a published course")]`.
- New rule `VectorIndexesHoldWhatEveryCallerMaySee` (`tests/Architecture.Tests/Rules/`): every type of a module
  assembly whose code calls `ModuleVectorIndex<TContext>.IndexAsync` — in its own methods or constructors, or in a
  compiler-generated type nested in it (lambda closures, async state machines, local functions), which counts as the
  outermost non-generated declaring type — carries the attribute with a non-blank reason. The calls are found in IL as
  `ModulesSearchOnlyTheirOwnVectors` finds `ModuleVectorIndex` uses (generic type definition compared by full name).
  Messages:
  - `{Type} indexes into {TContext}'s embeddings without [IndexesWhatEveryCallerMaySee]: whatever a module's index holds can reach every caller of its agents (today every signed-in user), so index only what each of them may see and say why, or filter the search first (docs/adr/0059).`
  - `{Type} is [IndexesWhatEveryCallerMaySee] without a reason: say why every caller of the module's agents may see what it indexes.`
- `SearchAsync` is not constrained: once what goes in is visible to every caller, any search over it is.
- `ModuleVectorIndex`'s summary gains the sentence: "A search returns any record of the table to whoever asks: index
  only what every caller of the module's agents may see (docs/adr/0059)."
- Content that some callers may not see (Editorial drafts, a pharmacy's own records, a course only its assigned
  learners may open) cannot carry the attribute truthfully; the issue that wants to index it escalates
  `needs:decision` for a filter. See section 7.

## 4. Documentation changes (made in the task that makes each true)

- **ADR 0059**, bullet "A tool acts for the caller…": append —
  - `[ChosenPerson]` names its reason, which names the request's handler and what it checks
    (`[ChosenPerson("AssignCourseHandler checks the caller manages the learner's pharmacy")]`);
    `ToolRequestsTakeTheActorFromTheCaller` fails a blank reason or one that does not name the handler, and quotes the
    reason in every message (#639).
  - A chosen person comes from the request: every endpoint that sends the request takes it from its route, query or
    body; an endpoint that fills it from the token makes it the caller's own, so it is `[ActingPerson]`.
    `ChosenPersonsComeFromTheRequest` reads each host's API descriptions; it shows the endpoint *can* take the person
    from the request, not that its lambda does, which review checks.
  - The rule catches a person by its name as well as its type: a Guid, a Guid value object, an `Option` or a collection
    of either, named for a person (the list of D3).
  - A table "Chosen persons" with columns Request, Member, Reason — "none yet".
- **ADR 0059**, new bullet under Decision, after the pgvector bullet: "**A module's index holds only what every caller
  of its agents may see (#639).** A search returns any record of the module's `embeddings` table to whoever asks, and
  every signed-in user may call every module's agents. A class that indexes carries `[IndexesWhatEveryCallerMaySee("…")]`
  saying why; `VectorIndexesHoldWhatEveryCallerMaySee` fails one without it. Content some callers may not see needs a
  filter first, which is a decision of its own."
- **AGENTS.md**, the agents bullet on `[ActingPerson]` (line 207): replace "or `[ChosenPerson]` when the caller may name
  someone else and the handler checks that" with "or `[ChosenPerson("<Handler> checks …")]` when the caller may name
  someone else: the reason names the request's handler and what it checks, and every endpoint that sends the request
  takes that person from its route, query or body (`ChosenPersonsComeFromTheRequest`); one that fills it from the
  token makes it `[ActingPerson]`". Replace "fails the build on a person id that carries neither" with "fails the build
  on a person that carries neither: a person id, or a Guid or Guid value object named for a person (`Learner`,
  `Person`, `Member`, `Owner`, `…Person`, `…Member` and the other roles it lists)".
- **AGENTS.md**, RAG bullet "Every index and every search sends its text…" (line 224): add "A search returns any record
  to whoever asks, so index only what every caller of the module's agents may see, and mark the class that indexes
  `[IndexesWhatEveryCallerMaySee("why")]`; `VectorIndexesHoldWhatEveryCallerMaySee` fails the build otherwise. Content
  some callers may not see needs a filter, which is a decision (`needs:decision`)."

## 5. Plan: tasks, in order, one commit each, each shippable alone

Every task is red first: the test-writer commits the probes and tests alone and quotes their failure under
`## Tests observed failing`; the engineer then changes only `src/` and the rule. Each task ends with
`dotnet build build.proj`, `dotnet test --project tests/Architecture.Tests/Architecture.Tests.csproj`,
`dotnet test --project tests/Agents.Tests/Agents.Tests.csproj` and `bash .github/scripts/format.sh` green. The module
tests (`tests/Modules/*`) are unaffected by every task (no module source changes) and are run once at the end.

### T1 `feat(building-blocks): a chosen person names its reason` — D1

- **Red** (`tests/Architecture.Tests`):
  - Change the probe `ProbeToolQueryTakingTheActorFromTheCaller` to
    `[ChosenPerson("ProbeToolQueryTakingTheActorFromTheCallerHandler checks the caller may ask about the colleague")] ProbePersonId Colleague`,
    and add `Probes/ProbeToolQueryTakingTheActorFromTheCallerHandler.cs` (an `IQueryHandler` returning a fixed
    success).
  - Add probes, each with a probe handler and listed in `ProbeAgentTools.All`:
    `ProbeToolQueryChoosingWithoutAReason([ChosenPerson(" ")] ProbePersonId Learner)` and
    `ProbeToolQueryChoosingForAnotherHandler([ChosenPerson("SomeOtherHandler checks the learner")] ProbePersonId Learner)`.
  - Tests in `ToolRequestsTakeTheActorFromTheCallerTests`:
    `A_chosen_person_without_a_reason_fails_the_rule` (message contains `ProbeToolQueryChoosingWithoutAReason.Learner is [ChosenPerson] without a reason`),
    `A_chosen_persons_reason_names_its_handler` (message contains `does not name ProbeToolQueryChoosingForAnotherHandlerHandler` and quotes `SomeOtherHandler checks the learner`),
    `The_rule_suggests_a_reason_naming_the_handler` (the `ProbeToolQueryNamingALearner.Learner` message contains `[ChosenPerson("ProbeToolQueryNamingALearnerHandler checks …")]`; add that probe's handler).
    The existing test `A_tool_request_whose_acting_people_are_marked_passes_the_rule` stays as it is.
- **Expected failure:** the build of Architecture.Tests fails with `CS1729: 'ChosenPersonAttribute' does not contain a
  constructor that takes 1 arguments`.
- **Green:** the attribute of D1; the rule's reason checks and messages of D1; its summary, `Description` and the
  attribute's XML doc say the reason is required.
- **Docs:** ADR 0059's first appended sub-bullet and the "Chosen persons" table; AGENTS.md's first replacement in
  section 4 (the reason part).

### T2 `feat(building-blocks): a chosen person comes from the request` — D2

- **Red** (`tests/Architecture.Tests/ChosenPersonsComeFromTheRequestTests.cs`): build a `WebApplication`
  (`CreateSlimBuilder`, `UseTestServer`, `AddEndpointsApiExplorer`, `AddAuthorization`), map probe endpoints, start it,
  and pass its `EndpointDataSource` endpoints and API descriptions to the rule's core. First assert the probe
  descriptions are present (count > 0), so an empty table cannot pass vacuously. Probe requests (in `Probes/`, each
  with `[ChosenPerson("<its handler> checks …")] ProbePersonId Learner`) and their endpoints, all `.Sends<…>()`:
  - `GET /probe/learners/{learner}` with `Guid learner` — no violation;
  - `GET /probe/assignments?learnerId=` with `Guid learnerId` — no violation;
  - `POST /probe/assignments` with a body record `ProbeAssignmentBody(Guid Learner, Guid Course)` — no violation;
  - `GET /probe/me/assignments` with `ClaimsPrincipal user` only — violation containing `sends ProbeChosenFromTheToken`,
    `takes no Learner from its route, query or body`, `mark it [ActingPerson]` and the reason quoted;
  - `GET /probe/learners/{learner}/hidden` with `Guid learner`, `.ExcludeFromDescription()` — violation containing
    `is left out of the OpenAPI document`;
  - `GET /probe/headers` with `[FromHeader] Guid learner` — violation (a header does not count).
  And `The_rule_starts_no_host_without_a_chosen_person`: `new ChosenPersonsComeFromTheRequest().Violations(...)` over
  `ArchitectureModel.Of([typeof(CountWords).Assembly], [])`, a model with no `[ChosenPerson]`, returns empty.
- **Expected failure:** `CS0246: The type or namespace name 'ChosenPersonsComeFromTheRequest' could not be found`.
- **Green:** the rule of D2. `ArchitectureRulesTests.Rule_holds(ChosenPersonsComeFromTheRequest)` passes on the real
  model at once (no `[ChosenPerson]` in production).
- **Docs:** ADR 0059's second sub-bullet; AGENTS.md's first replacement (the endpoint part).

### T3 `feat(building-blocks): catch a person by its name, not only its type` — D3

- **Red** (`tests/Architecture.Tests`):
  - `Probes/ProbeToolQueryNamingPeopleByGuid` with one `Guid` member per name the issue lists — `Learner`, `Person`,
    `Member`, `Employee`, `Owner`, `ContactPerson`, `PharmacyMember` — plus `LearnerId`, `Caller` and
    `Option<Guid> Approver`; `Probes/ProbeToolQueryNamingPeopleByValueObject` with `ProbeLearnerRef Learner`
    (`ProbeLearnerRef`: a Guid value object not named `…PersonId`, new probe) and `IReadOnlyList<Guid> Members`;
    `Probes/ProbeToolQueryNamingNoOne` with the "must not flag" members of D3. Each has a probe handler and is listed in
    `ProbeAgentTools.All`.
  - Theory `A_guid_named_for_a_person_fails_the_rule(string member)` with one `[InlineData]` per member above, asserting
    a violation starting `{Probe}.{member} names a person`; `A_guid_not_named_for_a_person_passes_the_rule` asserting no
    violation mentions `ProbeToolQueryNamingNoOne`. The existing count assertion on
    `ProbeToolQueryTakingTheActorFromTheModel` (2) stays.
- **Expected failure:** Shouldly `violations should contain an element satisfying the condition … but does not` for
  every `[InlineData]` (the build succeeds: only probes are new).
- **Green:** D3 in `ToolRequestsTakeTheActorFromTheCaller`; its summary and `Description` name person-like names.
- **Docs:** ADR 0059's third sub-bullet; AGENTS.md's second replacement in section 4.

### T4 `feat(building-blocks): an index declares that every caller may see it` — D4

- **Red** (`tests/Architecture.Tests/VectorIndexesHoldWhatEveryCallerMaySeeTests.cs`): probes in `Probes/Rag/`
  (namespace per folder): `ProbeLibraryDbContext : ModuleDbContext`; `ProbeUnmarkedIndexer` (takes
  `ModuleVectorIndex<ProbeLibraryDbContext>` by constructor, calls `IndexAsync` in an `async` method);
  `ProbeLambdaIndexer` (unmarked, calls it inside a lambda); `ProbeMarkedIndexer`
  (`[IndexesWhatEveryCallerMaySee("Probe chapters are public")]`); `ProbeBlankReasonIndexer`
  (`[IndexesWhatEveryCallerMaySee("")]`); `ProbeSearcher` (unmarked, calls only `SearchAsync`). Tests over
  `ArchitectureModel.Of([typeof(ProbeLibraryDbContext).Assembly], [])`: violations name `ProbeUnmarkedIndexer` and
  `ProbeLambdaIndexer` (as the declaring type, not the closure) with `without [IndexesWhatEveryCallerMaySee]`, name
  `ProbeBlankReasonIndexer` with `without a reason`, and mention neither `ProbeMarkedIndexer` nor `ProbeSearcher`.
- **Expected failure:** `CS0246` for `IndexesWhatEveryCallerMaySeeAttribute` and `VectorIndexesHoldWhatEveryCallerMaySee`.
- **Green:** the attribute and rule of D4; `ModuleVectorIndex`'s summary sentence.
  `Rule_holds(VectorIndexesHoldWhatEveryCallerMaySee)` passes on the real model (no module indexes yet).
- **Docs:** ADR 0059's new bullet; AGENTS.md's RAG addition.

### T5 (verification only, no commit unless something fails) — acceptance

Run `dotnet build build.proj -c Release`, then `bash .github/scripts/test.sh` (architecture, agents, every module's
tests, coverage), and quote the Architecture.Tests and module tests summaries in the pull request under
`## How it was verified`. There is no running-application behaviour to observe: the change is build-time rules and an
attribute; say so there.

## 6. Out of scope, follow-ups

- A person inside a nested record of a tool request (`Filter.Learner`): neither `[ActingPerson]` binding nor the rule
  reads nested members today. Open an issue if #616 introduces nested filters naming people.
- A string member naming a person (`string Learner`, a user name or email the handler resolves): the issue scopes point
  2 to Guids and Guid value objects. A handler that resolves a name to a person must check access like any chosen
  person; raise it when such a tool appears.
- Proving that an endpoint's lambda *uses* the route value it binds (D2's residual): review.
- Extracting the three `MappedHost` copies in Architecture.Tests into one helper.
- A per-caller filter for `ModuleVectorIndex` (D4): designed by the first issue that needs it, as a decision.

## 7. Owner decisions

None blocks this issue: the issue itself allows either a recorded constraint or a filter for point 3, and D4 takes the
first with a check. One question follows from D4 for **#616** (course retrieval), not for #639, and belongs on #616:

- **May the assistant answer from a published course's content for a signed-in user who is not assigned to that
  course?** Recommended default: **yes for published versions only, never drafts** — then the indexing class carries
  `[IndexesWhatEveryCallerMaySee("Only published course versions; every signed-in user may read a published course")]`
  and no filter is needed. If the answer is no, #616 needs a filter by assignment first (`needs:decision` there).
