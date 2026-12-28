# 0059: The start page's assistant uses agents and retrieval

**Status:** Accepted (owner, 2026-12-05, #615). Changes four choices in `fabric.yaml`: `backend.llm.agents` from `none`
to `agent-framework`, `backend.llm.extras` from `[evals]` to `[rag, evals]`, `backend.llm.embeddings` (new) to
`azure-openai`, and `frontend.agent-ui` (new) to `ag-ui`. The packs bring the module `assistant`, its service host, the
agent wiring on the edge and in every host, the vector index and the agent panel. ADRs 0001 and 0006 apply to embeddings
as they do to chat. Amended for #677 (owner, 2026-12-09): Editorial's course content index holds the text chapters of
published versions alone, never a PDF's extracted text, and its search serves nothing else. Amended for #747 (owner,
2026-12, with fabric 0.14.0): what a run may hold, "Amended for #747" below.

## Context

- The owner decided that the start page's main element is an AI assistant that can:
  1. answer general questions;
  2. answer from the project's own course content (retrieval);
  3. act for the signed-in user through the modules' use cases ("what is overdue for me?", "assign course X to Y"),
     with that user's rights.
- That needs an agent framework and retrieval. AGENTS.md says only a decision may change those choices, and
  `backend.llm.agents: none` and `backend.llm.extras: [evals]` were the project's.
- **`fabric change` refuses all four choices.** Generator 0.10.0's ADR-0016 C2 lets it change only presentation-only
  dimensions: the colour scheme and the font, plus blob storage and email on the generator's main branch. Its catalog
  lint refuses to mark a dimension that another dimension names, and `frontend.agent-ui` is active only when
  `backend.llm.agents == agent-framework`, so no newer generator will allow these either.

  ```
  error: backend.llm.agents cannot be changed after generation: the catalog does not mark it changeable (ADR-0016 C2).
  ```

- **The catalog offers `frontend.agent-ui: ag-ui` for this profile** (`saas-services-vue`). It is tier supported and
  requires only `frontend.architecture == spa`. `backend.llm.extras: rag` and `backend.llm.embeddings: azure-openai`
  are tier experimental: generated, not yet passing the generator's test matrix.

## Decision

- **The choices are applied as `fabric change` would, without its guard** (the owner's route (a) on #615):
  1. `fabric` 0.10.0, built from software-fabric's tag `v0.10.0` (its catalog hash is `fabric.yaml`'s), renders the
     project twice. Both renders use `fabric new --choices` with `fabric.yaml`'s recorded choices, settings and module
     defaults, then add the seven modules in their recorded order with their recorded settings, as
     `docs/domain/reference/generate-pharma-training.sh` does. The second render adds the four new choices.
  2. The difference between the two is merged into the project three-way: a commit of the second render on top of the
     first, cherry-picked without committing, with the first render as the common ancestor.
  3. `fabric.yaml` records the new choices and the module `assistant` as the second render writes them, so a later
     `fabric upgrade` treats the result as generated.
- **The conflicts were resolved by hand, keeping the project's own edits:**
  - The deployment wiring of the AppHost (Key Vault secrets, the Flexible Server, the published realm) stays.
  - The Service Bus transport (ADR 0053) stays: the assistant's host references `WolverineFx.AzureServiceBus`, not the
    RabbitMQ package the generator still writes.
  - The project's code style (ADRs 0057 and 0058) applies to the generated files too.
- **Embeddings come from the same EU resource, with its own deployment.**
  - The AppHost's parameter `azure-openai-embedding-deployment` (`text-embedding-3-small`, 1536 dimensions, by
    default) must name a deployment in the Azure OpenAI resource the chat model uses, with the same key.
  - Course text is sent to it as it is to the chat model, so ADR 0001's EU deployment types and ADR 0006's limits
    apply to it too.
  - A model of another size needs vector tables of that size.
- **The vectors live in PostgreSQL with pgvector, in each module's schema.**
  - In run mode the server is the `pgvector/pgvector:0.8.7-pg18` image. That is PostgreSQL 18, like Aspire's own
    18.6, and its data volume keeps the same name and path (`/var/lib/postgresql`), so an existing local volume
    starts unchanged.
  - Published, the Flexible Server allowlists the extension (`azure.extensions = VECTOR`).
  - The MigrationRunner creates the `vector` extension and each module's `embeddings` table as the administrator,
    after the module's migrations (`CreateVectorTablesAsync`). The module's role then gets its grants as for every
    other table.
