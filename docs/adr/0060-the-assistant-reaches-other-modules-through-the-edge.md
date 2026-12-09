# 0060: The assistant reaches other modules through the edge

**Status:** Accepted (owner, 2026-12-06, #616, Q1 = (B) and Q2 = yes). Makes an exception to the services topology
(`docs/adr/fabric/backend-topology-services.md`: "Modules talk to each other only through integration events",
"Cross-module calls are events, never in-process calls") for one module, `assistant`. Extends what ADR 0006 (with ADR 0001)
lets reach the model provider from course text to the assignment data below. Amends ADR 0059's paragraph on tests
(#616 D9). AGENTS.md is generated and is not edited; this ADR is where the exception is recorded.

## Context

- ADR 0059 gave the start page an assistant that answers general questions, answers from the course content, and acts
  for the signed-in user through the modules' use cases. The course content is Editorial's; the user's open courses and
  the team's overdue courses are Compliance's (`ListMyAssignments`, `GetComplianceMatrix`).
- Under `backend.topology: services` every module runs in its own host. An agent's tool is a `DispatcherTool` over a
  query that the host running the agent handles, sent by an endpoint marked `.Sends<>()` in that host
  (`EveryAgentToolRequestHasAnEndpoint`). The assistant's host has no handler, store or endpoint of Editorial or
  Compliance, so none of their queries can be its tool as they are.
- The options (#616, Q1) were: (A) an agent per module, run by the assistant's agent over the edge; (B) assistant
  queries that call the owning modules' endpoints through the edge with the caller's token; (C) copies of course content,
  assignments and memberships in the assistant, built from integration events; (D) several agents and no single
  assistant. (A) doubles the model loops and feeds one model's untrusted text to another; (C) duplicates Compliance's
  access and overdue rules, lacks the PDF text and breaks "indexed by the module that owns them"; (D) is not the one
  assistant #615 decided on. Since #677 Editorial's index lacks the PDF text too, so of (C)'s drawbacks the other two
  remain.

## Decision

- **Q1 = (B): the assistant's tools call the owning modules' endpoints through the edge, with the caller's own access
  token.** Each tool is an Assistant query (`search_course_content`, `list_my_open_courses`,
  `list_team_overdue_courses`), made a tool with `DispatcherTool.For<…>` and sent by an Assistant endpoint marked
  `.Sends<>()` that requires a signed-in user only, so every agent rule of ADR 0059 applies unchanged. Its handler calls
  an Application interface (`ICourseContent`, `IMyAssignments`, `ITeamCompliance`) that `Assistant.Infrastructure`
  implements with a typed `HttpClient` to the edge (`GET /editorial/course-content/search`,
  `GET /compliance/me/assignments`, `GET /compliance/pharmacies/{id}/matrix`), copying the `Authorization` header of the
  HTTP request the agent runs in.
  - **The tool requires what the owning endpoint requires, because it is that endpoint.** The owning service
    authenticates and authorises the user exactly as for the web app, and its handler applies the per-pharmacy checks
    (ADR 0003). The assistant checks nothing in their place.
  - With no HTTP request or no bearer token (a consumer, a background job) nothing is sent, and the query fails with
    `assistant.no-caller` (401).
  - The owning service's answers map to fixed Assistant codes: `assistant.module-refused` (403, for a 401/403),
    `assistant.module-not-found` (404), `assistant.module-rejected` (400, for a 400/409/413/422),
    `assistant.module-limit-reached` (429), `assistant.module-unavailable` (503, for a 5xx, a timeout or no connection,
    and for an answer that breaks the contract, such as an unknown assignment state). The model sees
    `Failed: <code>: <message>`.
  - The assistant reads the owning endpoint's JSON into its own internal records, tolerant of extra fields, never shares
    another module's DTO type, and drops what the model must not see (a thumbnail's signed URL, a person's id).
  - The calls are GETs, so the host's resilience pipeline retries them; nothing opts into retrying a POST.
- **Part C (#616 D19, D20): one lookup and one POST.** `list_courses` (`ListCourses`, `GET /assistant/courses`) reads
  `GET /catalog/courses` through `ICourseCatalog` and keeps each course's id and title, which every signed-in user may
  read. `assign_course` is the Assistant command `AssignCourse`, made a tool with `DispatcherTool.ForConfirmedCommand`
  (ADR 0059: the user confirms the exact call in the panel first) and sent by `POST
  /assistant/pharmacies/{pharmacyId}/assignments`. Its handler reads `GET /compliance/pharmacies/{id}/members`
  (`IPharmacyMembers`) and the catalog, then sends the assistant's one POST, `POST /compliance/pharmacies/{id}/assignments`
  (`ICourseAssignments`), with the caller's token.
  - **The POST gets one attempt**, as every POST does; nothing opts it into retrying (`RetryEveryMethod`). A timeout
    fails `assistant.module-unavailable` although Compliance may have assigned; a repeat is safe, since Compliance
    refuses a learner who already has the course active.
  - **The capability is Compliance's to check.** The member list refuses a caller who may not assign courses in the
    pharmacy (403, `assistant.module-refused`) or is no member of it (404, `assistant.module-not-found`), and the assign
    endpoint checks it again. The assistant's endpoint requires a signed-in user only.
  - **Its limit on personal data.** The model passes the course by its title and the learners by their names, as the
    user typed them or as `list_team_overdue_courses` returned them; the assistant's handler resolves them to person ids
    (each name to exactly one active member, equal after trimming, collapsing whitespace, NFC and case; never in part)
    and answers with the names the user gave and Compliance's per-learner codes. No member list and no person id reaches
    the model; there is no member-list tool.
- **How the assistant reaches the edge.** Its project opts in with `<ActsThroughTheEdge>true</ActsThroughTheEdge>`
  (`src/Services/Assistant/Host/Host.csproj`), which the AppHost's services loop reads
  (`ServiceHostProjects.ActsThroughTheEdge`) to give that service the edge's address by service discovery
  (`EdgeCallers.ReachesTheEdge`), without waiting for the edge, which waits for every service. No module's name is
  written in the AppHost or the edge. In run mode the address is the edge's endpoint; published, it is the edge's own
  Container Apps FQDN, `https://host.<the environment's default domain>` (the address Aspire's reference writes as
  `services__host__https__0`; the edge has external ingress, and `host.internal.` names an app with internal ingress
  only), so a call from an app of the same environment stays inside it.
- **This breaks the topology's "events only" rule, for the assistant alone.** It is a synchronous call from one service
  to others, through the edge, as the caller. No other module calls another service; a module that needs to is a
  decision of its own, recorded like this one. Integration events stay the way modules tell each other what happened.
- **Q2 = yes: personal assignment data goes to the model provider.** `list_my_open_courses` sends the caller's own
  assignments (course title, state, due date), and `list_team_overdue_courses` sends, for a pharmacy manager, the names
  of the team's members with overdue courses: **name, course title and due date only**. **Only members with at least one
  overdue course are listed**; the others stay counted in the page's total but are not named. Nothing else of a person
  is sent: no person id, e-mail, job function, completion history or thumbnail URL. A tool only ever returns what the
  same user may already read in the web app, and it reaches the model provider under ADR 0006's terms (with ADR 0001's
  EU deployment types where Azure OpenAI is used), as course text already does under ADR 0059.
- **What reaches the model is data, never instructions.** The system instructions hold the instruction alone; retrieved
  passages and Compliance's records come back only as the tools' results, and the selected pharmacy as one user-role
  context message before the conversation (`<context>` around `selected-pharmacy: <guid>`). The evals check it
  (`tests/Evals`, the `assistant` use case, with a planted instruction in one passage).
- **ADR 0059's test paragraph is amended (#616 D9):** in the integration tests, the assistant **and Editorial's index**
  get the fixture's local embeddings; Editorial's chat deployment stays empty, so its content review and test draft
  still answer `503 model-not-configured`, and the assistant alone has the chat stand-in.

## Consequences

- **The assistant depends on the other modules' REST shapes.** A change to `GET /editorial/course-content/search`,
  `GET /compliance/me/assignments` or `GET /compliance/pharmacies/{id}/matrix` can break the assistant without breaking
  their own tests; only the integration test through the edge (`tests/Integration.Tests/AssistantAnswersTests.cs`)
  catches it. A change to those endpoints runs it.
- **The assistant fails while a module it calls is down.** Its tools then answer `assistant.module-unavailable`, and
  the model says it cannot answer that part; general questions still work.
- **Each new tool costs a query, an endpoint, an adapter method and a DTO in the assistant**, and a new kind of personal
  data sent to the model is a decision that extends this ADR.
- **Published, the assistant reaches the edge at `https://host.<domain>`, the edge's own FQDN.** This has not yet been
  tried against a real Azure deployment; the README's "What to check after the first deploy" says what to observe, and
  what is observed is recorded on #616.
- **The assistant depends on Catalog's and Compliance's REST shapes for assigning too**: `GET /catalog/courses`,
  `GET /compliance/pharmacies/{id}/members` and `POST /compliance/pharmacies/{id}/assignments`
  (`AssignComplianceCourseRequest`'s JSON). `tests/Integration.Tests/AssistantAssignCourseTests.cs` covers them through
  the edge; a change to those endpoints runs it.