- **A module's index holds only what every caller of its agents may see (#639).** A search returns any record of the
  module's `embeddings` table to whoever asks, and every signed-in user may call every module's agents. A class that
  indexes carries `[IndexesWhatEveryCallerMaySee("…")]` saying why; `VectorIndexesHoldWhatEveryCallerMaySee` fails one
  without it. Content some callers may not see needs a filter first, which is a decision of its own.
  - **Amended for #677: Editorial indexes text chapters alone.** Its course content index held the PDF chapters'
    extracted text too, which not every caller may read: the PDF itself reaches only learners with a session (Learning)
    and editors, and its text only Editorial's own content-review and test-draft models. The owner decided
    (2026-12-09) that PDF text leaves the index; a search filtered by who may see a course is not part of it.
    - A PDF chapter gives no passage, whatever its extraction (`CourseContentPassages`).
    - A search keeps a passage only when its version is published, its chapter exists and that chapter's kind is
      `CourseContentPassages.IndexedKind` (`Text`). It is an allow-list, so a PDF passage stored before, or a kind
      added later, is never served. The search is never widened to make up for a dropped passage.
    - The republish (ADR 0019) removes the PDF passages stored before: it asks for every course with a published
      version to be indexed again, which replaces the course's passages through `ReplaceAsync`, with no SQL on the
      vector table. It runs once in each environment after the deploy that brings #677, and again after a rollback past
      it and forward (README, "Republishing Editorial's events"). There is no migration.
    - The attribute says: "Only the text chapters of published course versions, never a PDF's extracted text: every
      signed-in user may read a published course's text chapters".
- **The edge has a client of its own in the realm, `pharma-training-edge`.** It uses it to ask every service for its
  agents at startup, when it holds no user's token.
  - Its secret is the AppHost's secret parameter `keycloak-edge-client-secret`, built like the erasure client's (ADR
    0041). In run mode it is generated once into the user secrets; published, it is a Key Vault secret.
  - Both realms (`realms/realm.json` and `keycloak/realm.json`) declare the client identically.
  - **Its token reaches the list of agents and nothing else (#628).** The client has `fullScopeAllowed: false`, so its
    token carries no role, and one audience mapper, which puts the custom audience `pharma-training-agents` into the
    access token, never `pharma-training-api`. Every host accepts both audiences when it validates a token, but its
    default policy, which every module route and every endpoint without a policy of its own requires, demands an
    authenticated user with the audience `pharma-training-api`. Only `GET /<module>/agents` takes the policy
    `host.list-agents` (`ApiAudiences.ListAgentsPolicy`, `src/Host`), which admits either audience.
- **A tool acts for the caller, never for whom the model names (#628).** A request's member that names the person
  acting (`PersonId By`, `RequestedBy`) is marked `[ActingPerson]` (`src/BuildingBlocks/Agents`). Over a tool,
  `DispatcherTool` leaves it out of the schema the model sees and sets it on every call from the caller's access token
  (`sub`, else `ClaimTypes.NameIdentifier`, a Guid other than the empty one), whatever the model sent; with no such
  caller (outside an HTTP request, or a token without a subject) the call is refused and nothing is sent. It is one of
  the request's own properties, and its type is a `Guid` or a value object over one with `From(Guid)`, or the tool
  cannot be made: an `[ActingPerson]` inside a value the request holds is refused, since the caller's subject is
  written only into the request's own members. The architecture rule `ToolRequestsTakeTheActorFromTheCaller` walks
  every member of a tool request and of the project's own types it holds, at any depth, through `Option<T>`,
  nullables, arrays, collections and dictionaries' values, each type once (a request that holds another of itself is
  walked once more, not forever). A member is a person when its type, so unwrapped, is named `…PersonId`
  (`IReadOnlyList<PersonId> Learners`, `Option<PersonId> Caller`), or when that type is a `Guid` or a value object over
  one and the member's name, less a trailing `Id` or `Ids` (and a collection's plural `s`), is or ends in one of the
  roles this domain gives a person or the words that name one: `Learner`, `Person`, `People`, `Member`, `Employee`,
  `Owner`, `Caller`, `User`, `Manager`, `Editor`, `Reviewer`, `Approver`, `Author`, `Founder`, `By` or `For`
  (`Guid Learner`, `Guid ContactPerson`, `IReadOnlyList<Guid> OwnerIds`) (#639, #642). An id of something else
  (`PharmacyId`, `SessionId`), a name as text (`string Learner`) or a count (`int MemberCount`) is not. The rule fails
  a request's own member named `By`, or ending in `By` and holding an id, without `[ActingPerson]` (`[ChosenPerson]`
  does not excuse it), and any other person without `[ActingPerson]` (a "my" query reads the caller's own data:
  `ListMyAssignments`' `Learner`, `GetMyPharmacy`'s and `ListMyPharmacies`' `Person` are marked so) or `[ChosenPerson]`
  (the caller may name someone else, a learner a manager assigns a course to, and the handler checks that), naming its
  path and shape, so a person the model would pick is always a choice the request declares. A person id held under any
  other name over a bare `Guid` is not caught; name it after the person.
  - `[ChosenPerson]` names its reason, which names the request's handler and what it checks
    (`[ChosenPerson("AssignCourseHandler checks the caller manages the learner's pharmacy")]`);
    `ToolRequestsTakeTheActorFromTheCaller` fails a blank reason, one that does not name the handler (the one type in
    the request's assembly implementing `ICommandHandler` or `IQueryHandler` for it), and a request with no handler,
    for a chosen person at any depth, and quotes the reason in every message (#639).
  - A chosen person comes from the request: every endpoint that sends the request takes it from its route, query or
    body; an endpoint that fills it from the token makes it the caller's own, so it is `[ActingPerson]`.
    `ChosenPersonsComeFromTheRequest` checks a chosen person at any depth of the request, walked as
    `ToolRequestsTakeTheActorFromTheCaller` walks it, and names a nested one by its path (`Assignment.Learner`). It
    reads each host's API descriptions (a parameter bound from the path, query, form or body named like the member,
    ignoring case and a trailing `Id`, or a property of the body so named at any depth; a header, a service, the
    `ClaimsPrincipal` or a type that binds itself does not count) and fails an endpoint left out of the OpenAPI
    document, whose parameters cannot be read. It shows the endpoint *can* take the person from the
    request, not that its lambda does: an endpoint that binds `{learner}` and then uses the token anyway is not caught,
    and review checks it (#639).
  - Chosen persons in production, each with its reason (a pull request that adds a `[ChosenPerson]` adds its row):

    | Request | Member | Reason |
    |---|---|---|
    | `AssignCourse` (Assistant) | `Learners` (names) | AssignCourseHandler resolves each name to exactly one active member through Compliance's member list, which requires the caller may assign courses in the pharmacy, and Compliance's assign endpoint checks that again |
- **A command is an agent's tool only behind the panel's confirmation (#616, amending #628).** A module makes a
  command a tool with `DispatcherTool.ForConfirmedCommand<TCommand>`, never with `For`; the tool is an
  `ApprovalRequiredAIFunction`, so when the model calls it nothing is sent: the host streams the call and ends the run
  with an AG-UI interrupt for it. The panel shows the tool's name and every argument as text and asks the user to
  confirm or decline. The next run answers the interrupt in `resume`: `approved: true` or `false` with the call, or
  `cancelled` when the user writes something else. The host reads an approval from `resume` alone, never from the
  messages or `state`, and only for a call the conversation's last assistant turn left open, with the same name and
  the same arguments; anything else refuses the run (400 `agents.invalid-confirmation`, 409
  `agents.confirmation-mismatch`) before any tool runs. It records the confirmed calls for that request, and a
  confirmed command's tool refuses a call the host did not confirm there, once per confirmation, so neither the model
  nor a library change can run a command unconfirmed. A declined or cancelled call gets a result saying so and sends
  nothing. A confirmation has no time limit and no signature: it can only run the exact call the user was shown, and
  the handler that runs it checks the caller's rights then. `OnlyQueriesAreAgentTools` fails a command made a tool
  with `For` and a query made one with `ForConfirmedCommand`, and `DispatcherTool` refuses both when the agent is
  created. Only an agent the panel runs holds a confirmed command; one run without the panel (`POST
  /assistant/answers`) is given queries only.
- **Every user has a budget of agent runs** (as the editorial model endpoints do, ADR 0020). One run may call the model
  several times through its tools, so `POST /<module>/agents/{name}` counts each run against the caller's limit,
  `agents.run`: 20 a minute and 300 a day unless `Agents:Limits:PerMinute` and `Agents:Limits:PerDay` say otherwise. A
  caller over it gets 429 `agents.limit-reached` with `Retry-After`. A run whose conversation holds more than 100
  messages or 32,000 characters (text, tool arguments and tool results alike) is refused with 413
  `agents.run-too-large` before the model sees it; the panel sends the whole conversation every turn, so a long one
  must start over. (#683:)
  - **A run holds text and tool calls only.** Its messages may hold text, function calls, their results, and the
    request for an approval of a function call and its answer; anything else (an image, a document, a link, a file in
    the provider's resource, reasoning, an approval of another kind of call, a kind a library adds later) is refused
    with 400 `agents.unsupported-content`, whatever its size and before the bounds are applied. Counting would not bound
    such content: a link or a file id is short but costs or reveals what it names, and a provider bills an image by its
    dimensions, not its bytes. The panel sends none of it. Images are a decision of their own (cost, ADR 0001's data
    terms, MIME types and limits), not a loosening of this rule.
  - **An approved call counts twice**: the approval's request and its answer each count the call they carry, which
    errs on the closed side; a confirmed command's arguments are far below half the bound.
  - **The endpoint reads at most 131,072 bytes of a run's body** (`AgentRunLimits.MaxBodyBytes`), derived from the
    bound: 32,000 characters of at most 3 UTF-8 bytes as `JSON.stringify` writes them (96,000), 256 bytes for each of
    100 messages of what the bound does not count (ids, roles, keys, a call's id, type and punctuation; 25,600) and
    8,192 for the run's envelope (thread and run ids, `state`, the approval in `resume`, empty `tools`, `context` and
    `forwardedProps`), 129,792 in all, rounded up to the next power of two. Only a body limit bounds `state`,
    `context`, `forwardedProps` and `tools`, which no bound counts. Two kinds of content can meet the limit before the
    character bound: text of raw control characters (6 bytes as `\u00XX`), and a tool call's arguments as the host
    streams them, whose non-ASCII and HTML-sensitive characters arrive as `\uXXXX` and come back with the backslash
    escaped again (7 bytes for one counted character). Such a run is refused as too long, which it is.
  - **The limit is on the service's `POST /<module>/agents/{name}`**, until #747 as `RequestSizeLimitAttribute` metadata: Kestrel
    refuses a larger body on the read, before a byte of it is read when it declares its length, and the endpoint
    answers that refusal with 413 `agents.run-too-large`, the conversation's own refusal, so the panel shows its text.
    Any other refusal of the body stays with the host's error handling. The edge does not change: it forwards the body
    behind `100-continue` (ADR 0021), so the service refuses a body that declares its length before the edge sends
    it. A signed-in caller's body of unknown length the edge holds up to 1 MiB and forwards with its length, and the
    service decides on that; above 1 MiB the edge answers a bare 413 of its own, without the code, and that run is not
    counted. Every run the service refuses still counts against the budget.
  - **Amended 2026-12-10 (#750): a run that is not a conversation is refused with 400 `agents.invalid-input`.** That is
    a body that is not an AG-UI run, and also one AG-UI's types read but cannot turn into chat messages: a message of a
    role without a chat role (`reasoning`, `activity`), media that does not decode, has no media type or a link that
    does not parse, a tool call whose arguments are not JSON. These escaped as 500 before. An agent no service lists is
    404 `agents.not-found`, from the service and from the edge's `POST /agents/{name}` alike. Both are `ApiError`
    records in `src/BuildingBlocks/Agents` (`AgentRunInvalid`, `AgentNotFound`), exported to `error-codes.json` with
    one message each (ADR 0027): no exception text and no agent name reaches the caller.
  - **Amended for #747 (fabric 0.14.0).** The generator now writes these bounds itself, and the project takes its
    version in these points:
    - **A message with the role `reasoning` or `activity` is left out of the run**, no longer refused with 400
      `agents.invalid-input`. The model never gets it, and nothing logs it. It still counts as a message that arrived.
    - **A `cancelled` answer that names no call is refused with 400 `agents.unsupported-content`**, no longer with
      `agents.invalid-confirmation`.
    - **A run holds at most 200 contents** (`AgentRunLimits.MaxContents`, twice the messages) beside its 100 messages
      and 32,000 characters: a content is one text, call, result or approval, an empty one included.
    - **Messages count as they arrived**, before the conversion merges the calls of consecutive messages into one, and
      again as the agent gets them; the larger number decides.
    - **`MaxBodyBytes` is computed from the bounds** in code; it is still 131,072.
    - **An endpoint filter limits the body, not `RequestSizeLimitAttribute`** (`AgentRunBodyRefusal`). It answers 413
      `agents.run-too-large` at once for a declared length over the limit, and for a body of unknown length once one
      byte more than the limit has come. Kestrel then reads off the rest up to the service's own cap of 1 MiB (ADR
      0021), so a caller still sending gets the answer, where the attribute closed the connection on it.
    - **ADR 0021 is unchanged:** the edge waits for `100 Continue` without a timeout. A service that never answers is
      answered 504, the body never sent. The generator's edge sends the body after a second, and its test expects that;
      here the test expects ADR 0021.
- **The agent panel speaks AG-UI** at `POST /<module>/agents/{name}` on the module's service, forwarded by the edge.
  The web app's `src/agents/connectAgent.ts` is the one call to the host written by hand, since the generated client
  cannot read a server-sent event stream; lint refuses any other.
- **Tests never call a model:**
  - The integration tests keep running every service without a chat model, so their model endpoints still answer
    `503 model-not-configured` (ADR 0001).
  - The assistant and Editorial's index get the fixture's local embeddings and chat stand-in as their endpoint, so they
    can index and search (#616 D9). Editorial's chat deployment stays empty, so its content review and test draft still
    answer `503 model-not-configured`. The assistant alone gets `Agents:ModelStandIn`, so its agents answer through
    `StandInChatClient`.
  - The AppHost parameter `model-stand-in` passes the same switch to every host; only `.github/scripts/e2e.sh` sets it,
    and published it is always `false`.
  - The stand-in replaces the model in Development of a host that runs agents alone. As generated it replaced every
    host's, which would have taken the other services' 503 away in the end-to-end tests. A host without agents keeps
    its model.
- **No use case beyond what the packs generate.** The module `assistant` has the packs' sample agent and its tools;
  the assistant's own use cases (general answers, answers from the course content, acting in the modules for the
  user) are their own issues.

## Consequences

- **Staging and production need the following before they deploy this:**
  - An embedding deployment in each environment's Azure OpenAI resource, with an EU deployment type (ADR 0001). Name
    it `text-embedding-3-small`, or set the parameter `azure-openai-embedding-deployment` to its name.
  - The GitHub environment secret `KEYCLOAK_EDGE_CLIENT_SECRET`: 32 or more letters and digits
    (`openssl rand -hex 32`). `deploy.yml` refuses to deploy without it, as for the erasure client's.
  - **The client `pharma-training-edge` in the environment's realm.** Keycloak imports a realm once, so a realm
    imported before this change lacks it, refuses the edge's token and the edge does not start. Create it first with
    the README's runbook (kcadm.sh, then the secret it shows set as `KEYCLOAK_EDGE_CLIENT_SECRET`), as ADR 0041 did
    for the erasure client. Locally, remove the Keycloak volume.
  - **A client created before #628** carries the audience `pharma-training-api` and the full scope. Narrow it right
    after #628 is deployed with the same runbook (`fullScopeAllowed=false`, the `agents-audience` mapper in place of
    `api-audience`); until then its token still passes every endpoint's audience check. Locally, remove the Keycloak
    volume.
  - Nothing for pgvector: publishing writes the allowlist into the server's Bicep.
- **Two choices are experimental.** `rag` and `azure-openai` embeddings are not yet in the generator's test matrix.
  The project's own tests cover them: `tests/Rag.Tests` and the assistant's integration
  tests (`AssistantAnswersTests`).
- **A later `fabric upgrade` merges these packs like any other.** The Service Bus parts of the assistant's host need
  the same hand-merge as every other host's (ADR 0053).
- **Another choice the catalog does not mark changeable goes the same way:** render twice, merge three-way, and
  record it in an ADR.
